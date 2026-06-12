using FPTEventHub.Domain.Entities;
using FPTEventHub.Domain.Enums;
using FPTEventHub.Repository.UnitOfWork;
using FPTEventHub.Service.DTOs.Request;
using FPTEventHub.Service.DTOs.Response;
using FPTEventHub.Service.Interfaces;

namespace FPTEventHub.Service.Implementations;

public class EventService : IEventService
{
    protected readonly IUnitOfWork _uow;
    protected readonly IEmailService _email;

    public EventService(IUnitOfWork uow, IEmailService email)
    {
        _uow = uow;
        _email = email;
    }

    public async Task<ApiResponse<PagedResponse<EventResponse>>> GetEventsAsync(EventQueryRequest query)
    {
        var (items, total) = await _uow.Events.GetPagedAsync(
            query.Page, query.Size, query.Category, null, query.Keyword, query.Status);

        var responses = items.Select(e => MapEvent(e)).ToList();

        return new ApiResponse<PagedResponse<EventResponse>>(true, "OK",
            new PagedResponse<EventResponse>(responses, total, query.Page, query.Size));
    }

    public async Task<ApiResponse<EventResponse>> GetEventByIdAsync(int eventId)
    {
        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev is null)
            return new ApiResponse<EventResponse>(false, "Sự kiện không tồn tại.");

        var org = await _uow.Organizers.GetByIdAsync(ev.OrganizerId);
        string orgName = org?.OrganizationName ?? "";
        string orgEmail = "";
        if (org is not null)
        {
            var user = await _uow.Users.GetByIdAsync(org.UserId);
            orgEmail = user?.Email ?? "";
        }

