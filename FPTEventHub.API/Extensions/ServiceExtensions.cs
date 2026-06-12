using DocumentFormat.OpenXml.Office2016.Drawing.ChartDrawing;
using FPTEventHub.Repository;
using FPTEventHub.Repository.UnitOfWork;
using FPTEventHub.Service.Implementations;
using FPTEventHub.Service.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.Text;

namespace FPTEventHub.API.Extensions;

public static class ServiceExtensions
{
    // ── Database ─────────────────────────────────────────────────────────────
    public static IServiceCollection AddDatabase(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<AppDbContext>(opt =>
            opt.UseNpgsql(config.GetConnectionString("DefaultConnection"),
                npg => npg.UseVector())); // pgvector extension
        return services;
    }

    // ── Repository & UnitOfWork ───────────────────────────────────────────────
    public static IServiceCollection AddRepositories(this IServiceCollection services)
    {
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        return services;
    }

    // ── Application Services ─────────────────────────────────────────────────
    public static IServiceCollection AddApplicationServices(
    this IServiceCollection services, IConfiguration config)
    {
        var jwtSecret = config["Jwt:Secret"]!;
        var jwtIssuer = config["Jwt:Issuer"]!;
        var googleId = config["Google:ClientId"]!;
        var smtpHost = config["Smtp:Host"]!;
        var smtpPort = int.Parse(config["Smtp:Port"] ?? "587");
        var smtpEmail = config["Smtp:Email"]!;
        var smtpName = config["Smtp:Name"] ?? "FPT Event Hub";
        var smtpPass = config["Smtp:Password"]!;

        services.AddSingleton<IJwtService>(_ =>
            new JwtService(jwtSecret, jwtIssuer, expiryMinutes: 60));

        services.AddSingleton<IQrService>(_ =>
            new QrService(jwtSecret));

        services.AddSingleton<IEmailService>(_ =>
            new EmailService(smtpHost, smtpPort, smtpEmail, smtpName, smtpPass));

        // ─── 🛠️ SỬA LỖI CRASH: ĐĂNG KÝ UPLOAD CONFIG & SERVICE ───
        // ─── 🛠️ SỬA LỖI COMPILER: KHỞI TẠO UPLOADCONFIG CÓ THAM SỐ ───
        var uploadSection = config.GetSection("UploadConfig");

        // 1. Đọc đúng 4 tham số từ appsettings.json ra
        bool useCloudinary = uploadSection.GetValue<bool>("UseCloudinary");
        string cloudName = uploadSection["CloudName"] ?? "";
        string apiKey = uploadSection["ApiKey"] ?? "";
        string apiSecret = uploadSection["ApiSecret"] ?? "";

        // 2. Truyền chuẩn chỉ vào Constructor theo đúng thứ tự (bool, string, string, string)
        var uploadConfig = new UploadConfig(useCloudinary, cloudName, apiKey, apiSecret);

        services.AddSingleton(uploadConfig);
        services.AddScoped<IUploadService, UploadService>();

        // Tầng Service cũ
        // 🌟 FIX LỖI: Bổ sung sp.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>() vào cuối
        services.AddScoped<IAuthService>(sp =>
            new AuthService(
                sp.GetRequiredService<IUnitOfWork>(),
                sp.GetRequiredService<IJwtService>(),
                googleId,
                sp.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>()));

        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IRegistrationService, RegistrationService>();
        services.AddScoped<ICheckInService, CheckInService>();
        services.AddScoped<IFeedbackService, FeedbackService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IMasterDataService, MasterDataService>();

        // ─── TẦNG SERVICE MỞ RỘNG MỚI ĐÃ SỬA LỖI ───
        // 🌟 FIX LỖI: Bổ sung sp.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>() vào cuối cho AuthServiceExtended
        services.AddScoped<IAuthServiceExtended>(sp =>
            new AuthServiceExtended(
                sp.GetRequiredService<IUnitOfWork>(),
                sp.GetRequiredService<IJwtService>(),
                googleId,
                sp.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>()
            ));

        // Đăng ký Event mở rộng
        services.AddScoped<IExportService, ExportService>();
        services.AddScoped<IEventServiceExtended, EventServiceExtended>();

        return services;
    }

    // ── JWT Authentication ────────────────────────────────────────────────────
    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services, IConfiguration config)
    {
        var secret = config["Jwt:Secret"]!;
        var issuer = config["Jwt:Issuer"]!;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(opt =>
            {
                opt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = key,
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = issuer,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                };
            });

        services.AddAuthorization();
        return services;
    }

    // ── Swagger ───────────────────────────────────────────────────────────────
    public static IServiceCollection AddSwaggerWithJwt(this IServiceCollection services)
    {
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "FPT Event Hub API",
                Version = "v1",
                Description = "Hệ thống quản lý sự kiện FPT — SWD392",
            });

            // Cho phép nhập JWT token trực tiếp trong Swagger UI
            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.ApiKey,
                Scheme = "Bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Nhập: Bearer {token}",
            });

            c.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.SecurityScheme,
                            Id   = "Bearer"
                        }
                    },
                    Array.Empty<string>()
                }
            });
        });

        return services;
    }
}