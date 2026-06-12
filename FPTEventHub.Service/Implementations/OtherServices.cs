using FPTEventHub.Domain.Entities;
using FPTEventHub.Domain.Enums;
using FPTEventHub.Repository.UnitOfWork;
using FPTEventHub.Service.DTOs.Request;
using FPTEventHub.Service.DTOs.Response;
using FPTEventHub.Service.Interfaces;

namespace FPTEventHub.Service.Implementations;

// ─── CheckInService ───────────────────────────────────────────────────────────
public class CheckInService : ICheckInService
{
    private const float FaceThreshold = 0.85f; // Cosine similarity threshold

    private readonly IUnitOfWork _uow;

    public CheckInService(IUnitOfWork uow) => _uow = uow;

    /// <summary>
    /// Organizer mở cổng điểm danh → chuyển event.Status = Ongoing.
    /// </summary>
    public async Task<ApiResponse<bool>> OpenSessionAsync(int eventId, int organizerUserId)
    {
        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev is null) return new ApiResponse<bool>(false, "Sự kiện không tồn tại.");

        var org = await _uow.Organizers.GetByUserIdAsync(organizerUserId);
        if (org is null || ev.OrganizerId != org.OrganizerId)
            return new ApiResponse<bool>(false, "Bạn không có quyền mở session cho sự kiện này.");

        if (ev.Status != EventStatus.Approved)
            return new ApiResponse<bool>(false, "Chỉ mở session cho sự kiện đã được phê duyệt.");

        ev.Status    = EventStatus.Ongoing;
        ev.UpdatedAt = DateTime.UtcNow;
        _uow.Events.Update(ev);
        await _uow.SaveChangesAsync();

