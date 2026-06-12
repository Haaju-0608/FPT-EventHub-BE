using FPTEventHub.Domain.Enums;
using FPTEventHub.Service.DTOs.Request;
using FPTEventHub.Service.DTOs.Response;
using FPTEventHub.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace FPTEventHub.API.Controllers;

// ══════════════════════════════════════════════════════════════════════════════
//  0. BASE CONTROLLER
// ══════════════════════════════════════════════════════════════════════════════
[ApiController]
public abstract class BaseController : ControllerBase
{
    protected int CurrentUserId =>
        int.Parse(User.FindFirstValue("userId")
            ?? throw new UnauthorizedAccessException("Token thiếu userId claim."));

    protected UserRole CurrentUserRole =>
        Enum.Parse<UserRole>(User.FindFirstValue(ClaimTypes.Role)
            ?? throw new UnauthorizedAccessException("Token thiếu role claim."));

    protected string CurrentJti =>
        User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Jti) ?? "";
}

// ══════════════════════════════════════════════════════════════════════════════
//  1. AUTH CONTROLLER (Hợp nhất phiên bản mở rộng)
// ══════════════════════════════════════════════════════════════════════════════
[Route("api/v1/auth")]
[ApiController]
public class AuthController : BaseController
{
    private readonly IAuthServiceExtended _auth;

    public AuthController(IAuthServiceExtended auth) => _auth = auth;

    [HttpPost("google-sso")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), 200)]
    public async Task<IActionResult> GoogleSso([FromBody] GoogleSsoRequest req)
        => Ok(await _auth.GoogleSsoAsync(req));

    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResponseV2>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), 400)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req)
    {
        if (!ModelState.IsValid)
            return BadRequest(new ApiResponse<object>(false,
                string.Join("; ", ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage))));

        return Ok(await _auth.RegisterAsync(req));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResponseV2>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), 401)]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        if (!ModelState.IsValid)
            return BadRequest(new ApiResponse<object>(false,
                string.Join("; ", ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage))));

        var result = await _auth.LoginAsync(req);
        return result.Success ? Ok(result) : Unauthorized(result);
    }

    [HttpPost("refresh-token")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResponseV2>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), 401)]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequest req)
    {
        var result = await _auth.RefreshTokenAsync(req);
        return result.Success ? Ok(result) : Unauthorized(result);
    }

    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<bool>), 200)]
    public async Task<IActionResult> Logout()
        => Ok(await _auth.LogoutAsync(CurrentUserId, CurrentJti));
}

// ══════════════════════════════════════════════════════════════════════════════
//  2. USER CONTROLLER
// ══════════════════════════════════════════════════════════════════════════════
[Route("api/v1/users")]
[Authorize]
[ApiController]
public class UserController : BaseController
{
    private readonly IUserService _user;
    public UserController(IUserService user) => _user = user;

    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
        => Ok(await _user.GetProfileAsync(CurrentUserId));

    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest req)
        => Ok(await _user.UpdateProfileAsync(CurrentUserId, req));

    [HttpGet("notifications")]
    public async Task<IActionResult> GetNotifications([FromQuery] bool unreadOnly = false)
        => Ok(await _user.GetNotificationsAsync(CurrentUserId, unreadOnly));

    [HttpPut("notifications/read-all")]
    public async Task<IActionResult> MarkAllRead()
        => Ok(await _user.MarkNotificationsReadAsync(CurrentUserId));

    [HttpPost("face-profile")]
    [Authorize(Roles = "Student,Organizer,Admin")]
    [ProducesResponseType(typeof(ApiResponse<bool>), 200)]
    public async Task<IActionResult> RegisterFaceProfile([FromBody] RegisterFaceProfileRequest req)
    {
        if (req.FaceVector == null || req.FaceVector.Length != 128)
            return BadRequest(new ApiResponse<bool>(false, "Face vector phải có đúng 128 chiều."));

        // Gọi sang UserService để xử lý lưu vào bảng FaceProfiles
        var result = await _user.RegisterFaceProfileAsync(CurrentUserId, req);
        return Ok(result);
    }
}

