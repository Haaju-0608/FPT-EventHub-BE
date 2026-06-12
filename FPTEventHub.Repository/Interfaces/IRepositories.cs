using System.Linq.Expressions;
using FPTEventHub.Domain.Entities;
using FPTEventHub.Domain.Enums;

namespace FPTEventHub.Repository.Interfaces;

// ─── Generic Base ────────────────────────────────────────────────────────────
public interface IGenericRepository<T> where T : class
{
    Task<T?> GetByIdAsync(int id);
    Task<IEnumerable<T>> GetAllAsync();
    Task<IEnumerable<T>> FindAsync(Expression<Func<T, bool>> predicate);
    Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate);
    Task AddAsync(T entity);
    void Update(T entity);
    void Remove(T entity);
}

// ─── User ────────────────────────────────────────────────────────────────────
public interface IUserRepository : IGenericRepository<User>
{
    Task<User?> GetByEmailAsync(string email);
    Task<User?> GetWithStudentAsync(int userId);
    Task<User?> GetWithOrganizerAsync(int userId);
}

// ─── Student ─────────────────────────────────────────────────────────────────
public interface IStudentRepository : IGenericRepository<Student>
{
    Task<Student?> GetByUserIdAsync(int userId);
    Task<Student?> GetByStudentCodeAsync(string code);
    Task<Student?> GetWithFaceProfileAsync(int studentId);
}

// ─── Organizer ───────────────────────────────────────────────────────────────
public interface IOrganizerRepository : IGenericRepository<Organizer>
{
    Task<Organizer?> GetByUserIdAsync(int userId);
}

// ─── Event ───────────────────────────────────────────────────────────────────
public interface IEventRepository : IGenericRepository<Event>
{
    Task<(IEnumerable<Event> Items, int Total)> GetPagedAsync(
        int page, int size,
        string? category, CampusType? campus,
        string? keyword, EventStatus? status);

    /// <summary>
    /// Kiểm tra trùng lịch: địa điểm đã có sự kiện approved trong khung giờ chưa?
    /// </summary>
    Task<bool> HasLocationConflictAsync(
        string location, DateTime start, DateTime end, int? excludeEventId = null);

    Task<(IEnumerable<Event> Items, int Total)> GetByOrganizerAsync(
        int organizerId, int page, int size, EventStatus? status);
}

// ─── Registration ─────────────────────────────────────────────────────────────
public interface IRegistrationRepository : IGenericRepository<Registration>
{
    Task<Registration?> GetByStudentAndEventAsync(int studentId, int eventId);
    Task<Registration?> GetByQrTokenAsync(string qrToken);
    Task<Registration?> GetWithDetailsAsync(int registrationId);
    Task<IEnumerable<Registration>> GetByEventIdAsync(int eventId);
    Task<IEnumerable<Registration>> GetByStudentIdAsync(int studentId);
}

// ─── CheckIn ─────────────────────────────────────────────────────────────────
public interface ICheckInRepository : IGenericRepository<CheckIn>
{
    Task<CheckIn?> GetByRegistrationIdAsync(int registrationId);
}

// ─── FaceProfile ─────────────────────────────────────────────────────────────
public interface IFaceProfileRepository : IGenericRepository<FaceProfile>
{
    Task<FaceProfile?> GetByStudentIdAsync(int studentId);

    /// <summary>
    /// Tìm top-N sinh viên có face vector gần nhất (Cosine similarity).
    /// Dùng raw SQL với pgvector operator '&lt;=>'.
    /// </summary>
    Task<IEnumerable<(int StudentId, float Distance)>> FindTopMatchesAsync(
        float[] queryVector, int eventId, int topN = 5);
}

// ─── Feedback ────────────────────────────────────────────────────────────────
public interface IFeedbackRepository : IGenericRepository<Feedback>
{
    Task<bool> ExistsAsync(int studentId, int eventId);
}

// ─── Notification ────────────────────────────────────────────────────────────
public interface INotificationRepository : IGenericRepository<Notification>
{
    Task<IEnumerable<Notification>> GetByUserIdAsync(int userId, bool unreadOnly = false);
    Task MarkAllReadAsync(int userId);
}


