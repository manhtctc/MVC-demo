using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using StudentManagement.Models;
using StudentManagement.Repositories.Csv;

namespace StudentManagement.Services.Auth;

/// <summary>
/// [SRP] Dịch vụ phát hành, lưu nhật ký &amp; gửi Thư Thông báo chính thức (HTML Formal Letter) theo 2 kênh song song:
/// 1. Kênh Cổng Sinh viên (Portal Inbox): Luôn gửi thành công ngay lập tức tới Hộp thư của sinh viên trên web (không cần App Password).
/// 2. Kênh Email SMTP (Gmail / SMTP tùy chọn): Tự động gửi thêm bản sao email thật ra hộp thư Gmail khi Admin cấu hình SMTP.
/// </summary>
public sealed class StudentAccountMail : BackgroundService
{
    private static readonly string[] LogHeaders =
    {
        "Id", "LetterCode", "Email", "FullName", "Username", "StudentCode",
        "EventType", "AuthMethod", "Subject", "ExtraDetail", "Status",
        "ErrorMessage", "OccurredAt", "SentAt", "AttemptCount", "IsReadByStudent"
    };

    private readonly string _settingsPath;
    private readonly string _logCsvPath;
    private readonly string _legacyOutbox;
    private readonly IConfiguration _configuration;
    private readonly ILogger<StudentAccountMail> _logger;

    private readonly object _syncLock = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly List<StudentMailRecord> _records = new();
    private StudentMailSettings _savedSettings = new();
    private int _nextId = 1;

    public StudentAccountMail(
        IWebHostEnvironment environment,
        IConfiguration configuration,
        ILogger<StudentAccountMail> logger)
    {
        _configuration = configuration;
        _logger = logger;

        var appDataDir = Path.Combine(environment.ContentRootPath, "App_Data");
        var csvDir = Path.Combine(appDataDir, "csv");
        Directory.CreateDirectory(appDataDir);
        Directory.CreateDirectory(csvDir);

        _settingsPath = Path.Combine(appDataDir, "mail_settings.json");
        _logCsvPath = Path.Combine(csvDir, "student_mail_logs.csv");
        _legacyOutbox = Path.Combine(appDataDir, "account-mail");

        LoadSettings();
        LoadRecords();
    }

    public static bool IsValidEmailAddress(string? email, out string normalizedAddress)
    {
        normalizedAddress = string.Empty;
        if (string.IsNullOrWhiteSpace(email)) return false;
        var trimmed = email.Trim();
        if (!MailAddress.TryCreate(trimmed, out var address)) return false;
        if (!address.Address.Equals(trimmed, StringComparison.OrdinalIgnoreCase)) return false;
        normalizedAddress = address.Address;
        return true;
    }

