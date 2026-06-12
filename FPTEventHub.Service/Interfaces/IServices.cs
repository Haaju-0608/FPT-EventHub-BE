using FPTEventHub.Domain.Enums;
using FPTEventHub.Service.DTOs.Request;
using FPTEventHub.Service.DTOs.Response;

namespace FPTEventHub.Service.Interfaces;

// ─── Luồng 1: Auth ───────────────────────────────────────────────────────────
public interface IAuthService
{
    /// <summary>
    /// [FIX #3] Find-or-Create: Verify Google token → tìm user trong DB → nếu chưa có thì tạo mới.
    /// </summary>
    Task<ApiResponse<AuthResponse>> GoogleSsoAsync(GoogleSsoRequest request);
    Task<ApiResponse<bool>> LogoutAsync(int userId, string jti);
}

// ─── Luồng 1: User Profile ───────────────────────────────────────────────────
public interface IUserService
{
    Task<ApiResponse<UserProfileResponse>> GetProfileAsync(int userId);
    Task<ApiResponse<UserProfileResponse>> UpdateProfileAsync(int userId, UpdateProfileRequest request);
    Task<ApiResponse<PagedResponse<NotificationResponse>>> GetNotificationsAsync(
        int userId, bool unreadOnly = false);
    Task<ApiResponse<bool>> MarkNotificationsReadAsync(int userId);

    Task<ApiResponse<bool>> RegisterFaceProfileAsync(int userId, RegisterFaceProfileRequest req);
}

// ─── Luồng 2: Event ──────────────────────────────────────────────────────────
public interface IEventService
{
    Task<ApiResponse<PagedResponse<EventResponse>>> GetEventsAsync(EventQueryRequest query);
    Task<ApiResponse<EventResponse>> GetEventByIdAsync(int eventId);

    /// <summary>
    /// 🛠️ [FIX LỖI 500] Nhận userId từ Token để tự tìm OrganizerId chuẩn dưới DB
    /// </summary>
    Task<ApiResponse<EventResponse>> CreateEventAsync(int userId, CreateEventRequest request); // 👈 ĐÃ SỬA Ở ĐÂY

    /// <summary>
    /// [FIX #7] Organizer chỉ sửa sự kiện của mình. Admin có thể force-cancel bất kỳ.
    /// </summary>
    Task<ApiResponse<EventResponse>> UpdateEventAsync(
        int eventId, int requestUserId, UserRole requestUserRole, UpdateEventRequest request);

    /// <summary>
    /// [FIX #1] Admin duyệt: decision = "approved" | "rejected"
    /// </summary>
    Task<ApiResponse<EventResponse>> ReviewEventAsync(
        int eventId, int adminUserId, ReviewEventRequest request);
}

// ─── Luồng 3: Registration ────────────────────────────────────────────────────
public interface IRegistrationService
{
    Task<ApiResponse<RegistrationResponse>> RegisterAsync(int studentUserId, CreateRegistrationRequest req);
    Task<ApiResponse<bool>> CancelRegistrationAsync(int registrationId, int studentUserId);
    Task<ApiResponse<PagedResponse<RegistrationResponse>>> GetHistoryAsync(int studentUserId, int page, int size);
    Task<ApiResponse<PagedResponse<RegistrationResponse>>> GetEventRegistrationsAsync(
        int eventId, int organizerUserId);
    /// <summary>
    /// [BỔ SUNG #6] Lấy lại QR Ticket — kiểm tra ownership + hạn dùng.
    /// </summary>
    Task<ApiResponse<RegistrationResponse>> GetQrTicketAsync(int registrationId, int studentUserId);
}

// ─── Luồng 4: Check-In ────────────────────────────────────────────────────────
public interface ICheckInService
{
    Task<ApiResponse<bool>> OpenSessionAsync(int eventId, int organizerUserId);
    /// <summary>
    /// [FIX #4] Nhận Face Vector (float[512]) — so sánh cosine similarity với FaceProfiles.
    /// [BỔ SUNG #5] Kiểm tra event.Status == Ongoing trước khi xử lý.
    /// </summary>
    Task<ApiResponse<CheckInResponse>> FaceScanAsync(FaceScanRequest request);
    /// <summary>
    /// Manual override: Organizer bấm duyệt tay, ghi verified_by.
    /// </summary>
    Task<ApiResponse<CheckInResponse>> ManualCheckinAsync(ManualCheckinRequest request, int verifierUserId);
}

// ─── Luồng 5: Feedback & Analytics ───────────────────────────────────────────
public interface IFeedbackService
{
    /// <summary>
    /// Chỉ cho phép nếu checkin.is_valid == true.
    /// </summary>
    Task<ApiResponse<FeedbackResponse>> CreateFeedbackAsync(int studentUserId, CreateFeedbackRequest req);
    Task<ApiResponse<EventStatisticsResponse>> GetEventStatisticsAsync(int eventId);
    Task<ApiResponse<PagedResponse<EventStatisticsResponse>>> GetSystemDashboardAsync(int page, int size);
}

// ─── Luồng 6: Admin ───────────────────────────────────────────────────────────
public interface IAdminService
{
    Task<ApiResponse<PagedResponse<UserProfileResponse>>> GetUsersAsync(int page, int size, UserRole? role);
    Task<ApiResponse<UserProfileResponse>> CreateUserAsync(CreateUserRequest request);
    Task<ApiResponse<bool>> ToggleUserActiveAsync(int userId, bool isActive);
    Task<ApiResponse<bool>> BlacklistStudentAsync(int studentId, BlacklistStudentRequest request);
}

// ─── Helper Services ──────────────────────────────────────────────────────────
public interface IJwtService
{
    string GenerateToken(int userId, string email, UserRole role, out string jti);
    bool IsTokenRevoked(string jti);
    void RevokeToken(string jti);
}

public interface IEmailService
{
    Task SendRegistrationConfirmAsync(string toEmail, string studentName,
        string eventTitle, string qrBase64);
    Task SendEventCancelledAsync(IEnumerable<string> toEmails, string eventTitle, string reason);
    Task SendEventReminderAsync(string toEmail, string studentName, string eventTitle, DateTime startTime);
    Task SendEventDecisionAsync(string toEmail, string orgName,
        string eventTitle, string decision, string? reason);
}

public interface IQrService
{
    string GenerateQrToken(int registrationId, int studentId, int eventId, DateTime expiresAt);
    string GenerateQrImageBase64(string token);
    bool ValidateQrToken(string token, out int registrationId);
}