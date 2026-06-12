using FPTEventHub.Repository.Implementations;
using FPTEventHub.Repository.Interfaces;
using Microsoft.EntityFrameworkCore.Storage;

namespace FPTEventHub.Repository.UnitOfWork;

public class UnitOfWork : IUnitOfWork
{
    private readonly AppDbContext _ctx;
    private IDbContextTransaction? _transaction;

    // Lazy init — chỉ tạo khi cần dùng
    private IUserRepository? _users;
    private IStudentRepository? _students;
    private IOrganizerRepository? _organizers;
    private IEventRepository? _events;
    private IRegistrationRepository? _registrations;
    private ICheckInRepository? _checkIns;
    private IFaceProfileRepository? _faceProfiles;
    private IFeedbackRepository? _feedbacks;
    private INotificationRepository? _notifications;

    private IRefreshTokenRepository? _refreshTokens; // 👈 THÊM BACKING FIELD NÀY

    public UnitOfWork(AppDbContext ctx) => _ctx = ctx;

    public IUserRepository Users => _users ??= new UserRepository(_ctx);
    public IStudentRepository Students => _students ??= new StudentRepository(_ctx);
    public IOrganizerRepository Organizers => _organizers ??= new OrganizerRepository(_ctx);
    public IEventRepository Events => _events ??= new EventRepository(_ctx);
    public IRegistrationRepository Registrations => _registrations ??= new RegistrationRepository(_ctx);
    public ICheckInRepository CheckIns => _checkIns ??= new CheckInRepository(_ctx);
    public IFaceProfileRepository FaceProfiles => _faceProfiles ??= new FaceProfileRepository(_ctx);
    public IFeedbackRepository Feedbacks => _feedbacks ??= new FeedbackRepository(_ctx);
    public INotificationRepository Notifications => _notifications ??= new NotificationRepository(_ctx);
    public IRefreshTokenRepository RefreshTokens => _refreshTokens ??= new RefreshTokenRepository(_ctx); // 👈 THÊM PROPERTY NÀY

    public async Task<int> SaveChangesAsync() => await _ctx.SaveChangesAsync();

    public async Task BeginTransactionAsync()
        => _transaction = await _ctx.Database.BeginTransactionAsync();

    public async Task CommitAsync()
    {
        if (_transaction is null) throw new InvalidOperationException("No active transaction.");
        await _ctx.SaveChangesAsync();
        await _transaction.CommitAsync();
        await _transaction.DisposeAsync();
        _transaction = null;
    }

    public async Task RollbackAsync()
    {
        if (_transaction is null) return;
        await _transaction.RollbackAsync();
        await _transaction.DisposeAsync();
        _transaction = null;
    }

    public void Dispose()
    {
        _transaction?.Dispose();
        _ctx.Dispose();
    }
}