    /// <summary>
    /// Kiểm tra email có thể gửi ra ngoài qua SMTP thật (bỏ qua các email mẫu nội bộ @student.edu.vn / @university.edu.vn để tránh Gmail bounce).
    /// </summary>
    public static bool IsDeliverableExternalEmail(string? email, out string normalizedAddress)
    {
        normalizedAddress = string.Empty;
        if (!IsValidEmailAddress(email, out var parsed)) return false;
        if (!MailAddress.TryCreate(parsed, out var address)) return false;
        if (address.Host.Equals("student.edu.vn", StringComparison.OrdinalIgnoreCase) ||
            address.Host.Equals("university.edu.vn", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        normalizedAddress = address.Address;
        return true;
    }

    public static bool IsGmailAddress(string? email, out string normalizedAddress)
    {
        normalizedAddress = string.Empty;
        if (!IsValidEmailAddress(email, out var parsed)) return false;
        if (!MailAddress.TryCreate(parsed, out var address)) return false;
        if (!address.Host.Equals("gmail.com", StringComparison.OrdinalIgnoreCase) &&
            !address.Host.Equals("googlemail.com", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        normalizedAddress = address.Address;
        return true;
    }

    public (StudentMailSettings Effective, bool IsConfigured, bool HasPassword, string Source) GetEffectiveSettings()
    {
        lock (_syncLock)
        {
            var cfgSender = _configuration["StudentMail:Sender"]?.Trim() ?? string.Empty;
            var cfgPass = _configuration["StudentMail:AppPassword"]?.Trim() ?? string.Empty;
            var cfgName = _configuration["StudentMail:SenderDisplayName"]?.Trim();
            var cfgPortal = _configuration["StudentMail:PortalBaseUrl"]?.Trim();
            var cfgHost = _configuration["StudentMail:SmtpHost"]?.Trim();
            var cfgPort = _configuration.GetValue<int?>("StudentMail:SmtpPort");

            bool hasSavedSender = !string.IsNullOrWhiteSpace(_savedSettings.SenderEmail);
            bool hasSavedPass = !string.IsNullOrWhiteSpace(_savedSettings.AppPassword);

            var sender = hasSavedSender ? _savedSettings.SenderEmail.Trim() : cfgSender;
            var pass = hasSavedPass ? _savedSettings.AppPassword.Trim() : cfgPass;
            var displayName = !string.IsNullOrWhiteSpace(_savedSettings.SenderDisplayName)
                ? _savedSettings.SenderDisplayName.Trim()
                : (!string.IsNullOrWhiteSpace(cfgName) ? cfgName : "Ban Quản trị Hệ thống TCM.EDU");
            var portalUrl = !string.IsNullOrWhiteSpace(_savedSettings.PortalBaseUrl)
                ? _savedSettings.PortalBaseUrl.Trim()
                : (!string.IsNullOrWhiteSpace(cfgPortal) ? cfgPortal : "http://localhost:5215");
            var smtpHost = !string.IsNullOrWhiteSpace(_savedSettings.SmtpHost)
                ? _savedSettings.SmtpHost.Trim()
                : (!string.IsNullOrWhiteSpace(cfgHost) ? cfgHost : "smtp.gmail.com");
            var smtpPort = _savedSettings.SmtpPort > 0
                ? _savedSettings.SmtpPort
                : (cfgPort.HasValue && cfgPort.Value > 0 ? cfgPort.Value : 587);

            var effective = new StudentMailSettings
            {
                SenderEmail = sender,
                AppPassword = pass,
                SenderDisplayName = displayName,
                PortalBaseUrl = portalUrl,
                SmtpHost = smtpHost,
                SmtpPort = smtpPort,
                AutoSendOnRegister = _savedSettings.AutoSendOnRegister,
                AutoSendOnLogin = _savedSettings.AutoSendOnLogin,
                AutoSendOnEnrollmentApproved = _savedSettings.AutoSendOnEnrollmentApproved
            };

            bool validSender = MailAddress.TryCreate(sender, out _);
            bool hasPassword = !string.IsNullOrWhiteSpace(pass);
            bool isConfigured = validSender && hasPassword;

            string source = !isConfigured
                ? "Chế độ Cổng Sinh viên (Chưa bật Gmail SMTP)"
                : (hasSavedSender || hasSavedPass ? "Cấu hình tại Trang Admin" : "appsettings.json / User Secrets");

            return (effective, isConfigured, hasPassword, source);
        }
    }

    public (bool Success, string Message) SaveSettings(
        string senderEmail,
        string? newAppPassword,
        string senderDisplayName,
        string portalBaseUrl,
        bool autoOnRegister,
        bool autoOnLogin,
        bool autoOnEnrollmentApproved,
        string? smtpHost = null,
        int? smtpPort = null)
    {
        var trimmedSender = (senderEmail ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(trimmedSender) && !MailAddress.TryCreate(trimmedSender, out _))
        {
            return (false, "Địa chỉ Email người gửi không đúng định dạng email.");
        }

        int queuedForGmail = 0;

        lock (_syncLock)
        {
            _savedSettings.SenderEmail = trimmedSender;
            if (!string.IsNullOrWhiteSpace(newAppPassword))
            {
                _savedSettings.AppPassword = newAppPassword.Replace(" ", string.Empty).Trim();
            }

            _savedSettings.SenderDisplayName = string.IsNullOrWhiteSpace(senderDisplayName)
                ? "Ban Quản trị Hệ thống TCM.EDU"
                : senderDisplayName.Trim();
            _savedSettings.PortalBaseUrl = string.IsNullOrWhiteSpace(portalBaseUrl)
                ? "http://localhost:5215"
                : portalBaseUrl.Trim().TrimEnd('/');
            _savedSettings.SmtpHost = string.IsNullOrWhiteSpace(smtpHost)
                ? "smtp.gmail.com"
                : smtpHost.Trim();
            _savedSettings.SmtpPort = smtpPort.HasValue && smtpPort.Value is >= 1 and <= 65535
                ? smtpPort.Value
                : 587;
            _savedSettings.AutoSendOnRegister = autoOnRegister;
            _savedSettings.AutoSendOnLogin = autoOnLogin;
            _savedSettings.AutoSendOnEnrollmentApproved = autoOnEnrollmentApproved;

            PersistSettings();

            var (_, configured, _, _) = GetEffectiveSettings();
            if (configured)
            {
                bool changed = false;
                foreach (var rec in _records.Where(r =>
                    (r.Status == StudentMailStatus.NotConfigured || r.Status == StudentMailStatus.Failed) &&
                    IsDeliverableExternalEmail(r.Email, out _)))
                {
                    rec.Status = StudentMailStatus.Pending;
                    rec.ErrorMessage = string.Empty;
                    rec.AttemptCount = 0;
                    queuedForGmail++;
                    changed = true;
                }
                if (changed) SaveRecords();
            }
        }

        TriggerWorker();

        if (queuedForGmail > 0)
        {
            return (true, $"Đã lưu cấu hình Gmail SMTP! Hệ thống đang tự động gửi thêm ra Gmail cho {queuedForGmail} thư trước đó.");
        }

        return (true, "Đã lưu cấu hình gửi thông báo! Khi đã nhập Gmail & App Password, các thông báo mới sẽ tự động gửi song song vào Cổng Sinh viên và Email.");
    }

    public (bool Success, string Message) QueueUnsentRecordsForGmailSync()
    {
        var (_, isConfigured, _, _) = GetEffectiveSettings();
        if (!isConfigured)
        {
            return (false, "Chưa cấu hình Gmail người gửi & Mật khẩu ứng dụng Google (16 ký tự) ở mục 1.");
        }

        int count = 0;
        lock (_syncLock)
        {
            foreach (var rec in _records.Where(r =>
                r.Status != StudentMailStatus.Sent &&
                r.Status != StudentMailStatus.Pending &&
                IsDeliverableExternalEmail(r.Email, out _)))
            {
                rec.Status = StudentMailStatus.Pending;
                rec.ErrorMessage = string.Empty;
                rec.AttemptCount = 0;
                count++;
            }

            if (count > 0)
            {
                SaveRecords();
            }
        }

        if (count == 0)
        {
            return (true, "Tất cả thư có địa chỉ email hợp lệ đều đã được gửi hoặc đang trong hàng đợi gửi Gmail.");
        }

        TriggerWorker();
        return (true, $"Đã đưa {count} thông báo vào hàng đợi gửi bổ sung ra Gmail SMTP!");
    }

    public IReadOnlyList<StudentMailRecord> GetAllRecords()
    {
        lock (_syncLock)
        {
            return _records
                .OrderByDescending(r => r.OccurredAt)
                .ThenByDescending(r => r.Id)
                .Select(CloneRecord)
                .ToList();
        }
    }

    public IReadOnlyList<StudentMailRecord> GetRecordsForStudent(string? email, string? studentCode)
    {
        var normalizedEmail = (email ?? string.Empty).Trim();
        var normalizedCode = (studentCode ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalizedEmail) && string.IsNullOrEmpty(normalizedCode))
        {
            return Array.Empty<StudentMailRecord>();
        }

        lock (_syncLock)
        {
            return _records
                .Where(r => MatchesStudent(r, normalizedEmail, normalizedCode))
                .OrderByDescending(r => r.OccurredAt)
                .ThenByDescending(r => r.Id)
                .Select(CloneRecord)
                .ToList();
        }
    }

    public int GetUnreadCountForStudent(string? email, string? studentCode)
    {
        var normalizedEmail = (email ?? string.Empty).Trim();
        var normalizedCode = (studentCode ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalizedEmail) && string.IsNullOrEmpty(normalizedCode))
        {
            return 0;
        }

        lock (_syncLock)
        {
            return _records.Count(r => !r.IsReadByStudent && MatchesStudent(r, normalizedEmail, normalizedCode));
        }
    }

    public bool IsRecordOwnedByStudent(StudentMailRecord record, string? email, string? studentCode)
    {
        return MatchesStudent(record, (email ?? string.Empty).Trim(), (studentCode ?? string.Empty).Trim());
    }

    public bool MarkAsReadByStudent(int recordId, string? email, string? studentCode)
    {
        var normalizedEmail = (email ?? string.Empty).Trim();
        var normalizedCode = (studentCode ?? string.Empty).Trim();
        lock (_syncLock)
        {
            var rec = _records.FirstOrDefault(r => r.Id == recordId && MatchesStudent(r, normalizedEmail, normalizedCode));
            if (rec == null) return false;
            if (!rec.IsReadByStudent)
            {
                rec.IsReadByStudent = true;
                SaveRecords();
            }
            return true;
        }
    }

    public int MarkAllAsReadByStudent(string? email, string? studentCode)
    {
        var normalizedEmail = (email ?? string.Empty).Trim();
        var normalizedCode = (studentCode ?? string.Empty).Trim();
        int changed = 0;

        lock (_syncLock)
        {
            foreach (var rec in _records.Where(r => !r.IsReadByStudent && MatchesStudent(r, normalizedEmail, normalizedCode)))
            {
                rec.IsReadByStudent = true;
                changed++;
            }

            if (changed > 0)
            {
                SaveRecords();
            }
        }

        return changed;
    }

    public StudentMailRecord? GetRecordById(int id)
    {
        lock (_syncLock)
        {
            var found = _records.FirstOrDefault(r => r.Id == id);
            return found == null ? null : CloneRecord(found);
        }
    }

    public int GetPendingOrFailedCount()
    {
        lock (_syncLock)
        {
            return _records.Count(r =>
                r.Status == StudentMailStatus.Pending ||
                r.Status == StudentMailStatus.Failed);
        }
    }

    /// <summary>
    /// Tương thích chữ ký cũ: xếp hàng thư thông báo Đăng ký / Đăng nhập bằng Gmail cho Sinh viên.
    /// </summary>
    public Task QueueAsync(ApplicationUser user, bool registered) =>
        QueueAccountLetterAsync(user, registered, studentCode: null, authMethod: registered ? "Đăng ký tài khoản Web" : "Đăng nhập Cổng Sinh viên");

    public Task<StudentMailRecord?> QueueAccountLetterAsync(
        ApplicationUser user,
        bool registered,
        string? studentCode,
        string authMethod)
    {
        if (!user.Role.Equals(UserRoles.Student, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<StudentMailRecord?>(null);

        // Chỉ phát hành thư thông báo đăng ký / đăng nhập cho tài khoản sinh viên sử dụng Gmail (@gmail.com)
        if (!IsGmailAddress(user.Email, out var gmail))
            return Task.FromResult<StudentMailRecord?>(null);

        var (settings, isConfigured, _, _) = GetEffectiveSettings();
        if (registered && !settings.AutoSendOnRegister) return Task.FromResult<StudentMailRecord?>(null);
        if (!registered && !settings.AutoSendOnLogin) return Task.FromResult<StudentMailRecord?>(null);

        var subject = registered
            ? "[TCM.EDU] Thư Chào mừng & Xác nhận Đăng ký Tài khoản Sinh viên"
            : "[TCM.EDU] Thư Thông báo Đăng nhập Cổng Thông tin Sinh viên";

        var record = AddRecord(new StudentMailRecord
        {
            Email = gmail,
            FullName = string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName.Trim(),
            Username = user.Username,
            StudentCode = studentCode ?? string.Empty,
            EventType = registered ? StudentMailEventType.Register : StudentMailEventType.Login,
            AuthMethod = string.IsNullOrWhiteSpace(authMethod) ? "Cổng Sinh viên TCM.EDU" : authMethod.Trim(),
            Subject = subject,
            ExtraDetail = string.Empty,
            Status = isConfigured ? StudentMailStatus.Pending : StudentMailStatus.DeliveredPortal,
            ErrorMessage = string.Empty,
            OccurredAt = DateTimeOffset.UtcNow,
            // Đăng nhập định kỳ lưu nhật ký & gửi Gmail nhưng không làm đỏ chuông chưa đọc mỗi lần đăng nhập
            IsReadByStudent = !registered
        });

        if (isConfigured) TriggerWorker();
        return Task.FromResult<StudentMailRecord?>(record);
    }

    public Task<StudentMailRecord?> QueueEnrollmentApprovedLetterAsync(Student student, Course course)
    {
        var (settings, isConfigured, _, _) = GetEffectiveSettings();
        if (!settings.AutoSendOnEnrollmentApproved) return Task.FromResult<StudentMailRecord?>(null);

        bool hasValidEmail = IsValidEmailAddress(student.Email, out var validEmail);
        var emailValue = hasValidEmail ? validEmail : (student.Email ?? string.Empty).Trim();
        var username = hasValidEmail ? validEmail.Split('@')[0] : student.StudentCode;
        bool shouldQueueSmtp = isConfigured && IsDeliverableExternalEmail(emailValue, out _);

        var record = AddRecord(new StudentMailRecord
        {
            Email = emailValue,
            FullName = student.FullName,
            Username = username,
            StudentCode = student.StudentCode,
            EventType = StudentMailEventType.EnrollmentApproved,
            AuthMethod = "Admin phê duyệt đăng ký học phần",
            Subject = $"[TCM.EDU] Xác nhận Đăng ký Học phần {course.CourseCode} thành công",
            ExtraDetail = $"{course.CourseCode} - {course.Title} ({course.Credits} tín chỉ)",
            Status = shouldQueueSmtp ? StudentMailStatus.Pending : StudentMailStatus.DeliveredPortal,
            ErrorMessage = string.Empty,
            OccurredAt = DateTimeOffset.UtcNow,
            IsReadByStudent = false
        });

        if (shouldQueueSmtp) TriggerWorker();
        return Task.FromResult<StudentMailRecord?>(record);
    }

    public Task<StudentMailRecord?> QueueEnrollmentRejectedLetterAsync(Student student, Course course)
    {
        var (settings, isConfigured, _, _) = GetEffectiveSettings();
        if (!settings.AutoSendOnEnrollmentApproved) return Task.FromResult<StudentMailRecord?>(null);

        bool hasValidEmail = IsValidEmailAddress(student.Email, out var validEmail);
        var emailValue = hasValidEmail ? validEmail : (student.Email ?? string.Empty).Trim();
        var username = hasValidEmail ? validEmail.Split('@')[0] : student.StudentCode;
        bool shouldQueueSmtp = isConfigured && IsDeliverableExternalEmail(emailValue, out _);

        var record = AddRecord(new StudentMailRecord
        {
            Email = emailValue,
            FullName = student.FullName,
            Username = username,
            StudentCode = student.StudentCode,
            EventType = StudentMailEventType.EnrollmentRejected,
            AuthMethod = "Phản hồi xét duyệt đăng ký học phần",
            Subject = $"[TCM.EDU] Thông báo kết quả đăng ký học phần {course.CourseCode}",
            ExtraDetail = $"{course.CourseCode} - {course.Title} ({course.Credits} tín chỉ)",
            Status = shouldQueueSmtp ? StudentMailStatus.Pending : StudentMailStatus.DeliveredPortal,
            ErrorMessage = string.Empty,
            OccurredAt = DateTimeOffset.UtcNow,
            IsReadByStudent = false
        });

        if (shouldQueueSmtp) TriggerWorker();
        return Task.FromResult<StudentMailRecord?>(record);
    }

    public async Task<(bool Success, string Message, StudentMailRecord? Record)> SendCustomAdminLetterAsync(
        Student student,
        string subject,
        string customBody,
        string? authMethodLabel = null,
        CancellationToken ct = default)
    {
        bool hasValidEmail = IsValidEmailAddress(student.Email, out var validEmail);
        var emailValue = hasValidEmail ? validEmail : (student.Email ?? string.Empty).Trim();
        var username = hasValidEmail ? validEmail.Split('@')[0] : student.StudentCode;

        var finalSubject = string.IsNullOrWhiteSpace(subject)
            ? "[TCM.EDU] Thư Thông báo chính thức từ Ban Quản trị Hệ thống"
            : subject.Trim();

        var finalBody = string.IsNullOrWhiteSpace(customBody)
            ? "Thông báo xác nhận trạng thái tài khoản & đăng ký học tập của sinh viên trên cổng TCM.EDU."
            : customBody.Trim();

        var (_, isConfigured, _, _) = GetEffectiveSettings();
        bool hasExternalEmail = IsDeliverableExternalEmail(emailValue, out _);
        bool shouldSendSmtp = isConfigured && hasExternalEmail;

        var record = AddRecord(new StudentMailRecord
        {
            Email = emailValue,
            FullName = student.FullName,
            Username = username,
            StudentCode = student.StudentCode,
            EventType = StudentMailEventType.CustomAdminNotice,
            AuthMethod = string.IsNullOrWhiteSpace(authMethodLabel)
                ? "Thông báo trực tiếp từ Ban Quản trị Admin"
                : authMethodLabel.Trim(),
            Subject = finalSubject,
            ExtraDetail = finalBody,
            Status = shouldSendSmtp ? StudentMailStatus.Pending : StudentMailStatus.DeliveredPortal,
            ErrorMessage = string.Empty,
            OccurredAt = DateTimeOffset.UtcNow,
            IsReadByStudent = false
        });

        if (!shouldSendSmtp)
        {
            var note = !hasExternalEmail
                ? "Tài khoản dùng email nội bộ/mẫu nên chỉ gửi qua Cổng Sinh viên."
                : "Để gửi thêm bản sao ra hộp thư Gmail ngoài, cấu hình Gmail & App Password ở mục 1.";
            return (
                true,
                $"Đã gửi thông báo {record.LetterCode} thành công tới Hộp thư Cổng Sinh viên của {student.FullName} ({student.StudentCode})! ({note})",
                record);
        }

        var (sent, smtpMsg) = await TryDeliverRecordNowAsync(record.Id, ct);
        if (sent)
        {
            return (
                true,
                $"Đã gửi thông báo {record.LetterCode} thành công tới Cổng Sinh viên và Email {emailValue} của {student.FullName}!",
                GetRecordById(record.Id));
        }

        return (
            true,
            $"Đã gửi thông báo {record.LetterCode} tới Hộp thư Cổng Sinh viên của {student.FullName} ({student.StudentCode}). Riêng kênh Gmail SMTP chưa gửi được: {smtpMsg}",
            GetRecordById(record.Id));
    }

    public async Task<(bool Success, string Message, int DeliveredPortalCount, int DeliveredEmailCount)> SendBulkAdminLettersAsync(
        IReadOnlyList<(Student Student, string? CourseSummary)> recipients,
        string subject,
        string customBody,
        string authMethodLabel,
        CancellationToken ct = default)
    {
        var distinctRecipients = recipients
            .GroupBy(r => r.Student.Id)
            .Select(g => g.First())
            .ToList();

        if (distinctRecipients.Count == 0)
        {
            return (false, "Không có sinh viên nào phù hợp trong nhóm người nhận đã chọn.", 0, 0);
        }

        var finalSubject = string.IsNullOrWhiteSpace(subject)
            ? "[TCM.EDU] Thông báo dành cho Sinh viên đã đăng ký học phần"
            : subject.Trim();

        var baseBody = string.IsNullOrWhiteSpace(customBody)
            ? "Ban Quản trị & Phòng Đào tạo gửi thông báo tới sinh viên đã đăng ký học phần trên Cổng Thông tin TCM.EDU."
            : customBody.Trim();

        var (_, isConfigured, _, _) = GetEffectiveSettings();
        var createdRecords = new List<StudentMailRecord>(distinctRecipients.Count);

        foreach (var (student, courseSummary) in distinctRecipients)
        {
            bool hasValidEmail = IsValidEmailAddress(student.Email, out var validEmail);
            var emailValue = hasValidEmail ? validEmail : (student.Email ?? string.Empty).Trim();
            var username = hasValidEmail ? validEmail.Split('@')[0] : student.StudentCode;
            bool shouldSendSmtp = isConfigured && IsDeliverableExternalEmail(emailValue, out _);

            var bodyWithCourses = string.IsNullOrWhiteSpace(courseSummary)
                ? baseBody
                : $"{baseBody}\n\nHọc phần đã đăng ký của bạn: {courseSummary}";

            var record = AddRecord(new StudentMailRecord
            {
                Email = emailValue,
                FullName = student.FullName,
                Username = username,
                StudentCode = student.StudentCode,
                EventType = StudentMailEventType.CustomAdminNotice,
                AuthMethod = authMethodLabel,
                Subject = finalSubject,
                ExtraDetail = bodyWithCourses,
                Status = shouldSendSmtp ? StudentMailStatus.Pending : StudentMailStatus.DeliveredPortal,
                ErrorMessage = string.Empty,
                OccurredAt = DateTimeOffset.UtcNow,
                IsReadByStudent = false
            });

            createdRecords.Add(record);
        }

        int deliveredEmailCount = 0;
        int queuedEmailCount = 0;
        string? firstSmtpError = null;

        if (isConfigured)
        {
            var smtpTargets = createdRecords.Where(r => r.Status == StudentMailStatus.Pending).ToList();
            if (smtpTargets.Count <= 3)
            {
                foreach (var rec in smtpTargets)
                {
                    var (ok, err) = await TryDeliverRecordNowAsync(rec.Id, ct);
                    if (ok) deliveredEmailCount++;
                    else firstSmtpError ??= err;
                }
            }
            else
            {
                queuedEmailCount = smtpTargets.Count;
                TriggerWorker();
            }
        }

        int totalPortal = createdRecords.Count;
        string summaryMessage;
        if (!isConfigured)
        {
            summaryMessage = $"Đã gửi thông báo thành công tới Hộp thư Cổng Sinh viên của {totalPortal} sinh viên đã đăng ký học! (Các sinh viên đăng nhập Cổng SV sẽ thấy thông báo ngay lập tức.)";
        }
        else if (queuedEmailCount > 0)
        {
            summaryMessage = $"Đã gửi thông báo tới Cổng Sinh viên của {totalPortal} sinh viên và đưa {queuedEmailCount} email vào hàng đợi gửi Gmail SMTP tự động!";
        }
        else if (firstSmtpError != null)
        {
            summaryMessage = $"Đã gửi thông báo tới Cổng Sinh viên của {totalPortal} sinh viên (và gửi Email thành công {deliveredEmailCount}/{totalPortal}). Lỗi Gmail SMTP: {firstSmtpError}";
        }
        else
        {
            summaryMessage = $"Đã gửi thông báo thành công tới Cổng Sinh viên và Email của {deliveredEmailCount}/{totalPortal} sinh viên!";
        }

        return (true, summaryMessage, totalPortal, deliveredEmailCount);
    }

    public async Task<(bool Success, string Message)> SendTestLetterAsync(string recipientEmail, CancellationToken ct = default)
    {
        if (!IsValidEmailAddress(recipientEmail, out var validEmail))
        {
            return (false, "Vui lòng nhập một địa chỉ email hợp lệ để nhận thư kiểm thử.");
        }

        var (_, isConfigured, _, _) = GetEffectiveSettings();
        if (!isConfigured)
        {
            return (false, "Để kiểm thử gửi email ra ngoài, vui lòng nhập Email người gửi và Mật khẩu ứng dụng Google (16 ký tự) ở mục 1, bấm Lưu cấu hình rồi thử lại.");
        }

        var record = AddRecord(new StudentMailRecord
        {
            Email = validEmail,
            FullName = "Sinh viên Kiểm thử Hệ thống",
            Username = validEmail.Split('@')[0],
            StudentCode = "SV-TEST",
            EventType = StudentMailEventType.Register,
            AuthMethod = "Thư kiểm thử cấu hình từ Trang Admin",
            Subject = "[TCM.EDU] Thư Kiểm thử Kết nối Gmail Thông báo Sinh viên",
            ExtraDetail = "Đây là bức thư thử nghiệm được gửi từ Trung tâm Thư thông báo Admin để xác nhận cấu hình Gmail SMTP hoạt động chính xác.",
            Status = StudentMailStatus.Pending,
            OccurredAt = DateTimeOffset.UtcNow,
            IsReadByStudent = true
        });

        return await TryDeliverRecordNowAsync(record.Id, ct);
    }

    public async Task<(bool Success, string Message)> TryDeliverRecordNowAsync(int recordId, CancellationToken ct = default)
    {
        var record = GetRecordById(recordId);
        if (record == null)
        {
            return (false, "Không tìm thấy bức thư cần gửi.");
        }

        var (settings, isConfigured, _, _) = GetEffectiveSettings();
        if (!isConfigured)
        {
            if (record.Status == StudentMailStatus.NotConfigured)
            {
                UpdateRecordStatus(recordId, StudentMailStatus.DeliveredPortal, string.Empty, incrementAttempt: false);
            }
            return (false, $"Thông báo {record.LetterCode} đã hiển thị trên Hộp thư Cổng Sinh viên. Để gửi thêm ra Gmail ngoài, hãy cấu hình Gmail & Mật khẩu ứng dụng Google (16 ký tự) ở mục 1.");
        }

        if (!IsValidEmailAddress(record.Email, out _))
        {
            UpdateRecordStatus(recordId, StudentMailStatus.DeliveredPortal, "Sinh viên chưa có địa chỉ email hợp lệ (đã gửi trên Cổng Sinh viên).", incrementAttempt: false);
            return (false, $"Sinh viên {record.FullName} chưa có địa chỉ email hợp lệ để gửi SMTP (thông báo đã có trên Cổng Sinh viên).");
        }

        try
        {
            var fromAddress = new MailAddress(settings.SenderEmail, settings.SenderDisplayName, Encoding.UTF8);
            using var message = BuildMailMessage(record, fromAddress, settings);
            using var smtp = new SmtpClient(settings.SmtpHost, settings.SmtpPort)
            {
                EnableSsl = true,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(settings.SenderEmail, settings.AppPassword.Replace(" ", string.Empty))
            };

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(20));
            await smtp.SendMailAsync(message, timeoutCts.Token);

            UpdateRecordStatus(recordId, StudentMailStatus.Sent, string.Empty, incrementAttempt: true, sentAt: DateTimeOffset.UtcNow);
            _logger.LogInformation("Đã gửi thành công bức thư {LetterCode} tới Email {Email}.", record.LetterCode, record.Email);
            return (true, $"Đã gửi thành công bức thư {record.LetterCode} về Email {record.Email}!");
        }
        catch (SmtpException ex)
        {
            var friendly = ex.Message.Contains("5.7.8", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("Authentication", StringComparison.OrdinalIgnoreCase)
                ? "Gmail từ chối đăng nhập SMTP: hãy kiểm tra lại Gmail gửi và dùng Mật khẩu ứng dụng Google (16 ký tự), không dùng mật khẩu Gmail thường."
                : $"Lỗi SMTP ({settings.SmtpHost}:{settings.SmtpPort}): {ex.Message}";
            UpdateRecordStatus(recordId, StudentMailStatus.Failed, friendly, incrementAttempt: true);
            _logger.LogWarning(ex, "Gửi thư {LetterCode} tới {Email} thất bại.", record.LetterCode, record.Email);
            return (false, friendly);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            var friendly = $"Không thể kết nối máy chủ SMTP ({settings.SmtpHost}:{settings.SmtpPort}): {ex.Message}";
            UpdateRecordStatus(recordId, StudentMailStatus.Failed, friendly, incrementAttempt: true);
            _logger.LogWarning(ex, "Gửi thư {LetterCode} tới {Email} gặp sự cố.", record.LetterCode, record.Email);
            return (false, friendly);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        MigrateLegacyOutboxFiles();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingQueueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Lỗi vòng lặp gửi thư thông báo sinh viên.");
            }

            try
            {
                await _signal.WaitAsync(TimeSpan.FromSeconds(20), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task ProcessPendingQueueAsync(CancellationToken ct)
    {
        var (_, isConfigured, _, _) = GetEffectiveSettings();
        if (!isConfigured) return;

        List<int> pendingIds;
        lock (_syncLock)
        {
            pendingIds = _records
                .Where(r => r.Status == StudentMailStatus.Pending && r.AttemptCount < 3)
                .OrderBy(r => r.OccurredAt)
                .Select(r => r.Id)
                .ToList();
        }

        foreach (var id in pendingIds)
        {
            ct.ThrowIfCancellationRequested();
            await TryDeliverRecordNowAsync(id, ct);
        }
    }

    /// <summary>
    /// Kết xuất nội dung HTML trang trọng như một bức thư chính thức của Trường Đại học TCM.EDU
    /// (tương thích 100% Gmail Web, Gmail Mobile, Cổng Sinh viên và xem trước trên trang Admin).
    /// </summary>
    public string RenderLetterHtml(StudentMailRecord record)
    {
        var (settings, _, _, _) = GetEffectiveSettings();
        var vnTime = record.OccurredAt.ToOffset(TimeSpan.FromHours(7));
        var dateLine = $"Hà Nội, ngày {vnTime:dd} tháng {vnTime:MM} năm {vnTime:yyyy}";
        var timeFull = vnTime.ToString("HH:mm 'ngày' dd/MM/yyyy '(Giờ Việt Nam)'");

        string heading;
        string leadParagraph;
        string bodyBlockHtml;
        string closingNote;

        switch (record.EventType)
        {
            case StudentMailEventType.Register:
                heading = "THƯ CHÀO MỪNG &amp; XÁC NHẬN ĐĂNG KÝ TÀI KHOẢN SINH VIÊN";
                leadParagraph = $"Ban Quản trị Hệ thống &amp; Phòng Đào tạo <strong>Trường Đại học TCM.EDU</strong> trân trọng chào mừng bạn đã đăng ký tài khoản thành công trên Cổng Thông tin Sinh viên trực tuyến vào lúc <strong>{WebUtility.HtmlEncode(timeFull)}</strong>.";
                bodyBlockHtml = """
                    <p style="margin:0 0 10px 0;color:#1e293b;font-size:14.5px;line-height:1.7;">
                        Từ thời điểm này, tài khoản sinh viên của bạn đã chính thức được kích hoạt. Bạn có thể đăng nhập ngay vào hệ thống để thực hiện các bước tiếp theo:
                    </p>
                    <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="background:#f8fafc;border-left:4px solid #1d4ed8;border-radius:0 8px 8px 0;margin:12px 0 16px 0;">
                        <tr><td style="padding:12px 16px;font-size:14px;color:#334155;line-height:1.75;">
                            <strong>1.</strong> Kiểm tra hồ sơ cá nhân, mã số sinh viên và ngành đào tạo.<br/>
                            <strong>2.</strong> Chọn học phần tại mục <em>Đăng ký khóa học</em> để gửi Phòng Đào tạo xét duyệt.<br/>
                            <strong>3.</strong> Theo dõi Thời khóa biểu tuần, Bảng điểm hệ 10, Học phí và Dịch vụ trực tuyến.
                        </td></tr>
                    </table>
                    """;
                closingNote = "Nếu bạn không thực hiện đăng ký tài khoản này, vui lòng phản hồi trực tiếp bức thư này để Ban Quản trị hỗ trợ kiểm tra và bảo vệ tài khoản kịp thời.";
                break;

            case StudentMailEventType.EnrollmentApproved:
                heading = "THƯ XÁC NHẬN ĐĂNG KÝ HỌC PHẦN THÀNH CÔNG";
                leadParagraph = $"Phòng Đào tạo &amp; Ban Quản trị Hệ thống <strong>Trường Đại học TCM.EDU</strong> trân trọng thông báo yêu cầu đăng ký học phần của bạn đã được <strong>Admin phê duyệt chính thức</strong> vào lúc <strong>{WebUtility.HtmlEncode(timeFull)}</strong>.";
                bodyBlockHtml = $"""
                    <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="background:#ecfdf5;border:1px solid #a7f3d0;border-radius:8px;margin:12px 0 16px 0;">
                        <tr><td style="padding:14px 16px;font-size:14.5px;color:#065f46;line-height:1.65;">
                            <strong>Học phần đã được xác nhận:</strong><br/>
                            <span style="font-size:15.5px;font-weight:700;color:#047857;">{WebUtility.HtmlEncode(record.ExtraDetail)}</span>
                        </td></tr>
                    </table>
                    <p style="margin:0 0 12px 0;color:#1e293b;font-size:14.5px;line-height:1.7;">
                        Lịch học theo tuần và danh mục công nợ học phí của học phần này đã được đồng bộ tự động trên Cổng Thông tin Sinh viên. Vui lòng truy cập mục <strong>Lịch học</strong> và <strong>Học phí</strong> để theo dõi đầy đủ.
                    </p>
                    """;
                closingNote = "Mọi thắc mắc về thời khóa biểu hoặc học phí, sinh viên vui lòng liên hệ Phòng Đào tạo TCM.EDU.";
                break;

            case StudentMailEventType.EnrollmentRejected:
                heading = "THÔNG BÁO KẾT QUẢ XÉT DUYỆT ĐĂNG KÝ HỌC PHẦN";
                leadParagraph = $"Phòng Đào tạo &amp; Ban Quản trị Hệ thống <strong>Trường Đại học TCM.EDU</strong> thông báo yêu cầu đăng ký học phần của bạn tạm thời <strong>chưa được phê duyệt</strong> vào lúc <strong>{WebUtility.HtmlEncode(timeFull)}</strong>.";
                bodyBlockHtml = $"""
                    <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="background:#fef2f2;border:1px solid #fecaca;border-radius:8px;margin:12px 0 16px 0;">
                        <tr><td style="padding:14px 16px;font-size:14.5px;color:#991b1b;line-height:1.65;">
                            <strong>Học phần chưa được duyệt:</strong><br/>
                            <span style="font-size:15.5px;font-weight:700;color:#b91c1c;">{WebUtility.HtmlEncode(record.ExtraDetail)}</span>
                        </td></tr>
                    </table>
                    <p style="margin:0 0 12px 0;color:#1e293b;font-size:14.5px;line-height:1.7;">
                        Bạn có thể kiểm tra lại danh sách học phần đang mở tại mục <strong>Đăng ký khóa học</strong> để gửi lại yêu cầu hoặc liên hệ Phòng Đào tạo để được hướng dẫn chi tiết.
                    </p>
                    """;
                closingNote = "Nếu có thắc mắc về điều kiện tiên quyết hoặc sĩ số lớp, sinh viên vui lòng liên hệ Phòng Đào tạo TCM.EDU.";
                break;

            case StudentMailEventType.CustomAdminNotice:
                heading = WebUtility.HtmlEncode(record.Subject.Replace("[TCM.EDU]", string.Empty).Trim().ToUpperInvariant());
                leadParagraph = $"Ban Quản trị Hệ thống <strong>Trường Đại học TCM.EDU</strong> gửi tới bạn bức thư thông báo chính thức được phát hành vào lúc <strong>{WebUtility.HtmlEncode(timeFull)}</strong>.";
                bodyBlockHtml = $"""
                    <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="background:#f8fafc;border:1px solid #cbd5e1;border-left:4px solid #1d4ed8;border-radius:0 8px 8px 0;margin:12px 0 16px 0;">
                        <tr><td style="padding:14px 18px;font-size:14.5px;color:#1e293b;line-height:1.75;white-space:pre-line;">{WebUtility.HtmlEncode(record.ExtraDetail)}</td></tr>
                    </table>
                    """;
                closingNote = "Vui lòng theo dõi Cổng Thông tin Sinh viên hoặc liên hệ trực tiếp Phòng Đào tạo nếu bạn cần thêm thông tin hỗ trợ.";
                break;

            default:
                heading = "THƯ THÔNG BÁO ĐĂNG NHẬP CỔNG THÔNG TIN SINH VIÊN";
                leadParagraph = $"Hệ thống Quản lý Đào tạo <strong>Trường Đại học TCM.EDU</strong> trân trọng thông báo tài khoản sinh viên của bạn vừa thực hiện đăng nhập thành công vào lúc <strong>{WebUtility.HtmlEncode(timeFull)}</strong>.";
                bodyBlockHtml = """
                    <p style="margin:0 0 12px 0;color:#1e293b;font-size:14.5px;line-height:1.7;">
                        Đây là thư xác nhận bảo mật tự động được gửi mỗi khi tài khoản sinh viên truy cập hệ thống, giúp bạn kiểm soát an toàn thông tin học tập, bảng điểm và dịch vụ trực tuyến của mình.
                    </p>
                    """;
                closingNote = "Nếu bạn là người thực hiện đăng nhập này, bạn có thể yên tâm bỏ qua thư. Trường hợp phát hiện truy cập bất thường, vui lòng liên hệ ngay Ban Quản trị TCM.EDU.";
                break;
        }

        if (!string.IsNullOrWhiteSpace(record.ExtraDetail) && record.EventType == StudentMailEventType.Register)
        {
            bodyBlockHtml += $"""
                <p style="margin:0 0 12px 0;padding:10px 14px;background:#eff6ff;border:1px solid #bfdbfe;border-radius:6px;font-size:13.5px;color:#1e3a8a;">
                    <strong>Ghi chú từ Ban Quản trị:</strong> {WebUtility.HtmlEncode(record.ExtraDetail)}
                </p>
                """;
        }

        var studentCodeDisplay = string.IsNullOrWhiteSpace(record.StudentCode) ? "Đang đồng bộ" : record.StudentCode;
        var emailDisplay = string.IsNullOrWhiteSpace(record.Email) ? "Cổng Sinh viên" : record.Email;
        var portalUrl = string.IsNullOrWhiteSpace(settings.PortalBaseUrl) ? "http://localhost:5215" : settings.PortalBaseUrl;
        var stampDate = vnTime.ToString("dd/MM/yyyy");

        return $"""
<!DOCTYPE html>
<html lang="vi">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>{WebUtility.HtmlEncode(record.Subject)}</title>
</head>
<body style="margin:0;padding:24px 12px;background-color:#eef3fa;font-family:'Segoe UI',Arial,Helvetica,sans-serif;color:#1e293b;">
  <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="max-width:650px;margin:0 auto;background-color:#ffffff;border:1px solid #d5e1f2;border-radius:12px;overflow:hidden;box-shadow:0 12px 32px rgba(15,41,92,0.10);">
    <tr>
      <td style="background:linear-gradient(135deg,#0f295c 0%,#1d4ed8 100%);background-color:#0f295c;padding:24px 32px;color:#ffffff;">
        <table role="presentation" cellpadding="0" cellspacing="0" width="100%">
          <tr>
            <td style="vertical-align:middle;">
              <div style="font-size:11px;letter-spacing:2px;text-transform:uppercase;color:#bfdbfe;font-weight:700;">CỔNG THÔNG TIN ĐÀO TẠO CHÍNH THỨC</div>
              <div style="font-size:22px;font-weight:900;letter-spacing:0.5px;margin-top:4px;color:#ffffff;">TCM.EDU UNIVERSITY</div>
              <div style="font-size:12.5px;color:#dbeafe;margin-top:2px;">Phòng Đào tạo &amp; Ban Quản trị Hệ thống Sinh viên</div>
            </td>
            <td align="right" style="vertical-align:middle;white-space:nowrap;">
              <div style="display:inline-block;padding:6px 12px;border:1px solid rgba(255,255,255,0.35);border-radius:999px;font-size:11.5px;font-weight:700;color:#ffffff;background:rgba(255,255,255,0.12);">
                Số: {WebUtility.HtmlEncode(record.LetterCode)}
              </div>
            </td>
          </tr>
        </table>
      </td>
    </tr>

    <tr>
      <td style="padding:18px 32px 6px 32px;border-bottom:1px solid #f1f5f9;">
        <table role="presentation" cellpadding="0" cellspacing="0" width="100%">
          <tr>
            <td style="font-size:12.5px;color:#64748b;font-weight:600;">THƯ THÔNG BÁO ĐIỆN TỬ</td>
            <td align="right" style="font-size:13px;color:#475569;font-style:italic;">{WebUtility.HtmlEncode(dateLine)}</td>
          </tr>
        </table>
      </td>
    </tr>

    <tr>
      <td style="padding:24px 32px 16px 32px;">
        <h1 style="margin:0 0 18px 0;font-size:18px;line-height:1.4;color:#0f295c;text-align:center;font-weight:800;letter-spacing:0.3px;">
          {heading}
        </h1>

        <p style="margin:0 0 12px 0;font-size:15px;color:#0f172a;">
          Kính gửi sinh viên <strong>{WebUtility.HtmlEncode(record.FullName)}</strong>,
        </p>

        <p style="margin:0 0 16px 0;font-size:14.5px;line-height:1.7;color:#1e293b;">
          {leadParagraph}
        </p>

        <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="border-collapse:collapse;margin:14px 0 18px 0;border:1px solid #dbe6f5;border-radius:8px;overflow:hidden;">
          <tr style="background:#f8fbff;">
            <td colspan="2" style="padding:10px 14px;font-size:12.5px;font-weight:800;color:#0f295c;text-transform:uppercase;letter-spacing:0.5px;border-bottom:1px solid #dbe6f5;">
              Thông tin Ghi nhận Hồ sơ &amp; Thông báo
            </td>
          </tr>
          <tr>
            <td style="padding:9px 14px;font-size:13.5px;color:#64748b;width:38%;border-bottom:1px solid #f1f5f9;">Họ và tên sinh viên</td>
            <td style="padding:9px 14px;font-size:13.5px;color:#0f172a;font-weight:700;border-bottom:1px solid #f1f5f9;">{WebUtility.HtmlEncode(record.FullName)}</td>
          </tr>
          <tr>
            <td style="padding:9px 14px;font-size:13.5px;color:#64748b;border-bottom:1px solid #f1f5f9;">Mã số sinh viên</td>
            <td style="padding:9px 14px;font-size:13.5px;color:#1d4ed8;font-weight:800;border-bottom:1px solid #f1f5f9;">{WebUtility.HtmlEncode(studentCodeDisplay)}</td>
          </tr>
          <tr>
            <td style="padding:9px 14px;font-size:13.5px;color:#64748b;border-bottom:1px solid #f1f5f9;">Tài khoản / Email</td>
            <td style="padding:9px 14px;font-size:13.5px;color:#0f172a;font-weight:600;border-bottom:1px solid #f1f5f9;">{WebUtility.HtmlEncode(record.Username)} ({WebUtility.HtmlEncode(emailDisplay)})</td>
          </tr>
          <tr>
            <td style="padding:9px 14px;font-size:13.5px;color:#64748b;border-bottom:1px solid #f1f5f9;">Hình thức phát hành</td>
            <td style="padding:9px 14px;font-size:13.5px;color:#0f172a;border-bottom:1px solid #f1f5f9;">{WebUtility.HtmlEncode(record.AuthMethod)}</td>
          </tr>
          <tr>
            <td style="padding:9px 14px;font-size:13.5px;color:#64748b;">Thời gian hệ thống</td>
            <td style="padding:9px 14px;font-size:13.5px;color:#0f172a;">{WebUtility.HtmlEncode(timeFull)}</td>
          </tr>
        </table>

        {bodyBlockHtml}

        <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="margin:20px 0 18px 0;">
          <tr>
            <td align="center">
              <a href="{WebUtility.HtmlEncode(portalUrl)}" target="_blank"
                 style="display:inline-block;padding:12px 26px;background-color:#1d4ed8;color:#ffffff;text-decoration:none;font-weight:700;font-size:14px;border-radius:999px;letter-spacing:0.2px;">
                Truy cập Cổng Sinh viên TCM.EDU &rarr;
              </a>
            </td>
          </tr>
        </table>

        <p style="margin:0 0 22px 0;font-size:13.5px;line-height:1.65;color:#475569;font-style:italic;">
          {WebUtility.HtmlEncode(closingNote)}
        </p>

        <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="border-top:1px dashed #cbd5e1;padding-top:18px;">
          <tr>
            <td style="vertical-align:bottom;font-size:12.5px;color:#64748b;line-height:1.6;">
              <strong>Nơi nhận:</strong><br/>
              - Sinh viên {WebUtility.HtmlEncode(record.FullName)};<br/>
              - Hộp thư điện tử Cổng Sinh viên &amp; Hồ sơ Phòng Đào tạo.
            </td>
            <td align="center" style="width:245px;vertical-align:top;">
              <div style="font-size:12px;font-weight:800;color:#0f295c;text-transform:uppercase;">TM. BAN QUẢN TRỊ HỆ THỐNG</div>
              <div style="font-size:11.5px;color:#475569;margin-bottom:10px;">PHÒNG ĐÀO TẠO TCM.EDU</div>
              <div style="display:inline-block;border:2.5px solid #c81e1e;border-radius:8px;padding:6px 14px;color:#c81e1e;font-weight:900;font-size:11.5px;letter-spacing:0.8px;background:#fff5f5;margin:2px 0 8px 0;">
                &#9733; ĐÃ XÁC THỰC &bull; TCM.EDU &#9733;<br/>
                <span style="font-size:10px;font-weight:700;letter-spacing:0.3px;">KÝ SỐ NGÀY {stampDate}</span>
              </div>
              <div style="font-size:13.5px;font-weight:800;color:#0f295c;">{WebUtility.HtmlEncode(settings.SenderDisplayName)}</div>
            </td>
          </tr>
        </table>
      </td>
    </tr>

    <tr>
      <td style="background:#f8fafc;border-top:1px solid #e2e8f0;padding:14px 32px;text-align:center;font-size:12px;color:#64748b;line-height:1.6;">
        <strong>Trường Đại học Công nghệ &amp; Quản lý TCM.EDU</strong> &middot; Hệ thống Cổng Thông tin Sinh viên<br/>
        Thư được phát hành tự động từ Trang Quản trị Admin TCM.EDU. Mã tra cứu: <strong>{WebUtility.HtmlEncode(record.LetterCode)}</strong>
      </td>
    </tr>
  </table>
</body>
</html>
""";
    }

    private MailMessage BuildMailMessage(StudentMailRecord record, MailAddress from, StudentMailSettings settings)
    {
        var vnTime = record.OccurredAt.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm 'ngày' dd/MM/yyyy");
        var plainBody = new StringBuilder();
        plainBody.AppendLine($"TRƯỜNG ĐẠI HỌC TCM.EDU — THƯ THÔNG BÁO (Số: {record.LetterCode})");
        plainBody.AppendLine();
        plainBody.AppendLine($"Kính gửi sinh viên {record.FullName},");
        plainBody.AppendLine();
        plainBody.AppendLine(record.EventType switch
        {
            StudentMailEventType.Register => $"Chúc mừng bạn đã đăng ký tài khoản sinh viên TCM.EDU thành công lúc {vnTime} (Giờ Việt Nam).",
            StudentMailEventType.EnrollmentApproved => $"Yêu cầu đăng ký học phần ({record.ExtraDetail}) của bạn đã được Admin phê duyệt thành công lúc {vnTime}.",
            StudentMailEventType.EnrollmentRejected => $"Yêu cầu đăng ký học phần ({record.ExtraDetail}) của bạn tạm thời chưa được phê duyệt lúc {vnTime}.",
            StudentMailEventType.CustomAdminNotice => record.ExtraDetail,
            _ => $"Tài khoản sinh viên của bạn vừa đăng nhập thành công vào Cổng Thông tin Sinh viên TCM.EDU lúc {vnTime} (Giờ Việt Nam)."
        });
        plainBody.AppendLine();
        plainBody.AppendLine($"- Mã sinh viên: {(string.IsNullOrWhiteSpace(record.StudentCode) ? "Đang đồng bộ" : record.StudentCode)}");
        plainBody.AppendLine($"- Tài khoản: {record.Username} ({record.Email})");
        plainBody.AppendLine($"- Hình thức: {record.AuthMethod}");
        plainBody.AppendLine($"- Cổng Sinh viên: {settings.PortalBaseUrl}");
        plainBody.AppendLine();
        plainBody.AppendLine("Trân trọng,");
        plainBody.AppendLine(settings.SenderDisplayName);

        var message = new MailMessage
        {
            From = from,
            Subject = record.Subject,
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            Body = plainBody.ToString()
        };
        message.To.Add(new MailAddress(record.Email, record.FullName, Encoding.UTF8));

        var html = RenderLetterHtml(record);
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, MediaTypeNames.Text.Html));
        return message;
    }

    private static bool MatchesStudent(StudentMailRecord record, string normalizedEmail, string normalizedCode)
    {
        bool emailMatch = !string.IsNullOrEmpty(normalizedEmail) &&
                          !string.IsNullOrWhiteSpace(record.Email) &&
                          record.Email.Trim().Equals(normalizedEmail, StringComparison.OrdinalIgnoreCase);

        bool codeMatch = !string.IsNullOrEmpty(normalizedCode) &&
                         !string.IsNullOrWhiteSpace(record.StudentCode) &&
                         record.StudentCode.Trim().Equals(normalizedCode, StringComparison.OrdinalIgnoreCase);

        return emailMatch || codeMatch;
    }

    private StudentMailRecord AddRecord(StudentMailRecord record)
    {
        lock (_syncLock)
        {
            record.Id = _nextId++;
            var vnYear = record.OccurredAt.ToOffset(TimeSpan.FromHours(7)).Year;
            record.LetterCode = $"TCM-TB-{vnYear}-{record.Id:D4}";
            _records.Add(record);
            SaveRecords();
            return CloneRecord(record);
        }
    }

    private void UpdateRecordStatus(
        int id,
        string status,
        string errorMessage,
        bool incrementAttempt,
        DateTimeOffset? sentAt = null)
    {
        lock (_syncLock)
        {
            var rec = _records.FirstOrDefault(r => r.Id == id);
            if (rec == null) return;
            rec.Status = status;
            rec.ErrorMessage = errorMessage;
            if (incrementAttempt) rec.AttemptCount++;
            if (sentAt.HasValue) rec.SentAt = sentAt.Value;
            SaveRecords();
        }
    }

    private void TriggerWorker()
    {
        try
        {
            if (_signal.CurrentCount == 0) _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already signaled
        }
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return;
            var json = File.ReadAllText(_settingsPath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<StudentMailSettings>(json);
            if (parsed != null)
            {
                if (string.IsNullOrWhiteSpace(parsed.SmtpHost)) parsed.SmtpHost = "smtp.gmail.com";
                if (parsed.SmtpPort <= 0) parsed.SmtpPort = 587;
                _savedSettings = parsed;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể đọc mail_settings.json, dùng cấu hình mặc định.");
        }
    }

    private void PersistSettings()
    {
        var json = JsonSerializer.Serialize(_savedSettings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_settingsPath, json, Encoding.UTF8);
    }

    private void LoadRecords()
    {
        lock (_syncLock)
        {
            _records.Clear();
            if (!File.Exists(_logCsvPath))
            {
                SaveRecords();
                return;
            }

            bool migrated = false;
            foreach (var r in CsvHelper.ReadAllRows(_logCsvPath))
            {
                if (r.Length < 15) continue;
                var status = r[10];
                var errorMsg = r[11];
                if (status == StudentMailStatus.NotConfigured)
                {
                    status = StudentMailStatus.DeliveredPortal;
                    errorMsg = string.Empty;
                    migrated = true;
                }

                bool isRead = r.Length >= 16 && bool.TryParse(r[15], out var parsedRead) && parsedRead;

                _records.Add(new StudentMailRecord
                {
                    Id = int.Parse(r[0]),
                    LetterCode = r[1],
                    Email = r[2],
                    FullName = r[3],
                    Username = r[4],
                    StudentCode = r[5],
                    EventType = r[6],
                    AuthMethod = r[7],
                    Subject = r[8],
                    ExtraDetail = r[9],
                    Status = status,
                    ErrorMessage = errorMsg,
                    OccurredAt = DateTimeOffset.Parse(r[12], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                    SentAt = string.IsNullOrEmpty(r[13]) ? null : DateTimeOffset.Parse(r[13], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                    AttemptCount = int.Parse(r[14]),
                    IsReadByStudent = isRead
                });
            }

            _nextId = _records.Select(x => x.Id).DefaultIfEmpty(0).Max() + 1;
            if (migrated)
            {
                SaveRecords();
            }
        }
    }

    private void SaveRecords()
    {
        var rows = _records.Select(x => new[]
        {
            x.Id.ToString(),
            x.LetterCode,
            x.Email,
            x.FullName,
            x.Username,
            x.StudentCode,
            x.EventType,
            x.AuthMethod,
            x.Subject,
            x.ExtraDetail,
            x.Status,
            x.ErrorMessage,
            x.OccurredAt.ToString("O", CultureInfo.InvariantCulture),
            x.SentAt?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty,
            x.AttemptCount.ToString(),
            x.IsReadByStudent.ToString()
        });
        CsvHelper.WriteAllRows(_logCsvPath, LogHeaders, rows);
    }

    private sealed record LegacyLetter(string Email, string FullName, bool Registered, DateTimeOffset OccurredAt);

    private void MigrateLegacyOutboxFiles()
    {
        if (!Directory.Exists(_legacyOutbox)) return;
        foreach (var file in Directory.GetFiles(_legacyOutbox, "*.json"))
        {
            try
            {
                var raw = File.ReadAllText(file, Encoding.UTF8);
                var legacy = JsonSerializer.Deserialize<LegacyLetter>(raw);
                if (legacy != null && IsValidEmailAddress(legacy.Email, out var validEmail))
                {
                    var (_, configured, _, _) = GetEffectiveSettings();
                    AddRecord(new StudentMailRecord
                    {
                        Email = validEmail,
                        FullName = legacy.FullName,
                        Username = validEmail.Split('@')[0],
                        EventType = legacy.Registered ? StudentMailEventType.Register : StudentMailEventType.Login,
                        AuthMethod = legacy.Registered ? "Đăng ký bằng Gmail" : "Đăng nhập bằng Gmail",
                        Subject = legacy.Registered
                            ? "[TCM.EDU] Thư Chào mừng & Xác nhận Đăng ký Tài khoản Sinh viên"
                            : "[TCM.EDU] Thư Thông báo Đăng nhập Cổng Thông tin Sinh viên",
                        Status = configured ? StudentMailStatus.Pending : StudentMailStatus.DeliveredPortal,
                        OccurredAt = legacy.OccurredAt,
                        IsReadByStudent = !legacy.Registered
                    });
                }
                File.Delete(file);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Bỏ qua tệp outbox cũ {File}.", file);
            }
        }
    }

    private static StudentMailRecord CloneRecord(StudentMailRecord r) => new()
    {
        Id = r.Id,
        LetterCode = r.LetterCode,
        Email = r.Email,
        FullName = r.FullName,
        Username = r.Username,
        StudentCode = r.StudentCode,
        EventType = r.EventType,
        AuthMethod = r.AuthMethod,
        Subject = r.Subject,
        ExtraDetail = r.ExtraDetail,
        Status = r.Status,
        ErrorMessage = r.ErrorMessage,
        OccurredAt = r.OccurredAt,
        SentAt = r.SentAt,
        AttemptCount = r.AttemptCount,
        IsReadByStudent = r.IsReadByStudent
    };
}