        return new ApiResponse<EventResponse>(true, "OK", MapEvent(ev, orgName, orgEmail));
    }

    /// <summary>
    /// 🛠️ FIX LỖI 500 & CHỐNG LỖI INIT-ONLY PROPERTY CỦA C#
    /// </summary>
    public async Task<ApiResponse<EventResponse>> CreateEventAsync(int userId, CreateEventRequest req)
    {
        // 🌟 GIẢI PHÁP: Tạo biến cục bộ hứng múi giờ UTC thay vì gán đè vào biến 'req' bị dính init-only
        var startTimeUtc = DateTime.SpecifyKind(req.StartTime, DateTimeKind.Utc);
        var endTimeUtc = DateTime.SpecifyKind(req.EndTime, DateTimeKind.Utc);

        // 1. Kiểm tra tài khoản này có thuộc Ban tổ chức nào không
        var org = await _uow.Organizers.GetByUserIdAsync(userId);
        if (org is null)
            return new ApiResponse<EventResponse>(false, "Tài khoản của bạn chưa kích hoạt quyền Ban tổ chức.");

        // 2. Validate thời gian (Sử dụng biến Utc mới tạo)
        if (endTimeUtc <= startTimeUtc)
            return new ApiResponse<EventResponse>(false, "Thời gian kết thúc phải sau thời gian bắt đầu.");

        if (startTimeUtc <= DateTime.UtcNow)
            return new ApiResponse<EventResponse>(false, "Thời gian bắt đầu phải là tương lai.");

        // 3. Validate trùng lịch địa điểm (Sử dụng biến Utc mới tạo)
        var hasConflict = await _uow.Events.HasLocationConflictAsync(
            req.Location, startTimeUtc, endTimeUtc);
        if (hasConflict)
            return new ApiResponse<EventResponse>(false,
                $"Địa điểm '{req.Location}' đã có sự kiện khác trong khung giờ này.");

        // 4. Khởi tạo Entity với các biến UTC chuẩn chỉnh
        var ev = new Event
        {
            OrganizerId = org.OrganizerId,
            Title = req.Title,
            Description = req.Description,
            Category = req.Category,
            Location = req.Location,
            StartTime = startTimeUtc, // Lưu biến UTC vào Database công khai
            EndTime = endTimeUtc,     // Lưu biến UTC vào Database công khai
            MaxCapacity = req.MaxCapacity,
            BannerUrl = req.BannerUrl,
            Status = EventStatus.Pending,
            CheckinMethod = req.CheckinMethod,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await _uow.Events.AddAsync(ev);
        await _uow.SaveChangesAsync();

        var user = await _uow.Users.GetByIdAsync(org.UserId);
        string orgEmail = user?.Email ?? "";

        return new ApiResponse<EventResponse>(true, "Tạo sự kiện thành công, đang chờ Admin duyệt.",
            MapEvent(ev, org.OrganizationName, orgEmail));
    }

    public async Task<ApiResponse<EventResponse>> UpdateEventAsync(
        int eventId, int requestUserId, UserRole requestUserRole, UpdateEventRequest req)
    {
        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev is null)
            return new ApiResponse<EventResponse>(false, "Sự kiện không tồn tại.");

        if (requestUserRole == UserRole.Organizer)
        {
            var org = await _uow.Organizers.GetByUserIdAsync(requestUserId);
            if (org is null || ev.OrganizerId != org.OrganizerId)
                return new ApiResponse<EventResponse>(false,
                    "Bạn không có quyền chỉnh sửa sự kiện này.");
        }

        if (ev.Status is EventStatus.Completed or EventStatus.Cancelled)
            return new ApiResponse<EventResponse>(false, "Không thể sửa sự kiện đã hoàn thành hoặc đã hủy.");

        if (req.Title is not null) ev.Title = req.Title;
        if (req.Description is not null) ev.Description = req.Description;
        if (req.Category is not null) ev.Category = req.Category;
        if (req.Location is not null) ev.Location = req.Location;
        
        // Đoạn này gán vào 'ev' (Entity từ DB) chứ không gán vào 'req' nên hoàn toàn không bị lỗi init-only
        if (req.StartTime.HasValue) ev.StartTime = DateTime.SpecifyKind(req.StartTime.Value, DateTimeKind.Utc);
        if (req.EndTime.HasValue) ev.EndTime = DateTime.SpecifyKind(req.EndTime.Value, DateTimeKind.Utc);
        
        if (req.MaxCapacity.HasValue) ev.MaxCapacity = req.MaxCapacity.Value;
        if (req.BannerUrl is not null) ev.BannerUrl = req.BannerUrl;
        if (req.CheckinMethod.HasValue) ev.CheckinMethod = req.CheckinMethod.Value;
        ev.UpdatedAt = DateTime.UtcNow;

        _uow.Events.Update(ev);
        await _uow.SaveChangesAsync();

        if (ev.Status == EventStatus.Cancelled)
        {
            var registrations = await _uow.Registrations.GetByEventIdAsync(eventId);
            var emails = registrations
                .Where(r => r.Status is RegistrationStatus.Confirmed or RegistrationStatus.Attended)
                .Select(r => r.Student.User.Email)
                .ToList();

            if (emails.Any())
            {
                try
                {
                    await _email.SendEventCancelledAsync(emails, ev.Title, "Ban tổ chức đã hủy sự kiện.");
                }
                catch
                {
                    // Nuốt lỗi mail
                }
            }
        }

        var currentOrg = await _uow.Organizers.GetByIdAsync(ev.OrganizerId);
        string orgName = currentOrg?.OrganizationName ?? "";
        string orgEmail = "";
        if (currentOrg is not null)
        {
            var user = await _uow.Users.GetByIdAsync(currentOrg.UserId);
            orgEmail = user?.Email ?? "";
        }

        return new ApiResponse<EventResponse>(true, "Cập nhật thành công.", MapEvent(ev, orgName, orgEmail));
    }

    public async Task<ApiResponse<EventResponse>> ReviewEventAsync(
        int eventId, int adminUserId, ReviewEventRequest req)
    {
        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev is null)
            return new ApiResponse<EventResponse>(false, "Sự kiện không tồn tại.");

        if (ev.Status != EventStatus.Pending)
            return new ApiResponse<EventResponse>(false, "Chỉ duyệt được sự kiện đang ở trạng thái Pending.");

        var decision = req.Decision.ToLower();
        if (decision == "approved")
        {
            ev.Status = EventStatus.Approved;
        }
        else if (decision == "rejected")
        {
            if (string.IsNullOrWhiteSpace(req.RejectionReason))
                return new ApiResponse<EventResponse>(false, "Vui lòng cung cấp lý do từ chối.");

            ev.Status = EventStatus.Rejected;
            ev.RejectionReason = req.RejectionReason;
        }
        else
        {
            return new ApiResponse<EventResponse>(false, "Decision không hợp lệ. Dùng 'approved' hoặc 'rejected'.");
        }

        ev.UpdatedAt = DateTime.UtcNow;
        _uow.Events.Update(ev);
        await _uow.SaveChangesAsync();

        var org = await _uow.Organizers.GetByIdAsync(ev.OrganizerId);
        string orgName = org?.OrganizationName ?? "";
        string orgEmail = "";

        if (org is not null)
        {
            var orgUser = await _uow.Users.GetByIdAsync(org.UserId);
            if (orgUser is not null)
            {
                orgEmail = orgUser.Email;
                try
                {
                    await _email.SendEventDecisionAsync(
                        orgUser.Email, org.OrganizationName,
                        ev.Title, decision, req.RejectionReason);
                }
                catch
                {
                    // Nuốt lỗi mail
                }
            }
        }

        return new ApiResponse<EventResponse>(true,
            $"Sự kiện đã được {(decision == "approved" ? "phê duyệt" : "từ chối")}.", MapEvent(ev, orgName, orgEmail));
    }

    private static EventResponse MapEvent(Event ev, string? overridenOrgName = null, string? overridenOrgEmail = null) => new(
        ev.EventId,
        ev.Title,
        ev.Description,
        ev.Category,
        ev.Location,
        ev.StartTime,
        ev.EndTime,
        ev.MaxCapacity,
        ev.CurrentRegistered,
        ev.MaxCapacity - ev.CurrentRegistered,
        ev.BannerUrl,
        ev.Status,
        ev.CheckinMethod,
        !string.IsNullOrEmpty(overridenOrgName) ? overridenOrgName : (ev.Organizer?.OrganizationName ?? ""),
        !string.IsNullOrEmpty(overridenOrgEmail) ? overridenOrgEmail : (ev.Organizer?.User?.Email ?? ""),
        ev.CreatedAt
    );
}