        return new ApiResponse<bool>(true, "Đã mở cổng điểm danh.", true);
    }

    /// <summary>
    /// [FIX #4] Nhận float[512] face vector từ Edge AI Camera.
    /// [BỔ SUNG #5] Kiểm tra event.Status == Ongoing trước khi scan.
    /// </summary>
    public async Task<ApiResponse<CheckInResponse>> FaceScanAsync(FaceScanRequest request)
    {
        if (request.FaceVector.Length != 128)
            return new ApiResponse<CheckInResponse>(false,
                "Face vector phải có đúng 128 chiều.");

        // [BỔ SUNG #5] Kiểm tra session đang mở
        var ev = await _uow.Events.GetByIdAsync(request.EventId);
        if (ev is null)
            return new ApiResponse<CheckInResponse>(false, "Sự kiện không tồn tại.");

        if (ev.Status != EventStatus.Ongoing)
            return new ApiResponse<CheckInResponse>(false,
                "Session check-in chưa được mở hoặc đã đóng. Liên hệ Ban tổ chức.",
                new CheckInResponse(false, "CHECK_IN_SESSION_CLOSED", null, null, null,
                    CheckinMethodLog.FaceRecognition, null));

        // Tìm face match trong pool sinh viên đã đăng ký
        var matches = (await _uow.FaceProfiles.FindTopMatchesAsync(
            request.FaceVector, request.EventId, topN: 1)).ToList();

        if (!matches.Any())
            return new ApiResponse<CheckInResponse>(false,
                "Không nhận diện được khuôn mặt trong danh sách đăng ký.",
                new CheckInResponse(false, "FACE_NOT_FOUND", null, null, DateTime.UtcNow,
                    CheckinMethodLog.FaceRecognition, null));

        var (studentId, distance) = matches.First();
        var confidenceScore = 1f - distance; // cosine distance → similarity

        if (confidenceScore < FaceThreshold)
            return new ApiResponse<CheckInResponse>(false,
                $"Độ tin cậy nhận diện quá thấp ({confidenceScore:P0}). Vui lòng thử QR hoặc thẻ.",
                new CheckInResponse(false, "LOW_CONFIDENCE", null, null, DateTime.UtcNow,
                    CheckinMethodLog.FaceRecognition, confidenceScore));

        // Tìm registration của sinh viên này
        var registration = await _uow.Registrations.GetByStudentAndEventAsync(studentId, request.EventId);
        if (registration is null || registration.Status == RegistrationStatus.Cancelled)
            return new ApiResponse<CheckInResponse>(false,
                "Sinh viên không có đăng ký hợp lệ cho sự kiện này.",
                new CheckInResponse(false, "NOT_REGISTERED", null, null, DateTime.UtcNow,
                    CheckinMethodLog.FaceRecognition, confidenceScore));

        return await ProcessCheckInAsync(registration, CheckinMethodLog.FaceRecognition,
            confidenceScore, request.DeviceId, verifiedBy: null);
    }

    /// <summary>
    /// Organizer duyệt tay — ghi verified_by = organizer's user_id.
    /// </summary>
    public async Task<ApiResponse<CheckInResponse>> ManualCheckinAsync(
        ManualCheckinRequest request, int verifierUserId)
    {
        // [BỔ SUNG #5] Kiểm tra session
        var reg = await _uow.Registrations.GetWithDetailsAsync(request.RegistrationId);
        if (reg is null)
            return new ApiResponse<CheckInResponse>(false, "Không tìm thấy đăng ký.");

        var ev = await _uow.Events.GetByIdAsync(reg.EventId);
        if (ev is null || ev.Status != EventStatus.Ongoing)
            return new ApiResponse<CheckInResponse>(false,
                "Session check-in chưa được mở hoặc đã đóng.");

        return await ProcessCheckInAsync(reg, CheckinMethodLog.Manual,
            confidenceScore: null, deviceId: null, verifiedBy: verifierUserId,
            note: request.Note);
    }

    // ── Helper dùng chung cho mọi phương thức check-in ───────────────────────
    private async Task<ApiResponse<CheckInResponse>> ProcessCheckInAsync(
        Registration reg,
        CheckinMethodLog method,
        float? confidenceScore,
        string? deviceId,
        int? verifiedBy,
        string? note = null)
    {
        var student = reg.Student;
        var studentName = student?.User?.FullName ?? "N/A";
        var studentCode = student?.StudentCode ?? "N/A";

        // Đã check-in rồi?
        var existing = await _uow.CheckIns.GetByRegistrationIdAsync(reg.RegistrationId);
        if (existing is not null)
            return new ApiResponse<CheckInResponse>(false,
                $"Sinh viên {studentName} đã check-in lúc {existing.CheckinTime:HH:mm}.",
                new CheckInResponse(false, "ALREADY_CHECKED_IN", studentName, studentCode,
                    existing.CheckinTime, existing.Method, existing.ConfidenceScore));

        // Tạo CheckIn record
        var checkIn = new CheckIn
        {
            RegistrationId = reg.RegistrationId,
            CheckinTime    = DateTime.UtcNow,
            Method         = method,
            ConfidenceScore = confidenceScore,
            DeviceId       = deviceId,
            IsValid        = true,
            Note           = note,
            VerifiedBy     = verifiedBy, // [FIX v1.1] Ghi audit trail người duyệt tay
        };

        await _uow.CheckIns.AddAsync(checkIn);

        // Cập nhật registration → attended
        // (Trigger DB cũng làm điều này, nhưng cập nhật ở đây để response ngay lập tức chính xác)
        reg.Status = RegistrationStatus.Attended;
        _uow.Registrations.Update(reg);

        await _uow.SaveChangesAsync();

        return new ApiResponse<CheckInResponse>(true, $"✅ Chào mừng {studentName}!",
            new CheckInResponse(true, "SUCCESS", studentName, studentCode,
                checkIn.CheckinTime, method, confidenceScore));
    }
}

// ─── FeedbackService ─────────────────────────────────────────────────────────
public class FeedbackService : IFeedbackService
{
    private readonly IUnitOfWork _uow;
    public FeedbackService(IUnitOfWork uow) => _uow = uow;