// ══════════════════════════════════════════════════════════════════════════════
//  3. EVENT CONTROLLER (Hợp nhất GetMyEvents)
// ══════════════════════════════════════════════════════════════════════════════
[Route("api/v1/events")]
[ApiController]
public class EventController : BaseController
{
    private readonly IEventServiceExtended _event;
    public EventController(IEventServiceExtended ev) => _event = ev;

    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<PagedResponse<EventResponse>>), 200)]
    public async Task<IActionResult> GetEvents([FromQuery] EventQueryRequest query)
        => Ok(await _event.GetEventsAsync(query));

    [HttpGet("my-events")]
    [Authorize(Roles = "Organizer,Admin")]
    [ProducesResponseType(typeof(ApiResponse<PagedResponse<EventResponse>>), 200)]
    public async Task<IActionResult> GetMyEvents(
        [FromQuery] int page = 1,
        [FromQuery] int size = 10,
        [FromQuery] EventStatus? status = null)
        => Ok(await _event.GetMyEventsAsync(CurrentUserId, page, size, status));

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<EventResponse>), 200)]
    [ProducesResponseType(404)]
    public async Task<IActionResult> GetEvent(int id)
        => Ok(await _event.GetEventByIdAsync(id));

    [HttpPost]
    [Authorize(Roles = "Organizer,Admin")]
    [ProducesResponseType(typeof(ApiResponse<EventResponse>), 200)]
    public async Task<IActionResult> CreateEvent([FromBody] CreateEventRequest req)
        => Ok(await _event.CreateEventAsync(CurrentUserId, req));

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Organizer,Admin")]
    [ProducesResponseType(typeof(ApiResponse<EventResponse>), 200)]
    public async Task<IActionResult> UpdateEvent(int id, [FromBody] UpdateEventRequest req)
        => Ok(await _event.UpdateEventAsync(id, CurrentUserId, CurrentUserRole, req));

    [HttpPut("{id:int}/review")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(typeof(ApiResponse<EventResponse>), 200)]
    public async Task<IActionResult> ReviewEvent(int id, [FromBody] ReviewEventRequest req)
        => Ok(await _event.ReviewEventAsync(id, CurrentUserId, req));
}

// ══════════════════════════════════════════════════════════════════════════════
//  4. REGISTRATION CONTROLLER (Hợp nhất Export Excel)
// ══════════════════════════════════════════════════════════════════════════════
[Route("api/v1/registrations")]
[ApiController]
[Authorize]
public class RegistrationController : BaseController
{
    private readonly IRegistrationService _reg;
    private readonly IExportService _export;

    public RegistrationController(IRegistrationService reg, IExportService export)
    {
        _reg = reg;
        _export = export;
    }

    [HttpPost]
    [Authorize(Roles = "Student")]
    [ProducesResponseType(typeof(ApiResponse<RegistrationResponse>), 200)]
    public async Task<IActionResult> Register([FromBody] CreateRegistrationRequest req)
        => Ok(await _reg.RegisterAsync(CurrentUserId, req));

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Student")]
    [ProducesResponseType(typeof(ApiResponse<bool>), 200)]
    public async Task<IActionResult> Cancel(int id)
        => Ok(await _reg.CancelRegistrationAsync(id, CurrentUserId));

    [HttpGet("history")]
    [Authorize(Roles = "Student")]
    [ProducesResponseType(typeof(ApiResponse<PagedResponse<RegistrationResponse>>), 200)]
    public async Task<IActionResult> GetHistory([FromQuery] int page = 1, [FromQuery] int size = 10)
        => Ok(await _reg.GetHistoryAsync(CurrentUserId, page, size));

    [HttpGet("{id:int}/qr-ticket")]
    [Authorize(Roles = "Student")]
    [ProducesResponseType(typeof(ApiResponse<RegistrationResponse>), 200)]
    public async Task<IActionResult> GetQrTicket(int id)
        => Ok(await _reg.GetQrTicketAsync(id, CurrentUserId));

    [HttpGet("event/{eventId:int}")]
    [Authorize(Roles = "Organizer,Admin")]
    [ProducesResponseType(typeof(ApiResponse<PagedResponse<RegistrationResponse>>), 200)]
    public async Task<IActionResult> GetEventRegistrations(int eventId)
        => Ok(await _reg.GetEventRegistrationsAsync(eventId, CurrentUserId));

