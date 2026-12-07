using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using StudentManagement.Controllers;
using StudentManagement.Data;
using StudentManagement.Filters;
using StudentManagement.Models;
using StudentManagement.Repositories;
using StudentManagement.Repositories.Csv;
using StudentManagement.Repositories.InMemory;
using StudentManagement.Repositories.Interfaces;
using StudentManagement.Services;
using StudentManagement.Services.Auth;
using StudentManagement.Services.Grading;
using StudentManagement.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container + ProtectedRouteFilter bảo vệ toàn bộ route bằng JWT Token
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<ProtectedRouteFilter>();
});

// 1. Cấu hình PostgreSQL DbContext
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// 2. Đăng ký dịch vụ Auth & Bảo mật (SRP & DIP) + Firebase Google Sign-In cho Sinh viên
builder.Services.Configure<FirebaseOptions>(builder.Configuration.GetSection(FirebaseOptions.SectionName));
builder.Services.AddHttpClient<IFirebaseAuthVerifier, FirebaseAuthVerifier>();
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddSingleton<StudentAccountMail>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<StudentAccountMail>());

// 3. Đăng ký tầng Repository theo nguyên lý DIP & LSP & ISP
// Hỗ trợ 3 chế độ lưu trữ: "Csv" (Mặc định - lưu file .csv), "InMemory", "PostgreSql"
var storageProvider = builder.Configuration.GetValue<string>("StorageProvider") ?? "Csv";
var classCapacity = builder.Configuration.GetValue("Enrollment:ClassCapacity", 30);
if (classCapacity < 1)
    throw new InvalidOperationException("Enrollment:ClassCapacity must be positive.");
builder.Services.AddSingleton(new EnrollmentLimits(classCapacity));

if (storageProvider.Equals("Csv", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<CsvDataStore>();
    builder.Services.AddSingleton(new EnrollmentWriter());
    builder.Services.AddScoped<IStudentRepository, CsvStudentRepository>();
    builder.Services.AddScoped<IInstructorRepository, CsvInstructorRepository>();
    builder.Services.AddScoped<ICourseRepository, CsvCourseRepository>();
    builder.Services.AddScoped<IUserRepository, CsvUserRepository>();
    builder.Services.AddScoped<INotificationRepository, CsvNotificationRepository>();
    builder.Services.AddScoped<IRepository<Enrollment>, CsvEnrollmentRepository>();
    builder.Services.AddScoped<IReadRepository<Enrollment>>(sp => sp.GetRequiredService<IRepository<Enrollment>>());
}
else if (storageProvider.Equals("InMemory", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<InMemoryStore>();
    builder.Services.AddSingleton(new EnrollmentWriter());
    builder.Services.AddScoped<IStudentRepository, InMemoryStudentRepository>();
    builder.Services.AddScoped<IInstructorRepository, InMemoryInstructorRepository>();
    builder.Services.AddScoped<ICourseRepository, InMemoryCourseRepository>();
    builder.Services.AddScoped<IUserRepository, InMemoryUserRepository>();
    builder.Services.AddScoped<INotificationRepository, InMemoryNotificationRepository>();
    builder.Services.AddScoped<IRepository<Enrollment>, InMemoryEnrollmentRepository>();
    builder.Services.AddScoped<IReadRepository<Enrollment>>(sp => sp.GetRequiredService<IRepository<Enrollment>>());
}
else
{
    builder.Services.AddScoped(typeof(IReadRepository<>), typeof(Repository<>));
    builder.Services.AddScoped<EnrollmentWriter>();
    builder.Services.AddScoped(typeof(IWriteRepository<>), typeof(Repository<>));
    builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));

    builder.Services.AddScoped<IStudentRepository, StudentRepository>();
    builder.Services.AddScoped<IInstructorRepository, InstructorRepository>();
    builder.Services.AddScoped<ICourseRepository, CourseRepository>();
    builder.Services.AddScoped<IUserRepository, UserRepository>();
    builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
}

// Đăng ký IReadRepository chuyên biệt cho Student, Instructor, Course để phục vụ ISP (ví dụ HomeController)
builder.Services.AddScoped<IReadRepository<Student>>(sp => sp.GetRequiredService<IStudentRepository>());
builder.Services.AddScoped<IReadRepository<Instructor>>(sp => sp.GetRequiredService<IInstructorRepository>());
builder.Services.AddScoped<IReadRepository<Course>>(sp => sp.GetRequiredService<ICourseRepository>());

// 4. Đăng ký tầng Business Service theo nguyên lý DIP & SRP
builder.Services.AddScoped<IStudentService, StudentService>();
builder.Services.AddScoped<IInstructorService, InstructorService>();
builder.Services.AddScoped<ICourseService, CourseService>();
builder.Services.AddScoped<IEnrollmentService, EnrollmentService>();
builder.Services.AddSingleton<IStudentPortalService, StudentPortalService>();

// 5. Đăng ký các Strategy xếp loại điểm theo nguyên lý OCP
builder.Services.AddSingleton<IGradeClassificationStrategy, ExcellentGradeStrategy>();
builder.Services.AddSingleton<IGradeClassificationStrategy, GoodGradeStrategy>();
builder.Services.AddSingleton<IGradeClassificationStrategy, AverageGradeStrategy>();
builder.Services.AddSingleton<IGradeClassificationStrategy, FailGradeStrategy>();
builder.Services.AddSingleton<IGradeClassifier, GradeClassifier>();

// 6. Cấu hình xác thực JWT Bearer (hỗ trợ cả Header Authorization: Bearer và HttpOnly Cookie cho MVC)
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"] ?? throw new InvalidOperationException("Chưa cấu hình Jwt:Key trong appsettings.json.");
var jwtIssuer = jwtSection["Issuer"] ?? "StudentManagement.MVC";
var jwtAudience = jwtSection["Audience"] ?? "StudentManagement.Clients";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtIssuer,
        ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ClockSkew = TimeSpan.Zero
    };

    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            // Nếu không có Header Authorization: Bearer, tự động đọc JWT từ Cookie cho giao diện MVC
            if (string.IsNullOrEmpty(context.Token) &&
                context.Request.Cookies.TryGetValue(AccountController.JwtCookieName, out var cookieToken))
            {
                context.Token = cookieToken;
            }
            return Task.CompletedTask;
        },
        OnChallenge = context =>
        {
            if (!context.Request.Path.StartsWithSegments("/api"))
            {
                context.HandleResponse();
                var returnUrl = Uri.EscapeDataString(context.Request.Path + context.Request.QueryString);
                context.Response.Redirect($"/Account/Login?returnUrl={returnUrl}");
            }
            return Task.CompletedTask;
        },
        OnForbidden = context =>
        {
            if (!context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.Redirect("/Account/AccessDenied");
            }
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization();

var app = builder.Build();

// Nếu dùng PostgreSQL thì tự động khởi tạo bảng và dữ liệu mẫu
if (storageProvider.Equals("PostgreSql", StringComparison.OrdinalIgnoreCase))
{
    await DbInitializer.InitializeAsync(app.Services, app.Logger);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
