namespace FPTEventHub.Domain.Enums;

public enum UserRole
{
    Student,
    Organizer,
    Admin
}

public enum CampusType
{
    HN,
    HCM,
    DN,
    CT
}

/// <summary>
/// Vòng đời sự kiện. QUAN TRỌNG: 'Rejected' được thêm vào để Admin từ chối.
/// Tương ứng với ALTER TYPE event_status ADD VALUE 'rejected' trong DB script.
/// </summary>
public enum EventStatus
{
    Draft,
    Pending,
    Approved,
    Rejected,   // [FIX #1] Thêm mới — Admin từ chối sự kiện
    Ongoing,
    Completed,
    Cancelled
}

public enum CheckinMethod
{
    Face,
    Qr,
    Card,
    Manual
}

public enum RegistrationStatus
{
    Pending,
    Confirmed,
    Cancelled,
    Attended
}

public enum CheckinMethodLog
{
    FaceRecognition,
    QrScan,
    CardScan,
    Manual
}

public enum NotificationType
{
    RegistrationConfirm,
    EventReminder,
    EventUpdate,
    EventCancel,
    System
}
