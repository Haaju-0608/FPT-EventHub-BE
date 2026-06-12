using FPTEventHub.Domain.Entities;
using FPTEventHub.Domain.Enums;
using FPTEventHub.Repository.UnitOfWork;
using FPTEventHub.Service.DTOs.Request;
using FPTEventHub.Service.DTOs.Response;
using FPTEventHub.Service.Interfaces;

namespace FPTEventHub.Service.Implementations;

public class RegistrationService : IRegistrationService
{
    private readonly IUnitOfWork  _uow;
    private readonly IEmailService _email;
    private readonly IQrService   _qr;

    public RegistrationService(IUnitOfWork uow, IEmailService email, IQrService qr)
    {
        _uow   = uow;
        _email = email;
        _qr    = qr;
    }

    public async Task<ApiResponse<RegistrationResponse>> RegisterAsync(
        int studentUserId, CreateRegistrationRequest req)
    {
        // Lấy Student entity
        var student = await _uow.Students.GetByUserIdAsync(studentUserId);
        if (student is null)
            return new ApiResponse<RegistrationResponse>(false, "Không tìm thấy thông tin sinh viên.");

        // [FIX #2] Check Blacklist
        if (student.IsBlacklisted)
            return new ApiResponse<RegistrationResponse>(false,
                $"Tài khoản của bạn đang bị hạn chế tham gia sự kiện. Lý do: {student.BlacklistReason}");

        // Kiểm tra sự kiện tồn tại & đang mở đăng ký
        var ev = await _uow.Events.GetByIdAsync(req.EventId);
        if (ev is null)
            return new ApiResponse<RegistrationResponse>(false, "Sự kiện không tồn tại.");

        if (ev.Status != EventStatus.Approved)
            return new ApiResponse<RegistrationResponse>(false, "Sự kiện chưa mở đăng ký.");

        if (ev.StartTime <= DateTime.UtcNow)
            return new ApiResponse<RegistrationResponse>(false, "Sự kiện đã bắt đầu, không thể đăng ký.");

        // Kiểm tra đã đăng ký chưa
        var existing = await _uow.Registrations.GetByStudentAndEventAsync(student.StudentId, req.EventId);
        if (existing is not null)
            return new ApiResponse<RegistrationResponse>(false, "Bạn đã đăng ký sự kiện này rồi.");

        // Kiểm tra còn slot
        if (ev.CurrentRegistered >= ev.MaxCapacity)
            return new ApiResponse<RegistrationResponse>(false, "Sự kiện đã đầy chỗ.");

        await _uow.BeginTransactionAsync();
        try
        {
            // Sinh QR token
            var qrToken = _qr.GenerateQrToken(0, student.StudentId, req.EventId, ev.EndTime);
            var qrBase64 = _qr.GenerateQrImageBase64(qrToken);

            var registration = new Registration
            {
                StudentId   = student.StudentId,
                EventId     = req.EventId,
                Status      = RegistrationStatus.Confirmed,
                QrToken     = qrToken,
                QrExpiresAt = ev.EndTime,
            };

            await _uow.Registrations.AddAsync(registration);

            // Thêm Notification record
            await _uow.Notifications.AddAsync(new Notification
            {
                UserId  = studentUserId,
                EventId = req.EventId,
                Type    = NotificationType.RegistrationConfirm,
                Title   = "✅ Đăng ký thành công!",
                Body    = $"Bạn đã đăng ký thành công sự kiện \"{ev.Title}\". Vui lòng kiểm tra email để nhận QR vào cửa.",
            });

            await _uow.CommitAsync();

            // Gửi email (sau commit để không rollback khi email fail)
            try
            {
                await _email.SendRegistrationConfirmAsync(
                    student.User.Email, student.User.FullName, ev.Title, qrBase64);
            }
            catch { /* Log warning — email fail không ảnh hưởng đăng ký */ }

            var saved = await _uow.Registrations.GetWithDetailsAsync(registration.RegistrationId);
            return new ApiResponse<RegistrationResponse>(true, "Đăng ký thành công!", MapRegistration(saved!));
        }
        catch
        {
            await _uow.RollbackAsync();
            return new ApiResponse<RegistrationResponse>(false, "Đăng ký thất bại. Vui lòng thử lại.");
        }
    }

