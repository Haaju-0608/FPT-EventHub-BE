using FPTEventHub.Domain.Enums;
using FPTEventHub.Service.DTOs.Request;
using FPTEventHub.Service.DTOs.Response;
using Microsoft.AspNetCore.Http;

namespace FPTEventHub.Service.Interfaces;

// ══════════════════════════════════════════════════════════════════════════════
//  PATCH 1 — Auth: Login / Register / RefreshToken
// ══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Bổ sung vào IAuthService hiện có.
/// Thêm 3 methods mới: Register, Login, RefreshToken.
/// </summary>
public interface IAuthServiceExtended : IAuthService
{
    /// <summary>
    /// Đăng ký tài khoản mới bằng email/password.
    /// Mật khẩu được hash bằng BCrypt trước khi lưu DB.
    /// </summary>
    Task<ApiResponse<AuthResponseV2>> RegisterAsync(RegisterRequest request); // 👈 Đổi thành AuthResponseV2

    /// <summary>
    /// Đăng nhập email/password — trả AccessToken + RefreshToken.
    /// </summary>
    Task<ApiResponse<AuthResponseV2>> LoginAsync(LoginRequest request); // 👈 Đổi thành AuthResponseV2

    /// <summary>
    /// Đổi RefreshToken lấy AccessToken mới.
    /// RefreshToken cũ bị thu hồi ngay sau khi dùng (Rotation strategy).
    /// </summary>
    Task<ApiResponse<AuthResponseV2>> RefreshTokenAsync(RefreshTokenRequest request); // 👈 Đổi thành AuthResponseV2

    Task<ApiResponse<bool>> AssignOrganizerAsync(int userId, string orgName, string phone);
    Task<ApiResponse<bool>> RevokeOrganizerAsync(int userId);
}

// ══════════════════════════════════════════════════════════════════════════════
//  PATCH 2 — Event: My Events (Organizer)
// ══════════════════════════════════════════════════════════════════════════════

public interface IEventServiceExtended : IEventService
{
    /// <summary>
    /// Organizer xem tất cả sự kiện mình đã tạo (mọi status), có phân trang.
    /// </summary>
    Task<ApiResponse<PagedResponse<EventResponse>>> GetMyEventsAsync(
        int organizerUserId, int page, int size, EventStatus? status);
}

// ══════════════════════════════════════════════════════════════════════════════
//  PATCH 3 — Upload: Avatar / Banner
// ══════════════════════════════════════════════════════════════════════════════

public interface IUploadService
{
    /// <summary>
    /// Upload avatar — lưu vào wwwroot/uploads/avatars/ (hoặc Cloudinary nếu cấu hình).
    /// Trả về URL công khai của ảnh.
    /// </summary>
    Task<ApiResponse<UploadResponse>> UploadAvatarAsync(int userId, IFormFile file);

    /// <summary>
    /// Upload banner sự kiện — kiểm tra Organizer sở hữu sự kiện trước.
    /// </summary>
    Task<ApiResponse<UploadResponse>> UploadEventBannerAsync(int eventId, int organizerUserId, IFormFile file);
}

// ══════════════════════════════════════════════════════════════════════════════
//  PATCH 4 — Export Excel
// ══════════════════════════════════════════════════════════════════════════════

public interface IExportService
{
    /// <summary>
    /// Xuất danh sách sinh viên đăng ký sự kiện ra file Excel (.xlsx).
    /// Kiểm tra Organizer sở hữu sự kiện trước khi xuất.
    /// Trả về raw bytes để Controller wrap vào FileResult.
    /// </summary>
    Task<ExportResult> ExportRegistrationsToExcelAsync(int eventId, int organizerUserId);
}

// ══════════════════════════════════════════════════════════════════════════════
//  PATCH 5 — Master Data
// ══════════════════════════════════════════════════════════════════════════════

public interface IMasterDataService
{
    /// <summary>Lấy danh sách tất cả Campus để làm dropdown.</summary>
    ApiResponse<IEnumerable<MasterDataResponse>> GetCampuses();

    /// <summary>Lấy danh sách chuyên ngành, có thể lọc theo campus.</summary>
    ApiResponse<IEnumerable<MasterDataResponse>> GetMajors(string? campus = null);

    /// <summary>Lấy danh sách loại sự kiện (category) để làm dropdown.</summary>
    ApiResponse<IEnumerable<MasterDataResponse>> GetEventCategories();
}