    /// <summary>
    /// Ràng buộc: sinh viên phải có checkin.is_valid == true mới được feedback.
    /// </summary>
    public async Task<ApiResponse<FeedbackResponse>> CreateFeedbackAsync(
        int studentUserId, CreateFeedbackRequest req)
    {
        if (req.Rating < 1 || req.Rating > 5)
            return new ApiResponse<FeedbackResponse>(false, "Rating phải từ 1 đến 5.");

        var student = await _uow.Students.GetByUserIdAsync(studentUserId);
        if (student is null)
            return new ApiResponse<FeedbackResponse>(false, "Không tìm thấy sinh viên.");

        // Kiểm tra sự kiện đã kết thúc chưa
        var ev = await _uow.Events.GetByIdAsync(req.EventId);
        if (ev is null)
            return new ApiResponse<FeedbackResponse>(false, "Sự kiện không tồn tại.");

        if (ev.Status != EventStatus.Completed)
            return new ApiResponse<FeedbackResponse>(false, "Chỉ có thể đánh giá sau khi sự kiện kết thúc.");

        // Kiểm tra đã check-in hợp lệ chưa
        var registration = await _uow.Registrations.GetByStudentAndEventAsync(student.StudentId, req.EventId);
        if (registration is null)
            return new ApiResponse<FeedbackResponse>(false, "Bạn chưa đăng ký sự kiện này.");

        var checkIn = await _uow.CheckIns.GetByRegistrationIdAsync(registration.RegistrationId);
        if (checkIn is null || !checkIn.IsValid)
            return new ApiResponse<FeedbackResponse>(false,
                "Bạn cần tham dự thực tế sự kiện mới có thể đánh giá.");

        // Kiểm tra đã feedback chưa
        if (await _uow.Feedbacks.ExistsAsync(student.StudentId, req.EventId))
            return new ApiResponse<FeedbackResponse>(false, "Bạn đã đánh giá sự kiện này rồi.");

        var feedback = new Feedback
        {
            StudentId   = student.StudentId,
            EventId     = req.EventId,
            Rating      = req.Rating,
            Comment     = req.Comment,
        };

        await _uow.Feedbacks.AddAsync(feedback);
        await _uow.SaveChangesAsync();

        return new ApiResponse<FeedbackResponse>(true, "Cảm ơn bạn đã đánh giá!",
            new FeedbackResponse(feedback.FeedbackId,
                student.User?.FullName ?? "", feedback.Rating,
                feedback.Comment, feedback.SubmittedAt));
    }

    public async Task<ApiResponse<EventStatisticsResponse>> GetEventStatisticsAsync(int eventId)
    {
        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev is null)
            return new ApiResponse<EventStatisticsResponse>(false, "Sự kiện không tồn tại.");

        var regs    = (await _uow.Registrations.GetByEventIdAsync(eventId)).ToList();
        var checkIns = regs
            .Where(r => r.CheckIn is not null && r.CheckIn.IsValid)
            .Select(r => r.CheckIn!).ToList();
        var feedbacks = (await _uow.Feedbacks.FindAsync(f => f.EventId == eventId)).ToList();

        var totalCheckins   = checkIns.Count;
        var attendanceRate  = ev.CurrentRegistered > 0
            ? Math.Round((double)totalCheckins / ev.CurrentRegistered * 100, 2) : 0;
        var avgRating       = feedbacks.Any() ? (double?)feedbacks.Average(f => f.Rating) : null;

        return new ApiResponse<EventStatisticsResponse>(true, "OK",
            new EventStatisticsResponse(
                ev.EventId, ev.Title, ev.MaxCapacity, ev.CurrentRegistered,
                totalCheckins, attendanceRate, avgRating, feedbacks.Count));
    }

    public async Task<ApiResponse<PagedResponse<EventStatisticsResponse>>> GetSystemDashboardAsync(
        int page, int size)
    {
        var (events, total) = await _uow.Events.GetPagedAsync(
            page, size, null, null, null, EventStatus.Completed);

        var stats = new List<EventStatisticsResponse>();
        foreach (var ev in events)
        {
            var result = await GetEventStatisticsAsync(ev.EventId);
            if (result.Data is not null) stats.Add(result.Data);
        }

        return new ApiResponse<PagedResponse<EventStatisticsResponse>>(true, "OK",
            new PagedResponse<EventStatisticsResponse>(stats, total, page, size));
    }
}

// ─── AdminService ─────────────────────────────────────────────────────────────
public class AdminService : IAdminService
{
    private readonly IUnitOfWork _uow;
    private readonly IJwtService _jwt;

    public AdminService(IUnitOfWork uow, IJwtService jwt)
    {
        _uow = uow;
        _jwt = jwt;
    }

    public async Task<ApiResponse<PagedResponse<UserProfileResponse>>> GetUsersAsync(
        int page, int size, UserRole? role)
    {
        var users = await _uow.Users.FindAsync(u =>
            role == null || u.Role == role);
        var list = users.ToList();
        var paged = list.Skip((page - 1) * size).Take(size);

        var result = new List<UserProfileResponse>();
        foreach (var u in paged)
        {
            var full = await _uow.Users.GetWithStudentAsync(u.UserId)
                       ?? await _uow.Users.GetWithOrganizerAsync(u.UserId);
            if (full is not null) result.Add(MapProfile(full));
        }

        return new ApiResponse<PagedResponse<UserProfileResponse>>(true, "OK",
            new PagedResponse<UserProfileResponse>(result, list.Count, page, size));
    }

