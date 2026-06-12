using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FPTEventHub.Domain.Enums;
using FPTEventHub.Service.Interfaces;
using Microsoft.IdentityModel.Tokens;
using QRCoder;

namespace FPTEventHub.Service.Implementations;

// ─── JwtService ───────────────────────────────────────────────────────────────
public class JwtService : IJwtService
{
    private readonly string _secret;
    private readonly string _issuer;
    private readonly int    _expiryMinutes;

    // In-memory blacklist (Production nên dùng Redis)
    private static readonly HashSet<string> _revokedJtis = new();
    private static readonly HashSet<string> _revokedUsers = new();

    public JwtService(string secret, string issuer, int expiryMinutes = 60)
    {
        _secret        = secret;
        _issuer        = issuer;
        _expiryMinutes = expiryMinutes;
    }

    public string GenerateToken(int userId, string email, UserRole role, out string jti)
    {
        jti = Guid.NewGuid().ToString();
        var key     = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_secret));
        var creds   = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddMinutes(_expiryMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub,   userId.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, email),
            new Claim(JwtRegisteredClaimNames.Jti,   jti),
            new Claim(ClaimTypes.Role,               role.ToString()),
            new Claim("userId",                      userId.ToString()),
        };

        var token = new JwtSecurityToken(
            issuer:             _issuer,
            audience:           _issuer,
            claims:             claims,
            expires:            expires,
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public bool IsTokenRevoked(string jti)
        => _revokedJtis.Contains(jti);

    public void RevokeToken(string jti)
    {
        if (jti.StartsWith("user:"))
            _revokedUsers.Add(jti); // Revoke tất cả token của user
        else
            _revokedJtis.Add(jti);
    }
}

// ─── QrService ────────────────────────────────────────────────────────────────
public class QrService : IQrService
{
    private readonly string _secret;

    public QrService(string secret) => _secret = secret;

    public string GenerateQrToken(
        int registrationId, int studentId, int eventId, DateTime expiresAt)
    {
        var key     = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_secret));
        var creds   = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim("reg_id",    registrationId.ToString()),
            new Claim("stu_id",    studentId.ToString()),
            new Claim("event_id",  eventId.ToString()),
        };

        var token = new JwtSecurityToken(
            claims:             claims,
            expires:            expiresAt,
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public string GenerateQrImageBase64(string token)
    {
        using var generator = new QRCodeGenerator();
        var data   = generator.CreateQrCode(token, QRCodeGenerator.ECCLevel.Q);
        var code   = new PngByteQRCode(data);
        var bytes  = code.GetGraphic(10);
        return Convert.ToBase64String(bytes);
    }

    public bool ValidateQrToken(string token, out int registrationId)
    {
        registrationId = 0;
        try
        {
            var handler = new JwtSecurityTokenHandler();
            var key     = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_secret));
            handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey         = key,
                ValidateIssuer           = false,
                ValidateAudience         = false,
                ValidateLifetime         = true,
                ClockSkew                = TimeSpan.Zero,
            }, out var validated);

            var jwt = (JwtSecurityToken)validated;
            var regClaim = jwt.Claims.FirstOrDefault(c => c.Type == "reg_id");
            if (regClaim is not null && int.TryParse(regClaim.Value, out var id))
            {
                registrationId = id;
                return true;
            }
            return false;
        }
        catch { return false; }
    }
}

// ─── EmailService ─────────────────────────────────────────────────────────────
public class EmailService : IEmailService
{
    private readonly string _smtpHost;
    private readonly int _smtpPort;
    private readonly string _fromEmail;
    private readonly string _fromName;
    private readonly string _password;

    public EmailService(string smtpHost, int smtpPort,
        string fromEmail, string fromName, string password)
    {
        _smtpHost = smtpHost;
        _smtpPort = smtpPort;
        _fromEmail = fromEmail;
        _fromName = fromName;
        _password = password;
    }