    [HttpGet("event/{eventId:int}/export-excel")]
    [Authorize(Roles = "Organizer,Admin")]
    [ProducesResponseType(typeof(FileResult), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), 400)]
    [ProducesResponseType(typeof(ApiResponse<object>), 403)]
    public async Task<IActionResult> ExportExcel(int eventId)
    {
        try
        {
            var result = await _export.ExportRegistrationsToExcelAsync(eventId, CurrentUserId);
            return File(result.Bytes, result.ContentType, result.FileName);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new ApiResponse<object>(false, ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new ApiResponse<object>(false, ex.Message));
        }
    }
}

// ══════════════════════════════════════════════════════════════════════════════
//  5. UPLOAD CONTROLLER
// ══════════════════════════════════════════════════════════════════════════════
[Route("api/v1/uploads")]
[ApiController]
[Authorize]
public class UploadController : BaseController
{
    private readonly IUploadService _upload;
    public UploadController(IUploadService upload) => _upload = upload;

    [HttpPost("avatar")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(5_242_880)]
    [ProducesResponseType(typeof(ApiResponse<UploadResponse>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), 400)]
    public async Task<IActionResult> UploadAvatar(IFormFile file)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new ApiResponse<object>(false, "Vui lòng chọn file để upload."));

        return Ok(await _upload.UploadAvatarAsync(CurrentUserId, file));
    }

    [HttpPost("events/{eventId:int}/banner")]
    [Authorize(Roles = "Organizer")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(5_242_880)]
    [ProducesResponseType(typeof(ApiResponse<UploadResponse>), 200)]
    [ProducesResponseType(typeof(ApiResponse<object>), 400)]
    [ProducesResponseType(typeof(ApiResponse<object>), 403)]
    public async Task<IActionResult> UploadEventBanner(int eventId, IFormFile file)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new ApiResponse<object>(false, "Vui lòng chọn file để upload."));

        return Ok(await _upload.UploadEventBannerAsync(eventId, CurrentUserId, file));
    }
}

// ══════════════════════════════════════════════════════════════════════════════
//  6. CHECK-IN CONTROLLER
// ══════════════════════════════════════════════════════════════════════════════
[Route("api/v1/checkin")]
[Authorize]
[ApiController]
public class CheckInController : BaseController
{
    private readonly ICheckInService _checkin;
    public CheckInController(ICheckInService checkin) => _checkin = checkin;

    [HttpPost("session")]
    [Authorize(Roles = "Organizer")]
    public async Task<IActionResult> OpenSession(int eventId)
        => Ok(await _checkin.OpenSessionAsync(eventId, CurrentUserId));

    [HttpPost("face-scan")]
    [Authorize(Roles = "Organizer,Admin,Student")]
    public async Task<IActionResult> FaceScan([FromBody] FaceScanRequest req)
        => Ok(await _checkin.FaceScanAsync(req));

    [HttpPost("manual")]
    [Authorize(Roles = "Organizer")]
    public async Task<IActionResult> Manual([FromBody] ManualCheckinRequest req)
        => Ok(await _checkin.ManualCheckinAsync(req, CurrentUserId));
}

// ══════════════════════════════════════════════════════════════════════════════
//  7. FEEDBACK & ANALYTICS CONTROLLER
// ══════════════════════════════════════════════════════════════════════════════
[Route("api/v1")]
[Authorize]
[ApiController]
public class FeedbackController : BaseController
{
    private readonly IFeedbackService _feedback;
    public FeedbackController(IFeedbackService feedback) => _feedback = feedback;

    [HttpPost("feedbacks")]
    [Authorize(Roles = "Student")]
    public async Task<IActionResult> CreateFeedback([FromBody] CreateFeedbackRequest req)
        => Ok(await _feedback.CreateFeedbackAsync(CurrentUserId, req));

    [HttpGet("analytics/events/{eventId:int}/report")]
    [Authorize(Roles = "Organizer,Admin")]
    public async Task<IActionResult> GetEventReport(int eventId)
        => Ok(await _feedback.GetEventStatisticsAsync(eventId));