    public async Task<ApiResponse<UserProfileResponse>> CreateUserAsync(CreateUserRequest req)
    {
        var exists = await _uow.Users.GetByEmailAsync(req.Email);
        if (exists is not null)
            return new ApiResponse<UserProfileResponse>(false, "Email đã tồn tại trong hệ thống.");

        await _uow.BeginTransactionAsync();
        try
        {
            var user = new User
            {
                Email        = req.Email,
                PasswordHash = string.Empty,
                FullName     = req.FullName,
                Role         = req.Role,
                IsActive     = true,
            };
            await _uow.Users.AddAsync(user);
            await _uow.SaveChangesAsync();

            if (req.Role == UserRole.Student)
            {
                if (req.StudentCode is null || req.ClassName is null || req.Major is null || req.Campus is null)
                    throw new ArgumentException("Thiếu thông tin sinh viên.");

                await _uow.Students.AddAsync(new Student
                {
                    UserId      = user.UserId,
                    StudentCode = req.StudentCode,
                    ClassName   = req.ClassName,
                    Major       = req.Major,
                    Campus      = req.Campus.Value,
                });
            }
            else if (req.Role == UserRole.Organizer)
            {
                if (req.OrganizationName is null)
                    throw new ArgumentException("Thiếu tên tổ chức.");

                await _uow.Organizers.AddAsync(new Organizer
                {
                    UserId           = user.UserId,
                    OrganizationName = req.OrganizationName,
                    ContactPhone     = req.ContactPhone,
                    IsVerified       = true, // Admin tạo tay → xác minh luôn
                });
            }

            await _uow.CommitAsync();
            var full = await _uow.Users.GetWithStudentAsync(user.UserId)
                       ?? await _uow.Users.GetWithOrganizerAsync(user.UserId);
            return new ApiResponse<UserProfileResponse>(true, "Tạo tài khoản thành công.", MapProfile(full!));
        }
        catch (Exception ex)
        {
            await _uow.RollbackAsync();
            return new ApiResponse<UserProfileResponse>(false, $"Lỗi: {ex.Message}");
        }
    }

    public async Task<ApiResponse<bool>> ToggleUserActiveAsync(int userId, bool isActive)
    {
        var user = await _uow.Users.GetByIdAsync(userId);
        if (user is null)
            return new ApiResponse<bool>(false, "Không tìm thấy người dùng.");

        user.IsActive  = isActive;
        user.UpdatedAt = DateTime.UtcNow;
        _uow.Users.Update(user);
        await _uow.SaveChangesAsync();

        // Thu hồi JWT ngay lập tức khi khóa tài khoản
        if (!isActive)
            _jwt.RevokeToken($"user:{userId}"); // Invalidate all tokens for this user

        return new ApiResponse<bool>(true,
            isActive ? "Đã kích hoạt tài khoản." : "Đã khóa tài khoản.", true);
    }

    /// <summary>
    /// [FIX v1.1] Thêm/gỡ Blacklist sinh viên.
    /// Nếu blacklist = true, bắt buộc có Reason + ghi BlacklistedAt.
    /// </summary>
    public async Task<ApiResponse<bool>> BlacklistStudentAsync(
        int studentId, BlacklistStudentRequest req)
    {
        var student = await _uow.Students.GetByIdAsync(studentId);
        if (student is null)
            return new ApiResponse<bool>(false, "Không tìm thấy sinh viên.");

        if (req.IsBlacklisted && string.IsNullOrWhiteSpace(req.Reason))
            return new ApiResponse<bool>(false,
                "Bắt buộc phải cung cấp lý do khi thêm vào danh sách cấm.");

        student.IsBlacklisted   = req.IsBlacklisted;
        student.BlacklistReason = req.IsBlacklisted ? req.Reason : null;
        student.BlacklistedAt   = req.IsBlacklisted ? DateTime.UtcNow : null;
        _uow.Students.Update(student);
        await _uow.SaveChangesAsync();

        return new ApiResponse<bool>(true,
            req.IsBlacklisted ? "Đã thêm vào danh sách cấm." : "Đã gỡ khỏi danh sách cấm.", true);
    }

    private static UserProfileResponse MapProfile(User u) => new(
        u.UserId, u.Email, u.FullName, u.AvatarUrl, u.Role, u.IsActive,
        u.Student is null ? null : new StudentDetailResponse(
            u.Student.StudentId, u.Student.StudentCode, u.Student.ClassName,
            u.Student.Major, u.Student.Campus, u.Student.IsBlacklisted),
        u.Organizer is null ? null : new OrganizerDetailResponse(
            u.Organizer.OrganizerId, u.Organizer.OrganizationName,
            u.Organizer.ContactPhone, u.Organizer.IsVerified)
    );
}
