using FPTEventHub.Domain.Enums;

namespace FPTEventHub.Service.DTOs.Response;

// ─── Wrapper chung ────────────────────────────────────────────────────────────
public record ApiResponse<T>(bool Success, string Message, T? Data = default);
public record PagedResponse<T>(IEnumerable<T> Items, int Total, int Page, int Size);

// ─── Luồng 1: Auth ───────────────────────────────────────────────────────────
public record AuthResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    UserProfileResponse User
);

public record UserProfileResponse(
    int UserId,
    string Email,
    string FullName,
    string? AvatarUrl,
    UserRole Role,
    bool IsActive,
    StudentDetailResponse? Student,
    OrganizerDetailResponse? Organizer
);

public record StudentDetailResponse(
    int StudentId,
    string StudentCode,
    string ClassName,
    string Major,
    CampusType Campus,
    bool IsBlacklisted
);

public record OrganizerDetailResponse(
    int OrganizerId,
    string OrganizationName,
    string? ContactPhone,
    bool IsVerified
);

// ─── Luồng 2: Event ──────────────────────────────────────────────────────────
public record EventResponse(
    int EventId,
    string Title,
    string? Description,
    string Category,
    string Location,
    DateTime StartTime,
    DateTime EndTime,
    int MaxCapacity,
    int CurrentRegistered,
    int SlotsAvailable,
    string? BannerUrl,
    EventStatus Status,
    CheckinMethod CheckinMethod,
    string OrganizerName,
    string OrganizerEmail,
    DateTime CreatedAt
);

// ─── Luồng 3: Registration ────────────────────────────────────────────────────
public record RegistrationResponse(
    int RegistrationId,
    int EventId,
    string EventTitle,
    DateTime StartTime,
    string Location,
    RegistrationStatus Status,
    DateTime RegisteredAt,
    string? QrToken,
    DateTime? QrExpiresAt,
    CheckInSummaryResponse? CheckIn
);

public record CheckInSummaryResponse(
    int CheckinId,
    DateTime CheckinTime,
    CheckinMethodLog Method,
    float? ConfidenceScore,
    bool IsValid
);

// ─── Luồng 4: Check-In ────────────────────────────────────────────────────────
public record CheckInResponse(
    bool IsSuccess,
    string Message,
    string? StudentName,
    string? StudentCode,
    DateTime? CheckinTime,
    CheckinMethodLog Method,
    float? ConfidenceScore
);

// ─── Luồng 5: Feedback & Analytics ───────────────────────────────────────────
public record FeedbackResponse(
    int FeedbackId,
    string StudentName,
    short Rating,
    string? Comment,
    DateTime SubmittedAt
);

public record EventStatisticsResponse(
    int EventId,
    string Title,
    int MaxCapacity,
    int CurrentRegistered,
    int TotalCheckins,
    double AttendanceRatePct,
    double? AvgRating,
    int TotalFeedbacks
);

// ─── Luồng 6: Admin ───────────────────────────────────────────────────────────
public record NotificationResponse(
    int NotificationId,
    NotificationType Type,
    string Title,
    string Body,
    bool IsRead,
    DateTime SentAt,
    int? EventId
);
