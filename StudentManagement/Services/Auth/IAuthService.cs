using StudentManagement.Models;
using StudentManagement.Repositories.Interfaces;

namespace StudentManagement.Services.Auth;

/// <summary>
/// [SRP & DIP] Điều phối nghiệp vụ Đăng ký và Đăng nhập (trả về JWT Token).
/// Tự động tạo hồ sơ Student/Instructor tương ứng khi người dùng mới đăng ký tài khoản.
/// </summary>
public interface IAuthService
{
    Task<(bool Success, string? ErrorMessage, AuthResponse? Response)> RegisterAsync(RegisterRequest request);
    Task<(bool Success, string? ErrorMessage, AuthResponse? Response)> LoginAsync(LoginRequest request);
    Task<(bool Success, string? ErrorMessage, AuthResponse? Response)> LoginWithGoogleStudentAsync(string email, string fullName);
}

public class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly IStudentRepository _studentRepository;
    private readonly IInstructorRepository _instructorRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly StudentAccountMail _mail;

    public AuthService(
        IUserRepository userRepository,
        IStudentRepository studentRepository,
        IInstructorRepository instructorRepository,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        StudentAccountMail mail)
    {
        _userRepository = userRepository;
        _studentRepository = studentRepository;
        _instructorRepository = instructorRepository;
        _passwordHasher = passwordHasher;
        _jwtTokenGenerator = jwtTokenGenerator;
        _mail = mail;
    }

    public async Task<(bool Success, string? ErrorMessage, AuthResponse? Response)> RegisterAsync(RegisterRequest request)
    {
        var username = request.Username.Trim();
        var email = request.Email.Trim();

        if (!UserRoles.All.Contains(request.Role))
        {
            return (false, "Vai trò không hợp lệ. Chỉ chấp nhận: Admin, Instructor, Student.", null);
        }

        if (await _userRepository.ExistsByUsernameAsync(username))
        {
            return (false, $"Tên đăng nhập '{username}' đã tồn tại.", null);
        }

        if (await _userRepository.ExistsByEmailAsync(email))
        {
            return (false, $"Email '{email}' đã được sử dụng.", null);
        }

        var user = new ApplicationUser
        {
            Username = username,
            Email = email,
            FullName = request.FullName.Trim(),
            PasswordHash = _passwordHasher.HashPassword(request.Password),
            Role = request.Role
        };

        await _userRepository.AddAsync(user);
        await EnsureDomainProfileAsync(user);

        return await CompleteAuthenticationAsync(user, registered: true, authMethod: "Đăng ký tài khoản trực tiếp bằng Gmail");
    }

    public async Task<(bool Success, string? ErrorMessage, AuthResponse? Response)> LoginAsync(LoginRequest request)
    {
        var user = await _userRepository.GetByUsernameOrEmailAsync(request.UsernameOrEmail);
        if (user == null || !_passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
        {
            return (false, "Tên đăng nhập/Email hoặc mật khẩu không chính xác.", null);
        }

        return await CompleteAuthenticationAsync(user, registered: false, authMethod: "Đăng nhập Cổng Sinh viên bằng Gmail / Mật khẩu");
    }

    /// <summary>
    /// Đăng nhập bằng Google (Firebase) DÀNH RIÊNG CHO SINH VIÊN.
    /// Tài khoản Admin và Giảng viên (Instructor) bị chặn đăng nhập qua Google và phải dùng mật khẩu.
    /// Nếu Email Google chưa có tài khoản, hệ thống tự động tạo tài khoản Student + mã SVxxx.
    /// </summary>
    public async Task<(bool Success, string? ErrorMessage, AuthResponse? Response)> LoginWithGoogleStudentAsync(string email, string fullName)
    {
        var normalizedEmail = email.Trim();
        if (string.IsNullOrWhiteSpace(normalizedEmail))
        {
            return (false, "Email Google không hợp lệ.", null);
        }

        var existingUser = await _userRepository.GetByUsernameOrEmailAsync(normalizedEmail);
        if (existingUser != null)
        {
            if (!existingUser.Role.Equals(UserRoles.Student, StringComparison.OrdinalIgnoreCase))
            {
                return (false,
                    $"Email '{normalizedEmail}' thuộc tài khoản {existingUser.Role}. Đăng nhập bằng Google chỉ áp dụng cho Sinh viên — Admin và Giảng viên vui lòng đăng nhập bằng mật khẩu.",
                    null);
            }

            await EnsureDomainProfileAsync(existingUser);
            return await CompleteAuthenticationAsync(existingUser, registered: false, authMethod: "Đăng nhập bằng Google (Firebase Gmail)");
        }

        // Tự động tạo tài khoản Sinh viên mới từ Google Email
        var baseUsername = new string(normalizedEmail.Split('@')[0]
            .Where(c => char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-')
            .ToArray());
        if (string.IsNullOrWhiteSpace(baseUsername))
        {
            baseUsername = "student";
        }

        var candidateUsername = baseUsername;
        int suffix = 1;
        while (await _userRepository.ExistsByUsernameAsync(candidateUsername))
        {
            candidateUsername = $"{baseUsername}{suffix++}";
        }

        var newUser = new ApplicationUser
        {
            Username = candidateUsername,
            Email = normalizedEmail,
            FullName = string.IsNullOrWhiteSpace(fullName) ? candidateUsername : fullName.Trim(),
            PasswordHash = _passwordHasher.HashPassword($"GgAuth_{Guid.NewGuid():N}!9"),
            Role = UserRoles.Student
        };

        await _userRepository.AddAsync(newUser);
        await EnsureDomainProfileAsync(newUser);

        return await CompleteAuthenticationAsync(newUser, registered: true, authMethod: "Đăng ký mới qua Google Sign-In (Firebase Gmail)");
    }

    private async Task<(bool, string?, AuthResponse?)> CompleteAuthenticationAsync(ApplicationUser user, bool registered, string authMethod)
    {
        var (token, expiration) = _jwtTokenGenerator.GenerateToken(user);
        string? studentCode = null;
        if (user.Role.Equals(UserRoles.Student, StringComparison.OrdinalIgnoreCase))
        {
            var students = await _studentRepository.GetAllAsync();
            studentCode = students.FirstOrDefault(s => s.Email.Equals(user.Email, StringComparison.OrdinalIgnoreCase))?.StudentCode;
        }
        await _mail.QueueAccountLetterAsync(user, registered, studentCode, authMethod);
        return (true, null, BuildAuthResponse(user, token, expiration));
    }

    private async Task EnsureDomainProfileAsync(ApplicationUser user)
    {
        if (user.Role == UserRoles.Student && !await _studentRepository.ExistsByEmailAsync(user.Email))
        {
            var students = await _studentRepository.GetAllAsync();
            int nextNum = students.Count() + 1;
            string code;
            do
            {
                code = $"SV{nextNum:D3}";
                nextNum++;
            } while (await _studentRepository.ExistsByCodeAsync(code));

            await _studentRepository.AddAsync(new Student
            {
                StudentCode = code,
                FullName = user.FullName,
                Email = user.Email,
                DateOfBirth = new DateTime(2005, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Major = "Công nghệ Thông tin"
            });
        }
        else if (user.Role == UserRoles.Instructor && !await _instructorRepository.ExistsByEmailAsync(user.Email))
        {
            var instructors = await _instructorRepository.GetAllAsync();
            int nextNum = instructors.Count() + 1;
            string code;
            do
            {
                code = $"GV{nextNum:D3}";
                nextNum++;
            } while (await _instructorRepository.ExistsByCodeAsync(code));

            await _instructorRepository.AddAsync(new Instructor
            {
                InstructorCode = code,
                FullName = user.FullName,
                Email = user.Email,
                Department = "Công nghệ Thông tin",
                AcademicTitle = "Giảng viên"
            });
        }
    }

    private static AuthResponse BuildAuthResponse(ApplicationUser user, string token, DateTime expiration) => new()
    {
        Token = token,
        Expiration = expiration,
        Username = user.Username,
        FullName = user.FullName,
        Email = user.Email,
        Role = user.Role
    };
}
