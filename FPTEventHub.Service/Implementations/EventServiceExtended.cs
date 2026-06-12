using FPTEventHub.Domain.Enums;
using FPTEventHub.Repository.UnitOfWork;
using FPTEventHub.Service.DTOs.Response;
using FPTEventHub.Service.Interfaces;

namespace FPTEventHub.Service.Implementations;

public class EventServiceExtended : EventService, IEventServiceExtended
{
    private readonly IUnitOfWork _uow;

    // Inject đầy đủ UoW và EmailService cho class cha
    public EventServiceExtended(IUnitOfWork uow, IEmailService emailService)
        : base(uow, emailService)
    {
        _uow = uow;
    }

    public async Task<ApiResponse<PagedResponse<EventResponse>>> GetMyEventsAsync(
        int organizerUserId, int page, int size, EventStatus? status)
    {
        // 1. Lấy thông tin Organizer từ UserId người dùng
        var organizer = await _uow.Organizers.GetByUserIdAsync(organizerUserId);
        if (organizer is null)
        {
            return new ApiResponse<PagedResponse<EventResponse>>(
                false, "Tài khoản không thuộc Ban tổ chức nào.", null!);
        }

        // 2. Lấy dữ liệu phân trang từ tầng Repo
        var (items, total) = await _uow.Events.GetByOrganizerAsync(organizer.OrganizerId, page, size, status);

        // 3. Map chính xác 16 tham số dựa trên thuộc tính thực tế của Entity Event bồ vừa gửi
        var eventResponses = items.Select(e => new EventResponse(
            e.EventId,                               // 1. int
            e.Title,                                 // 2. string
            e.Description,                           // 3. string?
            e.Category,                              // 4. string
            e.Location,                              // 5. string
            e.StartTime,                             // 6. DateTime
            e.EndTime,                               // 7. DateTime
            e.MaxCapacity,                           // 8. int
            e.CurrentRegistered,                     // 9. int (Ăn khớp luôn với trường số lượng đã đăng ký)
            0,                                       // 10. int (Trường số còn lại, tạm để 0)
            e.BannerUrl,                             // 11. string?
            e.Status,                                // 12. EventStatus
            e.CheckinMethod,                         // 13. CheckinMethod
            e.RejectionReason ?? "",                 // 14. string (Chính là Lý do Admin từ chối [FIX #7] của bồ nè!)
            "",                                      // 15. string (Trường chuỗi còn lại)
            e.CreatedAt                              // 16. DateTime (Thời gian tạo thực tế của Event)
        )).ToList();

        // 4. Khởi tạo PagedResponse bằng Constructor nhận tham số
        var pagedResponse = new PagedResponse<EventResponse>(
            eventResponses,
            total,
            page,
            size
        );

        return new ApiResponse<PagedResponse<EventResponse>>(true, "Lấy danh sách sự kiện của tôi thành công.", pagedResponse);
    }
}