    public async Task<ApiResponse<bool>> CancelRegistrationAsync(int registrationId, int studentUserId)
    {
        var student = await _uow.Students.GetByUserIdAsync(studentUserId);
        if (student is null)
            return new ApiResponse<bool>(false, "Không tìm thấy sinh viên.");

        var reg = await _uow.Registrations.GetWithDetailsAsync(registrationId);
        if (reg is null)
            return new ApiResponse<bool>(false, "Không tìm thấy đăng ký.");

        if (reg.StudentId != student.StudentId)
            return new ApiResponse<bool>(false, "Bạn không có quyền hủy đăng ký này.");

        if (reg.Status == RegistrationStatus.Cancelled)
            return new ApiResponse<bool>(false, "Đăng ký này đã bị hủy trước đó.");

        if (reg.Status == RegistrationStatus.Attended)
            return new ApiResponse<bool>(false, "Không thể hủy khi đã check-in.");

        // Kiểm tra quy tắc hủy: phải trước giờ bắt đầu ít nhất 12h
        var hoursUntilStart = (reg.Event.StartTime - DateTime.UtcNow).TotalHours;
        if (hoursUntilStart < 12)
            return new ApiResponse<bool>(false, "Chỉ có thể hủy trước khi sự kiện bắt đầu ít nhất 12 tiếng.");

        // [FIX #2] Chỉ cập nhật status — KHÔNG tự trừ current_registered.
        // Trigger fn_sync_registration_count trong DB sẽ tự giải phóng slot.
        reg.Status = RegistrationStatus.Cancelled;
        _uow.Registrations.Update(reg);
        await _uow.SaveChangesAsync();

        return new ApiResponse<bool>(true, "Hủy đăng ký thành công.", true);
    }

    public async Task<ApiResponse<PagedResponse<RegistrationResponse>>> GetHistoryAsync(
        int studentUserId, int page, int size)
    {
        var student = await _uow.Students.GetByUserIdAsync(studentUserId);
        if (student is null)
            return new ApiResponse<PagedResponse<RegistrationResponse>>(false, "Không tìm thấy sinh viên.");

        var all = (await _uow.Registrations.GetByStudentIdAsync(student.StudentId)).ToList();
        var paged = all.Skip((page - 1) * size).Take(size).Select(MapRegistration);
        return new ApiResponse<PagedResponse<RegistrationResponse>>(true, "OK",
            new PagedResponse<RegistrationResponse>(paged, all.Count, page, size));
    }

    public async Task<ApiResponse<PagedResponse<RegistrationResponse>>> GetEventRegistrationsAsync(
        int eventId, int organizerUserId)
    {
        // Xác minh Organizer sở hữu sự kiện này
        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev is null)
            return new ApiResponse<PagedResponse<RegistrationResponse>>(false, "Sự kiện không tồn tại.");

        var org = await _uow.Organizers.GetByUserIdAsync(organizerUserId);
        if (org is null || ev.OrganizerId != org.OrganizerId)
            return new ApiResponse<PagedResponse<RegistrationResponse>>(false,
                "Bạn không có quyền xem danh sách này.");

        var regs = (await _uow.Registrations.GetByEventIdAsync(eventId)).ToList();
        return new ApiResponse<PagedResponse<RegistrationResponse>>(true, "OK",
            new PagedResponse<RegistrationResponse>(regs.Select(MapRegistration), regs.Count, 1, regs.Count));
    }

    /// <summary>
    /// [BỔ SUNG #6] Lấy lại QR Ticket.
    /// Kiểm tra: đúng chủ sở hữu + QR chưa hết hạn.
    /// </summary>
    public async Task<ApiResponse<RegistrationResponse>> GetQrTicketAsync(
        int registrationId, int studentUserId)
    {
        var student = await _uow.Students.GetByUserIdAsync(studentUserId);
        if (student is null)
            return new ApiResponse<RegistrationResponse>(false, "Không tìm thấy sinh viên.");

        var reg = await _uow.Registrations.GetWithDetailsAsync(registrationId);
        if (reg is null)
            return new ApiResponse<RegistrationResponse>(false, "Không tìm thấy đăng ký.");

        // Kiểm tra ownership
        if (reg.StudentId != student.StudentId)
            return new ApiResponse<RegistrationResponse>(false, "Bạn không có quyền xem vé này.");

        if (reg.Status != RegistrationStatus.Confirmed)
            return new ApiResponse<RegistrationResponse>(false, "Vé không ở trạng thái hợp lệ để lấy QR.");

        // Kiểm tra QR còn hạn
        if (reg.QrExpiresAt.HasValue && reg.QrExpiresAt.Value < DateTime.UtcNow)
            return new ApiResponse<RegistrationResponse>(false, "QR Code đã hết hạn. Liên hệ Ban tổ chức.");

        return new ApiResponse<RegistrationResponse>(true, "OK", MapRegistration(reg));
    }

    // ── Mapper ────────────────────────────────────────────────────────────────
    private static RegistrationResponse MapRegistration(Registration r) => new(
        r.RegistrationId,
        r.EventId,
        r.Event?.Title ?? "",
        r.Event?.StartTime ?? default,
        r.Event?.Location ?? "",
        r.Status,
        r.RegisteredAt,
        r.QrToken,
        r.QrExpiresAt,
        r.CheckIn is null ? null : new CheckInSummaryResponse(
            r.CheckIn.CheckinId, r.CheckIn.CheckinTime,
            r.CheckIn.Method, r.CheckIn.ConfidenceScore, r.CheckIn.IsValid)
    );
}
