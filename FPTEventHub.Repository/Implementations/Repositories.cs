using System.Linq.Expressions;
using FPTEventHub.Domain.Entities;
using FPTEventHub.Domain.Enums;
using FPTEventHub.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FPTEventHub.Repository.Implementations;

// ─── Generic ─────────────────────────────────────────────────────────────────
public class GenericRepository<T> : IGenericRepository<T> where T : class
{
    protected readonly AppDbContext _ctx;
    protected readonly DbSet<T> _set;

    public GenericRepository(AppDbContext ctx)
    {
        _ctx = ctx;
        _set = ctx.Set<T>();
    }

    public async Task<T?> GetByIdAsync(int id) => await _set.FindAsync(id);
    public async Task<IEnumerable<T>> GetAllAsync() => await _set.ToListAsync();
    public async Task<IEnumerable<T>> FindAsync(Expression<Func<T, bool>> p)
        => await _set.Where(p).ToListAsync();
    public async Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> p)
        => await _set.FirstOrDefaultAsync(p);
    public async Task AddAsync(T entity) => await _set.AddAsync(entity);
    public void Update(T entity) => _set.Update(entity);
    public void Remove(T entity) => _set.Remove(entity);
}

// ─── User ─────────────────────────────────────────────────────────────────────
public class UserRepository : GenericRepository<User>, IUserRepository
{
    public UserRepository(AppDbContext ctx) : base(ctx) { }

    public async Task<User?> GetByEmailAsync(string email)
        => await _set.FirstOrDefaultAsync(u => u.Email == email);

    public async Task<User?> GetWithStudentAsync(int userId)
        => await _set.Include(u => u.Student).FirstOrDefaultAsync(u => u.UserId == userId);

    public async Task<User?> GetWithOrganizerAsync(int userId)
        => await _set.Include(u => u.Organizer).FirstOrDefaultAsync(u => u.UserId == userId);
}

// ─── Student ──────────────────────────────────────────────────────────────────
public class StudentRepository : GenericRepository<Student>, IStudentRepository
{
    public StudentRepository(AppDbContext ctx) : base(ctx) { }

    public async Task<Student?> GetByUserIdAsync(int userId)
        => await _set.Include(s => s.User).FirstOrDefaultAsync(s => s.UserId == userId);

    public async Task<Student?> GetByStudentCodeAsync(string code)
        => await _set.Include(s => s.User).FirstOrDefaultAsync(s => s.StudentCode == code);

    public async Task<Student?> GetWithFaceProfileAsync(int studentId)
        => await _set.Include(s => s.FaceProfile).FirstOrDefaultAsync(s => s.StudentId == studentId);
}

// ─── Organizer ────────────────────────────────────────────────────────────────
public class OrganizerRepository : GenericRepository<Organizer>, IOrganizerRepository
{
    public OrganizerRepository(AppDbContext ctx) : base(ctx) { }

    public async Task<Organizer?> GetByUserIdAsync(int userId)
        => await _set.Include(o => o.User).FirstOrDefaultAsync(o => o.UserId == userId);
}

// ─── Event ────────────────────────────────────────────────────────────────────
public class EventRepository : GenericRepository<Event>, IEventRepository
{
    public EventRepository(AppDbContext ctx) : base(ctx) { }

    public async Task<(IEnumerable<Event> Items, int Total)> GetByOrganizerAsync(
     int organizerId, int page, int size, EventStatus? status)
    {
        // 1. Tạo query lọc theo đúng Ban tổ chức
        var query = _ctx.Events.Where(e => e.OrganizerId == organizerId);

        // 2. Nếu có lọc theo trạng thái (Pending, Approved,...) thì lọc tiếp
        if (status.HasValue)
        {
            query = query.Where(e => e.Status == status.Value);
        }

        // 3. Đếm tổng số dòng thỏa mãn điều kiện
        var total = await query.CountAsync();

        // 4. Phân trang và lấy dữ liệu thực tế ra
        var items = await query.OrderByDescending(e => e.StartTime) // Hoặc e.CreatedAt tùy DB của bồ
                               .Skip((page - 1) * size)
                               .Take(size)
                               .ToListAsync();

        // 5. Trả về đúng kiểu Tuple chuẩn kiến trúc dự án
        return (items, total);
    }

    public async Task<(IEnumerable<Event> Items, int Total)> GetPagedAsync(
        int page, int size, string? category, CampusType? campus,
        string? keyword, EventStatus? status)
    {
        var q = _set.Include(e => e.Organizer).ThenInclude(o => o.User).AsQueryable();

        if (!string.IsNullOrWhiteSpace(category))
            q = q.Where(e => e.Category == category);

        if (!string.IsNullOrWhiteSpace(keyword))
            q = q.Where(e => e.Title.Contains(keyword) || e.Description!.Contains(keyword));

        if (status.HasValue)
            q = q.Where(e => e.Status == status.Value);
        else
            q = q.Where(e => e.Status == EventStatus.Approved || e.Status == EventStatus.Ongoing);

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(e => e.StartTime)
                           .Skip((page - 1) * size).Take(size)
                           .ToListAsync();
        return (items, total);
    }

