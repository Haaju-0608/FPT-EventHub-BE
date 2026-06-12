using FPTEventHub.Service.Interfaces;
using System.IdentityModel.Tokens.Jwt;

namespace FPTEventHub.API.Middlewares;

/// <summary>
/// Middleware kiểm tra JWT có bị revoke không trước khi xử lý request.
/// Chạy sau Authentication middleware.
/// </summary>
public class JwtBlacklistMiddleware
{
    private readonly RequestDelegate _next;

    public JwtBlacklistMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, IJwtService jwtService)
    {
        var authHeader = context.Request.Headers.Authorization.FirstOrDefault();

        if (authHeader is not null && authHeader.StartsWith("Bearer "))
        {
            var token = authHeader["Bearer ".Length..];
            try
            {
                var handler = new JwtSecurityTokenHandler();
                if (handler.CanReadToken(token))
                {
                    var jwt = handler.ReadJwtToken(token);
                    var jti = jwt.Claims.FirstOrDefault(c =>
                        c.Type == JwtRegisteredClaimNames.Jti)?.Value;

                    if (jti is not null && jwtService.IsTokenRevoked(jti))
                    {
                        context.Response.StatusCode  = StatusCodes.Status401Unauthorized;
                        context.Response.ContentType = "application/json";
                        await context.Response.WriteAsync(
                            "{\"success\":false,\"message\":\"Token đã bị thu hồi. Vui lòng đăng nhập lại.\"}");
                        return;
                    }
                }
            }
            catch { /* Token không đọc được → để JwtBearer handler trả 401 */ }
        }

        await _next(context);
    }
}
