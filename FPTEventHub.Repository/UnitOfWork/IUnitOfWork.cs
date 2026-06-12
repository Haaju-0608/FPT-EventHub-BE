using FPTEventHub.Repository.Interfaces;

namespace FPTEventHub.Repository.UnitOfWork;

/// <summary>
/// Unit of Work: gom tất cả repositories lại, đảm bảo 1 transaction cho toàn bộ thao tác.
/// </summary>
public interface IUnitOfWork : IDisposable
{
    IUserRepository Users { get; }
    IStudentRepository Students { get; }
    IOrganizerRepository Organizers { get; }
    IEventRepository Events { get; }
    IRegistrationRepository Registrations { get; }
    ICheckInRepository CheckIns { get; }
    IFaceProfileRepository FaceProfiles { get; }
    IFeedbackRepository Feedbacks { get; }
    INotificationRepository Notifications { get; }
    IRefreshTokenRepository RefreshTokens { get; } // 👈 THÊM DÒNG NÀY

    Task<int> SaveChangesAsync();
    Task BeginTransactionAsync();
    Task CommitAsync();
    Task RollbackAsync();
}