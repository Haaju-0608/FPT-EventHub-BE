using FPTEventHub.API.Extensions;
using FPTEventHub.API.Middlewares;
using Serilog;

// ── Serilog bootstrap ─────────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .WriteTo.File("logs/fpteventhub-.log", rollingInterval: RollingInterval.Day)
    .Enrich.FromLogContext()
    .CreateLogger();

try
{
    AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
    var builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog();

    // ── Register Services ─────────────────────────────────────────────────────
    builder.Services
        .AddDatabase(builder.Configuration)
        .AddRepositories()
        .AddApplicationServices(builder.Configuration)
        .AddJwtAuthentication(builder.Configuration)
        .AddSwaggerWithJwt()
        .AddControllers();

    builder.Services.AddCors(opt =>
        opt.AddDefaultPolicy(p =>
            p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

    // ── Build App ─────────────────────────────────────────────────────────────
    var app = builder.Build();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(c =>
        {
            c.SwaggerEndpoint("/swagger/v1/swagger.json", "FPT Event Hub API v1");
            c.RoutePrefix = string.Empty; // Swagger tại root "/"
        });
    }

    app.UseSerilogRequestLogging();

    // 🌟 FIX VỊ TRÍ: Đưa UseStaticFiles lên đây để Front-End load ảnh khuôn mặt/avatar 
    // nhanh nhất, công khai và hoàn toàn không bị vướng bộ lọc Token (Auth)
    app.UseStaticFiles();

    app.UseCors();
    app.UseAuthentication();

    // JWT Blacklist Middleware — chạy sau Authentication, trước Authorization
    app.UseMiddleware<JwtBlacklistMiddleware>();

    app.UseAuthorization();
    app.MapControllers();

    Log.Information("🚀 FPT Event Hub API starting on {Env}", app.Environment.EnvironmentName);
    app.Run();
}
catch (Exception ex) when (ex.GetType().Name != "HostAbortedException")
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}