    public async Task<bool> HasLocationConflictAsync(
        string location, DateTime start, DateTime end, int? excludeEventId = null)
    {
        var q = _set.Where(e =>
            e.Location == location &&
            e.Status == EventStatus.Approved &&
            e.StartTime < end &&
            e.EndTime > start);

        if (excludeEventId.HasValue)
            q = q.Where(e => e.EventId != excludeEventId.Value);

        return await q.AnyAsync();
    }
}

// ─── Registration ─────────────────────────────────────────────────────────────
public class RegistrationRepository : GenericRepository<Registration>, IRegistrationRepository
{
    public RegistrationRepository(AppDbContext ctx) : base(ctx) { }

    public async Task<Registration?> GetByStudentAndEventAsync(int studentId, int eventId)
        => await _set.FirstOrDefaultAsync(r => r.StudentId == studentId && r.EventId == eventId);

    public async Task<Registration?> GetByQrTokenAsync(string qrToken)
        => await _set.Include(r => r.Student).ThenInclude(s => s.User)
                     .Include(r => r.Event)
                     .FirstOrDefaultAsync(r => r.QrToken == qrToken);

    public async Task<Registration?> GetWithDetailsAsync(int id)
        => await _set.Include(r => r.Student).ThenInclude(s => s.User)
                     .Include(r => r.Event)
                     .Include(r => r.CheckIn)
                     .FirstOrDefaultAsync(r => r.RegistrationId == id);

    public async Task<IEnumerable<Registration>> GetByEventIdAsync(int eventId)
        => await _set.Include(r => r.Student).ThenInclude(s => s.User)
                     .Include(r => r.CheckIn)
                     .Where(r => r.EventId == eventId)
                     .OrderByDescending(r => r.RegisteredAt)
                     .ToListAsync();

    public async Task<IEnumerable<Registration>> GetByStudentIdAsync(int studentId)
        => await _set.Include(r => r.Event)
                     .Include(r => r.CheckIn)
                     .Where(r => r.StudentId == studentId)
                     .OrderByDescending(r => r.RegisteredAt)
                     .ToListAsync();
}

// ─── CheckIn ──────────────────────────────────────────────────────────────────
public class CheckInRepository : GenericRepository<CheckIn>, ICheckInRepository
{
    public CheckInRepository(AppDbContext ctx) : base(ctx) { }

    public async Task<CheckIn?> GetByRegistrationIdAsync(int regId)
        => await _set.Include(c => c.Verifier)
                     .FirstOrDefaultAsync(c => c.RegistrationId == regId);
}

// ─── FaceProfile ──────────────────────────────────────────────────────────────
public class FaceProfileRepository : GenericRepository<FaceProfile>, IFaceProfileRepository
{
    public FaceProfileRepository(AppDbContext ctx) : base(ctx) { }

    public async Task<FaceProfile?> GetByStudentIdAsync(int studentId)
        => await _set.FirstOrDefaultAsync(f => f.StudentId == studentId);

    /// <summary>
    /// Tìm face match gần nhất trong số sinh viên đã đăng ký sự kiện (eventId).
    /// Dùng raw SQL với pgvector cosine distance operator '&lt;=>'.
    /// Chỉ tìm trong pool đã đăng ký để tránh nhầm người ngoài.
    /// </summary>
    public async Task<IEnumerable<(int StudentId, float Distance)>> FindTopMatchesAsync(
        float[] queryVector, int eventId, int topN = 5)
    {
        // Chuyển float[] → string định dạng pgvector: '[0.1,0.2,...]'
        var vectorStr = "[" + string.Join(",", queryVector.Select(v => v.ToString("F6"))) + "]";

        var sql = $"""
            SELECT fp.student_id, (fp.face_vector <=> '{vectorStr}'::vector) AS distance
            FROM face_profiles fp
            INNER JOIN students s ON fp.student_id = s.student_id
            INNER JOIN registrations r ON s.student_id = r.student_id
            WHERE r.event_id = {eventId}
              AND r.status = 'confirmed'
            ORDER BY distance ASC
            LIMIT {topN}
            """;

        var results = new List<(int, float)>();
        await using var cmd = _ctx.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = sql;

        if (cmd.Connection!.State != System.Data.ConnectionState.Open)
            await cmd.Connection.OpenAsync();

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            results.Add((reader.GetInt32(0), (float)reader.GetDouble(1)));

        return results;
    }
}

// ─── Feedback ─────────────────────────────────────────────────────────────────
public class FeedbackRepository : GenericRepository<Feedback>, IFeedbackRepository
{
    public FeedbackRepository(AppDbContext ctx) : base(ctx) { }

    public async Task<bool> ExistsAsync(int studentId, int eventId)
        => await _set.AnyAsync(f => f.StudentId == studentId && f.EventId == eventId);
}

// ─── Notification ─────────────────────────────────────────────────────────────
public class NotificationRepository : GenericRepository<Notification>, INotificationRepository
{
    public NotificationRepository(AppDbContext ctx) : base(ctx) { }

    public async Task<IEnumerable<Notification>> GetByUserIdAsync(int userId, bool unreadOnly = false)
    {
        var q = _set.Where(n => n.UserId == userId);
        if (unreadOnly) q = q.Where(n => !n.IsRead);
        return await q.OrderByDescending(n => n.SentAt).ToListAsync();
    }

    public async Task MarkAllReadAsync(int userId)
        => await _set.Where(n => n.UserId == userId && !n.IsRead)
                     .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
}
