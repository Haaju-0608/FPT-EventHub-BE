using FPTEventHub.Domain.Entities;
using FPTEventHub.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FPTEventHub.Repository;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Organizer> Organizers => Set<Organizer>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Registration> Registrations => Set<Registration>();
    public DbSet<CheckIn> CheckIns => Set<CheckIn>();
    public DbSet<FaceProfile> FaceProfiles => Set<FaceProfile>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<RefreshToken> RefreshTokens { get; set; }

    protected override void OnModelCreating(ModelBuilder mb)
    {

        mb.HasPostgresExtension("vector");

        base.OnModelCreating(mb);

        // ── Users ────────────────────────────────────────────────────────────
        mb.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.UserId);
            e.Property(x => x.UserId).HasColumnName("user_id").UseIdentityAlwaysColumn();
            e.Property(x => x.Email).HasColumnName("email").HasMaxLength(255).IsRequired();
            e.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(255).IsRequired();
            e.Property(x => x.FullName).HasColumnName("full_name").HasMaxLength(100).IsRequired();
            e.Property(x => x.AvatarUrl).HasColumnName("avatar_url").HasMaxLength(500);
            e.Property(x => x.Role).HasColumnName("role")
                .HasConversion(new EnumToStringConverter<UserRole>()).IsRequired();
            e.Property(x => x.IsActive).HasColumnName("is_active").HasDefaultValue(true);
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasIndex(x => x.Email).IsUnique();
        });

        // ── Students ─────────────────────────────────────────────────────────
        mb.Entity<Student>(e =>
        {
            e.ToTable("students");
            e.HasKey(x => x.StudentId);
            e.Property(x => x.StudentId).HasColumnName("student_id").UseIdentityAlwaysColumn();
            e.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            e.Property(x => x.StudentCode).HasColumnName("student_code").HasMaxLength(20).IsRequired();
            e.Property(x => x.ClassName).HasColumnName("class_name").HasMaxLength(50).IsRequired();
            e.Property(x => x.Major).HasColumnName("major").HasMaxLength(100).IsRequired();
            e.Property(x => x.Campus).HasColumnName("campus")
                .HasConversion(new EnumToStringConverter<CampusType>()).IsRequired();
            e.Property(x => x.IsBlacklisted).HasColumnName("is_blacklisted").HasDefaultValue(false);
            e.Property(x => x.BlacklistReason).HasColumnName("blacklist_reason");
            e.Property(x => x.BlacklistedAt).HasColumnName("blacklisted_at");
            e.HasIndex(x => x.StudentCode).IsUnique();
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne(x => x.User).WithOne(x => x.Student)
                .HasForeignKey<Student>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // ── Organizers ───────────────────────────────────────────────────────
        mb.Entity<Organizer>(e =>
        {
            e.ToTable("organizers");
            e.HasKey(x => x.OrganizerId);
            e.Property(x => x.OrganizerId).HasColumnName("organizer_id").UseIdentityAlwaysColumn();
            e.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            e.Property(x => x.OrganizationName).HasColumnName("organization_name").HasMaxLength(200).IsRequired();
            e.Property(x => x.ContactPhone).HasColumnName("contact_phone").HasMaxLength(20);
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.IsVerified).HasColumnName("is_verified").HasDefaultValue(false);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne(x => x.User).WithOne(x => x.Organizer)
                .HasForeignKey<Organizer>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // ── Events ───────────────────────────────────────────────────────────
        mb.Entity<Event>(e =>
        {
            e.ToTable("events");
            e.HasKey(x => x.EventId);
            e.Property(x => x.EventId).HasColumnName("event_id").UseIdentityAlwaysColumn();
            e.Property(x => x.OrganizerId).HasColumnName("organizer_id").IsRequired();
            e.Property(x => x.Title).HasColumnName("title").HasMaxLength(300).IsRequired();
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.Category).HasColumnName("category").HasMaxLength(100).IsRequired();
            e.Property(x => x.Location).HasColumnName("location").HasMaxLength(300).IsRequired();
            e.Property(x => x.StartTime).HasColumnName("start_time").IsRequired();
            e.Property(x => x.EndTime).HasColumnName("end_time").IsRequired();
            e.Property(x => x.MaxCapacity).HasColumnName("max_capacity").IsRequired();
            e.Property(x => x.CurrentRegistered).HasColumnName("current_registered").HasDefaultValue(0);
            e.Property(x => x.BannerUrl).HasColumnName("banner_url").HasMaxLength(500);
            e.Property(x => x.Status).HasColumnName("status")
                .HasConversion(new EnumToStringConverter<EventStatus>())
                .HasDefaultValue(EventStatus.Draft);
            e.Property(x => x.CheckinMethod).HasColumnName("checkin_method")
                .HasConversion(new EnumToStringConverter<CheckinMethod>())
                .HasDefaultValue(CheckinMethod.Qr);
            e.Property(x => x.RejectionReason).HasColumnName("rejection_reason");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.Organizer).WithMany(x => x.Events)
                .HasForeignKey(x => x.OrganizerId).OnDelete(DeleteBehavior.Restrict);
        });

        // ── Registrations ────────────────────────────────────────────────────
        mb.Entity<Registration>(e =>
        {
            e.ToTable("registrations");
            e.HasKey(x => x.RegistrationId);
            e.Property(x => x.RegistrationId).HasColumnName("registration_id").UseIdentityAlwaysColumn();
            e.Property(x => x.StudentId).HasColumnName("student_id").IsRequired();
            e.Property(x => x.EventId).HasColumnName("event_id").IsRequired();
            e.Property(x => x.RegisteredAt).HasColumnName("registered_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.Status).HasColumnName("status")
                .HasConversion(new EnumToStringConverter<RegistrationStatus>())
                .HasDefaultValue(RegistrationStatus.Pending);
            e.Property(x => x.QrToken).HasColumnName("qr_token").HasMaxLength(500);
            e.Property(x => x.QrExpiresAt).HasColumnName("qr_expires_at");
            e.HasIndex(x => new { x.StudentId, x.EventId }).IsUnique();
            e.HasIndex(x => x.QrToken).IsUnique();
            e.HasOne(x => x.Student).WithMany(x => x.Registrations)
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Event).WithMany(x => x.Registrations)
                .HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
        });

        // ── CheckIns ─────────────────────────────────────────────────────────
        mb.Entity<CheckIn>(e =>
        {
            e.ToTable("checkins");
            e.HasKey(x => x.CheckinId);
            e.Property(x => x.CheckinId).HasColumnName("checkin_id").UseIdentityAlwaysColumn();
            e.Property(x => x.RegistrationId).HasColumnName("registration_id").IsRequired();
            e.Property(x => x.CheckinTime).HasColumnName("checkin_time").HasDefaultValueSql("NOW()");
            e.Property(x => x.Method).HasColumnName("method")
                .HasConversion(new EnumToStringConverter<CheckinMethodLog>()).IsRequired();
            e.Property(x => x.ConfidenceScore).HasColumnName("confidence_score");
            e.Property(x => x.DeviceId).HasColumnName("device_id").HasMaxLength(100);
            e.Property(x => x.IsValid).HasColumnName("is_valid").HasDefaultValue(true);
            e.Property(x => x.Note).HasColumnName("note");
            e.Property(x => x.VerifiedBy).HasColumnName("verified_by");
            e.HasIndex(x => x.RegistrationId).IsUnique();
            e.HasOne(x => x.Registration).WithOne(x => x.CheckIn)
                .HasForeignKey<CheckIn>(x => x.RegistrationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Verifier).WithMany()
                .HasForeignKey(x => x.VerifiedBy).OnDelete(DeleteBehavior.SetNull);
        });

        // ── FaceProfiles ─────────────────────────────────────────────────────
        mb.Entity<FaceProfile>(e =>
        {
            e.ToTable("face_profiles");
            e.HasKey(x => x.ProfileId);
            e.Property(x => x.ProfileId).HasColumnName("profile_id").UseIdentityAlwaysColumn();
            e.Property(x => x.StudentId).HasColumnName("student_id").IsRequired();
            // FaceVector lưu dạng float[] → serialize thành JSON column (Pgvector dùng HasColumnType)
            e.Property(x => x.FaceVector).HasColumnName("face_vector")
        .HasColumnType("vector(128)")
        .HasConversion(
            v => new Pgvector.Vector(v),      // Khi lưu vào DB: ép từ float[] thành Pgvector.Vector
            v => v.ToArray()                  // Khi đọc từ DB ra: ép từ Pgvector.Vector về float[]
        )
        .IsRequired();
            e.Property(x => x.FaceImageUrl).HasColumnName("face_image_url").HasMaxLength(500).IsRequired();
            e.Property(x => x.ModelVersion).HasColumnName("model_version").HasMaxLength(50).IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()");
            e.HasIndex(x => x.StudentId).IsUnique();
            e.HasOne(x => x.Student).WithOne(x => x.FaceProfile)
                .HasForeignKey<FaceProfile>(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
        });

        // ── Feedbacks ────────────────────────────────────────────────────────
        mb.Entity<Feedback>(e =>
        {
            e.ToTable("feedbacks");
            e.HasKey(x => x.FeedbackId);
            e.Property(x => x.FeedbackId).HasColumnName("feedback_id").UseIdentityAlwaysColumn();
            e.Property(x => x.StudentId).HasColumnName("student_id").IsRequired();
            e.Property(x => x.EventId).HasColumnName("event_id").IsRequired();
            e.Property(x => x.Rating).HasColumnName("rating").IsRequired();
            e.Property(x => x.Comment).HasColumnName("comment");
            e.Property(x => x.SubmittedAt).HasColumnName("submitted_at").HasDefaultValueSql("NOW()");
            e.HasIndex(x => new { x.StudentId, x.EventId }).IsUnique();
            e.HasOne(x => x.Student).WithMany(x => x.Feedbacks)
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Event).WithMany(x => x.Feedbacks)
                .HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
        });

        // ── Notifications ────────────────────────────────────────────────────
        mb.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasKey(x => x.NotificationId);
            e.Property(x => x.NotificationId).HasColumnName("notification_id").UseIdentityAlwaysColumn();
            e.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            e.Property(x => x.EventId).HasColumnName("event_id");
            e.Property(x => x.Type).HasColumnName("type")
                .HasConversion(new EnumToStringConverter<NotificationType>()).IsRequired();
            e.Property(x => x.Title).HasColumnName("title").HasMaxLength(300).IsRequired();
            e.Property(x => x.Body).HasColumnName("body").IsRequired();
            e.Property(x => x.IsRead).HasColumnName("is_read").HasDefaultValue(false);
            e.Property(x => x.SentAt).HasColumnName("sent_at").HasDefaultValueSql("NOW()");
            e.HasOne(x => x.User).WithMany(x => x.Notifications)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Event).WithMany(x => x.Notifications)
                .HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.SetNull);
        });
    }
}
