using FPTEventHub.Domain.Enums;

namespace FPTEventHub.Service.DTOs.Request;

// ─── Luồng 1: Auth & User Profile ─────────────────────────────────────────────
public record GoogleSsoRequest(string IdToken);

public record UpdateProfileRequest(
    string FullName,
    string? ContactPhone,
    string? AvatarUrl
);

// 🌟 [BỔ SUNG] DTO phục vụ sinh viên đăng ký khuôn mặt gốc lên hệ thống
public class RegisterFaceProfileRequest
{
    public float[] FaceVector { get; set; }

    // 🌟 Thêm trường này để nhận chuỗi ảnh Base64 từ canvas của FE
    public string FaceImageBase64 { get; set; }

    // 🌟 Thêm trường này để biết FE đang dùng model AI phiên bản nào
    public string ModelVersion { get; set; }
}

// ─── Luồng 2: Event ──────────────────────────────────────────────────────────
public record CreateEventRequest(
    string Title,
    string? Description,
    string Category,
    string Location,
    DateTime StartTime,
    DateTime EndTime,
    int MaxCapacity,
    string? BannerUrl,
    CheckinMethod CheckinMethod
);

public record UpdateEventRequest(
    string? Title,
    string? Description,
    string? Category,
    string? Location,
    DateTime? StartTime,
    DateTime? EndTime,
    int? MaxCapacity,
    string? BannerUrl,
    CheckinMethod? CheckinMethod
);

public record ReviewEventRequest(
    string Decision,        // "approved" | "rejected"
    string? RejectionReason
);

public record EventQueryRequest(
    int Page = 1,
    int Size = 10,
    string? Category = null,
    string? Keyword = null,
    EventStatus? Status = null
);

// ─── Luồng 3: Registration ────────────────────────────────────────────────────
public record CreateRegistrationRequest(int EventId);

// ─── Luồng 4: Check-In ────────────────────────────────────────────────────────

/// <summary>
/// [FIX #4] Nhận Face Vector (float[128]) — không nhận raw frame.
/// </summary>
public record FaceScanRequest(
    float[] FaceVector,     // 128-dim embedding từ face-api.js hoặc Edge AI Camera
    string DeviceId,
    int EventId
);

public record ManualCheckinRequest(
    int RegistrationId,
    string? Note
);

// ─── Luồng 5: Feedback ────────────────────────────────────────────────────────
public record CreateFeedbackRequest(
    int EventId,
    short Rating,           // 1-5
    string? Comment
);

// ─── Luồng 6: Admin ───────────────────────────────────────────────────────────
public record BlacklistStudentRequest(
    bool IsBlacklisted,
    string? Reason          // Bắt buộc khi IsBlacklisted = true
);

public record CreateUserRequest(
    string Email,
    string FullName,
    UserRole Role,
    // Student fields
    string? StudentCode,
    string? ClassName,
    string? Major,
    CampusType? Campus,
    // Organizer fields
    string? OrganizationName,
    string? ContactPhone
);