    public async Task SendRegistrationConfirmAsync(
        string toEmail, string studentName, string eventTitle, string qrBase64)
    {
        var builder = new MimeKit.BodyBuilder();

        // 1. Làm sạch chuỗi Base64 (bỏ prefix data:image/... nếu có) và chuyển thành byte[]
        string cleanBase64 = qrBase64.Contains(",") ? qrBase64.Split(',')[1] : qrBase64;
        byte[] imageBytes = Convert.FromBase64String(cleanBase64);

        // 2. Đính kèm ảnh QR trực tiếp vào mail làm tài nguyên nội bộ và đặt mã định danh ContentId
        var qrResource = builder.LinkedResources.Add("qrcode.png", imageBytes);
        qrResource.ContentId = "qrcode_ticket";

        // 3. Sử dụng src="cid:qrcode_ticket" để Gmail hiển thị trực tiếp
        builder.HtmlBody = $"""
            <h2>Xác nhận đăng ký thành công!</h2>
            <p>Xin chào <strong>{studentName}</strong>,</p>
            <p>Bạn đã đăng ký thành công sự kiện: <strong>{eventTitle}</strong>.</p>
            <p>Vui lòng mang QR Code bên dưới để check-in tại cửa:</p>
            <img src="cid:qrcode_ticket" width="200" height="200" style="display: block; border: 1px solid #ddd;" />
            <p>Chúc bạn tham gia vui vẻ!</p>
            """;

        // 4. Gọi hàm gửi mail đi với cấu trúc Body hoàn chỉnh
        await SendEmailAsync(toEmail, $"✅ Đăng ký thành công: {eventTitle}", builder.ToMessageBody());
    }

    public async Task SendEventCancelledAsync(
        IEnumerable<string> toEmails, string eventTitle, string reason)
    {
        var body = $"""
            <h2>Thông báo hủy sự kiện</h2>
            <p>Rất tiếc, sự kiện <strong>{eventTitle}</strong> đã bị hủy.</p>
            <p>Lý do: {reason}</p>
            <p>Chúng tôi xin lỗi vì sự bất tiện này.</p>
            """;
        foreach (var email in toEmails)
            await SendEmailAsync(email, $"❌ Sự kiện bị hủy: {eventTitle}", body);
    }

    public async Task SendEventReminderAsync(
        string toEmail, string studentName, string eventTitle, DateTime startTime)
    {
        var body = $"""
            <h2>Nhắc nhở sự kiện sắp diễn ra!</h2>
            <p>Xin chào <strong>{studentName}</strong>,</p>
            <p>Sự kiện <strong>{eventTitle}</strong> sẽ bắt đầu lúc
               <strong>{startTime:HH:mm dd/MM/yyyy}</strong> (còn 24 giờ nữa).</p>
            <p>Đừng quên mang QR Code để check-in nhé!</p>
            """;
        await SendEmailAsync(toEmail, $"⏰ Nhắc nhở: {eventTitle} sắp bắt đầu", body);
    }

    public async Task SendEventDecisionAsync(
        string toEmail, string orgName, string eventTitle, string decision, string? reason)
    {
        var isApproved = decision == "approved";
        var body = isApproved
            ? $"""
               <h2>Sự kiện của bạn đã được phê duyệt ✅</h2>
               <p>Xin chào <strong>{orgName}</strong>,</p>
               <p>Sự kiện <strong>{eventTitle}</strong> đã được Admin phê duyệt.</p>
               """
            : $"""
               <h2>Sự kiện của bạn bị từ chối ❌</h2>
               <p>Xin chào <strong>{orgName}</strong>,</p>
               <p>Sự kiện <strong>{eventTitle}</strong> đã bị từ chối.</p>
               <p>Lý do: {reason}</p>
               """;

        await SendEmailAsync(toEmail,
            $"{(isApproved ? "✅ Đã duyệt" : "❌ Từ chối")}: {eventTitle}", body);
    }

    // ─── ⚙️ HỆ THỐNG GỬI MAIL (Được nâng cấp để nhận cả dạng Text lẫn MimeEntity nâng cao) ───
    private async Task SendEmailAsync(string to, string subject, string htmlBody)
    {
        var bodyEntity = new MimeKit.TextPart("html") { Text = htmlBody };
        await SendEmailAsync(to, subject, bodyEntity);
    }

    private async Task SendEmailAsync(string to, string subject, MimeKit.MimeEntity bodyEntity)
    {
        using var message = new MimeKit.MimeMessage();
        message.From.Add(new MimeKit.MailboxAddress(_fromName, _fromEmail));
        message.To.Add(MimeKit.MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = bodyEntity; // Nhận cấu trúc body chứa ảnh từ BodyBuilder

        using var client = new MailKit.Net.Smtp.SmtpClient();
        await client.ConnectAsync(_smtpHost, _smtpPort,
            MailKit.Security.SecureSocketOptions.StartTls);
        await client.AuthenticateAsync(_fromEmail, _password);
        await client.SendAsync(message);
        await client.DisconnectAsync(true);
    }
}
