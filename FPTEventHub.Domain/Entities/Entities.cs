using FPTEventHub.Domain.Enums;

namespace FPTEventHub.Domain.Entities;

public class User
{
    public int UserId { get; set; }
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public string FullName { get; set; } = null!;
    public string? AvatarUrl { get; set; }
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public Student? Student { get; set; }
    public Organizer? Organizer { get; set; }
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
}

public class Student
{
    public int StudentId { get; set; }
    public int UserId { get; set; }
    public string StudentCode { get; set; } = null!;
    public string ClassName { get; set; } = null!;
    public string Major { get; set; } = null!;
    public CampusType Campus { get; set; }

    // [FIX #2 - Blacklist]
    public bool IsBlacklisted { get; set; } = false;
    public string? BlacklistReason { get; set; }
    public DateTime? BlacklistedAt { get; set; }

    // Navigation
    public User User { get; set; } = null!;
    public FaceProfile? FaceProfile { get; set; }
    public ICollection<Registration> Registrations { get; set; } = new List<Registration>();
    public ICollection<Feedback> Feedbacks { get; set; } = new List<Feedback>();
}

public class Organizer
{
    public int OrganizerId { get; set; }
    public int UserId { get; set; }
    public string OrganizationName { get; set; } = null!;
    public string? ContactPhone { get; set; }
    public string? Description { get; set; }
    public bool IsVerified { get; set; } = false;

    // Navigation
    public User User { get; set; } = null!;
    public ICollection<Event> Events { get; set; } = new List<Event>();
}

public class Event
{
    public int EventId { get; set; }
    public int OrganizerId { get; set; }
    public string Title { get; set; } = null!;
    public string? Description { get; set; }
    public string Category { get; set; } = null!;
    public string Location { get; set; } = null!;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public int MaxCapacity { get; set; }
    public int CurrentRegistered { get; set; } = 0;
    public string? BannerUrl { get; set; }
    public EventStatus Status { get; set; } = EventStatus.Draft;
    public CheckinMethod CheckinMethod { get; set; } = CheckinMethod.Qr;
    public string? RejectionReason { get; set; } // [FIX #7] Lý do Admin từ chối
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public Organizer Organizer { get; set; } = null!;
    public ICollection<Registration> Registrations { get; set; } = new List<Registration>();
    public ICollection<Feedback> Feedbacks { get; set; } = new List<Feedback>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
}

public class Registration
{
    public int RegistrationId { get; set; }
    public int StudentId { get; set; }
    public int EventId { get; set; }
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
    public RegistrationStatus Status { get; set; } = RegistrationStatus.Pending;
    public string? QrToken { get; set; }
    public DateTime? QrExpiresAt { get; set; }

    // Navigation
    public Student Student { get; set; } = null!;
    public Event Event { get; set; } = null!;
    public CheckIn? CheckIn { get; set; }
}

public class CheckIn
{
    public int CheckinId { get; set; }
    public int RegistrationId { get; set; }
    public DateTime CheckinTime { get; set; } = DateTime.UtcNow;
    public CheckinMethodLog Method { get; set; }
    public float? ConfidenceScore { get; set; }
    public string? DeviceId { get; set; }
    public bool IsValid { get; set; } = true;
    public string? Note { get; set; }
    public int? VerifiedBy { get; set; } // [FIX v1.1] FK → users.user_id (manual override)

    // Navigation
    public Registration Registration { get; set; } = null!;
    public User? Verifier { get; set; }
}

public class FaceProfile
{
    public int ProfileId { get; set; }
    public int StudentId { get; set; }
    public float[] FaceVector { get; set; } = null!; // 512-dim, mapped to VECTOR(512) in DB
    public string FaceImageUrl { get; set; } = null!;
    public string ModelVersion { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public Student Student { get; set; } = null!;
}

public class Feedback
{
    public int FeedbackId { get; set; }
    public int StudentId { get; set; }
    public int EventId { get; set; }
    public short Rating { get; set; }
    public string? Comment { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public Student Student { get; set; } = null!;
    public Event Event { get; set; } = null!;
}

public class Notification
{
    public int NotificationId { get; set; }
    public int UserId { get; set; }
    public int? EventId { get; set; }
    public NotificationType Type { get; set; }
    public string Title { get; set; } = null!;
    public string Body { get; set; } = null!;
    public bool IsRead { get; set; } = false;
    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public User User { get; set; } = null!;
    public Event? Event { get; set; }
}