    [HttpGet("analytics/system-dashboard")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetSystemDashboard([FromQuery] int page = 1, [FromQuery] int size = 10)
        => Ok(await _feedback.GetSystemDashboardAsync(page, size));
}

// ══════════════════════════════════════════════════════════════════════════════
//  8. ADMIN CONTROLLER
// ══════════════════════════════════════════════════════════════════════════════
[Route("api/v1/admin")]
[Authorize(Roles = "Admin")]
[ApiController]
public class AdminController : BaseController
{
    private readonly IAdminService _admin;
    public AdminController(IAdminService admin) => _admin = admin;

    [HttpGet("accounts")]
    public async Task<IActionResult> GetUsers(
        [FromQuery] int page = 1,
        [FromQuery] int size = 20,
        [FromQuery] UserRole? role = null)
        => Ok(await _admin.GetUsersAsync(page, size, role));

    [HttpPost("accounts")]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest req)
        => Ok(await _admin.CreateUserAsync(req));

    [HttpPatch("accounts/{userId:int}/active")]
    public async Task<IActionResult> ToggleActive(int userId, [FromQuery] bool isActive)
        => Ok(await _admin.ToggleUserActiveAsync(userId, isActive));

    [HttpPost("students/{studentId:int}/blacklist")]
    public async Task<IActionResult> Blacklist(int studentId, [FromBody] BlacklistStudentRequest req)
        => Ok(await _admin.BlacklistStudentAsync(studentId, req));

    // ── 🌟 THÊM ENDPOINT: CẤP QUYỀN BAN TỔ CHỨC (ASSIGN) ───────────────────
    [HttpPut("accounts/{userId:int}/assign-organizer")]
    public async Task<IActionResult> AssignOrganizer(
        int userId,
        [FromBody] AdminAssignOrganizerRequest req,
        [FromServices] IAuthServiceExtended authExtended) // Inject nhanh Service mở rộng
    {
        var result = await authExtended.AssignOrganizerAsync(userId, req.OrganizationName, req.ContactPhone);
        return Ok(result);
    }

    // ── 🌟 THÊM ENDPOINT: THU HỒI QUYỀN BAN TỔ CHỨC (REVOKE) ────────────────
    [HttpPut("accounts/{userId:int}/revoke-organizer")]
    public async Task<IActionResult> RevokeOrganizer(
        int userId,
        [FromServices] IAuthServiceExtended authExtended)
    {
        var result = await authExtended.RevokeOrganizerAsync(userId);
        return Ok(result);
    }
}

// Cục Request Helper để bồ điền thông tin trên Swagger
public class AdminAssignOrganizerRequest
{
    public string OrganizationName { get; set; } = null!;
    public string ContactPhone { get; set; } = null!;
}

// ══════════════════════════════════════════════════════════════════════════════
//  9. MASTER DATA CONTROLLER
// ══════════════════════════════════════════════════════════════════════════════
[Route("api/v1/master-data")]
[ApiController]
[AllowAnonymous]
[ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
public class MasterDataController : ControllerBase
{
    private readonly IMasterDataService _masterData;
    public MasterDataController(IMasterDataService masterData) => _masterData = masterData;

    [HttpGet("campuses")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<MasterDataResponse>>), 200)]
    public IActionResult GetCampuses()
        => Ok(_masterData.GetCampuses());

    [HttpGet("majors")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<MasterDataResponse>>), 200)]
    public IActionResult GetMajors([FromQuery] string? campus = null)
        => Ok(_masterData.GetMajors(campus));

    [HttpGet("event-categories")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<MasterDataResponse>>), 200)]
    public IActionResult GetEventCategories()
        => Ok(_masterData.GetEventCategories());

    [HttpGet("all")]
    [ProducesResponseType(200)]
    public IActionResult GetAll() => Ok(new
    {
        Success = true,
        Message = "OK",
        Data = new
        {
            Campuses = _masterData.GetCampuses().Data,
            Majors = _masterData.GetMajors().Data,
            EventCategories = _masterData.GetEventCategories().Data,
        }
    });
}

