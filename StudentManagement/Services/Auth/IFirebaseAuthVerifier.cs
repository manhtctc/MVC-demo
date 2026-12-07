using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace StudentManagement.Services.Auth;

/// <summary>
/// Cấu hình Firebase Web App (đọc từ mục "Firebase" trong appsettings.json).
/// </summary>
public class FirebaseOptions
{
    public const string SectionName = "Firebase";

    public string ApiKey { get; set; } = string.Empty;
    public string AuthDomain { get; set; } = string.Empty;
    public string ProjectId { get; set; } = string.Empty;
    public string StorageBucket { get; set; } = string.Empty;
    public string MessagingSenderId { get; set; } = string.Empty;
    public string AppId { get; set; } = string.Empty;
    public string MeasurementId { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey) &&
        !ApiKey.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(AuthDomain) &&
        !AuthDomain.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(ProjectId) &&
        !ProjectId.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase);
}

public class FirebaseVerifiedUser
{
    public string Uid { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public bool EmailVerified { get; set; }
}

public class FirebaseGoogleLoginRequest
{
    public string IdToken { get; set; } = string.Empty;
    public string? ReturnUrl { get; set; }
}

/// <summary>
/// [SRP &amp; DIP] Xác thực Firebase ID Token phía máy chủ thông qua Google Identity Toolkit API.
/// </summary>
public interface IFirebaseAuthVerifier
{
    bool IsConfigured { get; }
    FirebaseOptions Options { get; }
    Task<(bool Success, string? ErrorMessage, FirebaseVerifiedUser? User)> VerifyIdTokenAsync(string idToken);
}

public class FirebaseAuthVerifier : IFirebaseAuthVerifier
{
    private readonly HttpClient _httpClient;
    private readonly FirebaseOptions _options;

    public FirebaseAuthVerifier(HttpClient httpClient, IOptions<FirebaseOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public bool IsConfigured => _options.IsConfigured;
    public FirebaseOptions Options => _options;

    public async Task<(bool Success, string? ErrorMessage, FirebaseVerifiedUser? User)> VerifyIdTokenAsync(string idToken)
    {
        if (!_options.IsConfigured)
        {
            return (false, "Chưa cấu hình khóa Firebase trong appsettings.json.", null);
        }

        if (string.IsNullOrWhiteSpace(idToken))
        {
            return (false, "Thiếu Firebase ID Token.", null);
        }

        // 1. Kiểm tra sơ bộ cấu trúc JWT (issuer & audience khớp ProjectId)
        try
        {
            var handler = new JwtSecurityTokenHandler();
            var jwt = handler.ReadJwtToken(idToken);
            var expectedIssuer = $"https://securetoken.google.com/{_options.ProjectId}";
            if (!string.Equals(jwt.Issuer, expectedIssuer, StringComparison.OrdinalIgnoreCase) ||
                !jwt.Audiences.Contains(_options.ProjectId, StringComparer.OrdinalIgnoreCase))
            {
                return (false, "Firebase Token không thuộc dự án Firebase đã cấu hình.", null);
            }
        }
        catch
        {
            return (false, "Firebase ID Token không đúng định dạng JWT.", null);
        }

        // 2. Xác thực chữ ký, hạn sử dụng và trạng thái tài khoản trực tiếp qua Google Identity Toolkit API
        try
        {
            var endpoint = $"https://identitytoolkit.googleapis.com/v1/accounts:lookup?key={Uri.EscapeDataString(_options.ApiKey)}";
            var payload = JsonSerializer.Serialize(new { idToken });
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var resp = await _httpClient.PostAsync(endpoint, content);
            var rawJson = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
            {
                return (false, "Xác thực Firebase Token thất bại hoặc phiên Google đã hết hạn. Vui lòng thử lại.", null);
            }

            using var doc = JsonDocument.Parse(rawJson);
            if (!doc.RootElement.TryGetProperty("users", out var usersEl) || usersEl.GetArrayLength() == 0)
            {
                return (false, "Không tìm thấy thông tin người dùng Google từ Firebase.", null);
            }

            var userEl = usersEl[0];
            var uid = userEl.TryGetProperty("localId", out var u) ? u.GetString() ?? string.Empty : string.Empty;
            var email = userEl.TryGetProperty("email", out var e) ? e.GetString() ?? string.Empty : string.Empty;
            var displayName = userEl.TryGetProperty("displayName", out var n) ? n.GetString() ?? string.Empty : string.Empty;
            var emailVerified = userEl.TryGetProperty("emailVerified", out var ev) && ev.GetBoolean();

            if (string.IsNullOrWhiteSpace(email))
            {
                return (false, "Tài khoản Google không cung cấp địa chỉ Email hợp lệ.", null);
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = email.Split('@')[0];
            }

            return (true, null, new FirebaseVerifiedUser
            {
                Uid = uid,
                Email = email.Trim(),
                FullName = displayName.Trim(),
                EmailVerified = emailVerified
            });
        }
        catch (HttpRequestException)
        {
            return (false, "Không thể kết nối tới máy chủ xác thực Google Firebase. Vui lòng kiểm tra kết nối mạng.", null);
        }
        catch (Exception ex)
        {
            return (false, $"Lỗi xác thực Firebase: {ex.Message}", null);
        }
    }
}
