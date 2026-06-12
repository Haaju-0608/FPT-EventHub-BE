using System.ComponentModel.DataAnnotations;
using FPTEventHub.Domain.Enums;

// ══════════════════════════════════════════════════════════════════════════════
//  NHÓM REQUESTS
// ══════════════════════════════════════════════════════════════════════════════
namespace FPTEventHub.Service.DTOs.Request
{
    public record RegisterRequest(
        [Required, EmailAddress]
        string Email,

        [Required, MinLength(8, ErrorMessage = "Mật khẩu phải có ít nhất 8 ký tự.")]
        string Password,

        [Required]
        string FullName,

        [Required]
        UserRole Role,

        // ── Student fields (bắt buộc nếu Role = Student) ──────────────────────
        string? StudentCode,
        string? ClassName,
        string? Major,
        CampusType? Campus,

        // ── Organizer fields (bắt buộc nếu Role = Organizer) ──────────────────
        string? OrganizationName,
        string? ContactPhone
    );

    public record LoginRequest(
        [Required, EmailAddress]
        string Email,

        [Required]
        string Password
    );

    public record RefreshTokenRequest(
        [Required]
        string RefreshToken
    );
}

// ══════════════════════════════════════════════════════════════════════════════
//  NHÓM RESPONSES
// ══════════════════════════════════════════════════════════════════════════════
namespace FPTEventHub.Service.DTOs.Response
{
    /// <summary>
    /// Thay thế AuthResponse cũ — bổ sung RefreshToken và RefreshExpiresIn.
    /// </summary>
    public record AuthResponseV2(
        string AccessToken,
        string TokenType,
        int ExpiresIn,              // seconds — AccessToken TTL
        string RefreshToken,
        int RefreshExpiresIn,       // seconds — RefreshToken TTL (7 ngày)
        UserProfileResponse User
    );

    public record UploadResponse(
        string Url,                 // Public URL trỏ đến ảnh
        string FileName,
        long FileSizeBytes,
        string StorageProvider      // "local" | "cloudinary"
    );

    public record ExportResult(
        byte[] Bytes,
        string FileName,            // e.g. "registrations_event_5_20250524.xlsx"
        string ContentType          // "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
    );

    public record MasterDataResponse(
        string Value,               // Giá trị thực lưu DB (e.g. "HCM")
        string Label,               // Nhãn hiển thị (e.g. "Hồ Chí Minh")
        string? Group               // Nhóm (e.g. campus khi lọc major)
    );
}