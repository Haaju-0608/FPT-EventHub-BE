using FPTEventHub.Domain.Entities;
using FPTEventHub.Domain.Enums;
using FPTEventHub.Repository.UnitOfWork;
using FPTEventHub.Service.DTOs.Request;
using FPTEventHub.Service.DTOs.Response;
using FPTEventHub.Service.Interfaces;
using Google.Apis.Auth;

namespace FPTEventHub.Service.Implementations;

// ─── AuthService ─────────────────────────────────────────────────────────────
public class AuthService : IAuthService
{
    protected readonly IUnitOfWork _uow;
    protected readonly IJwtService _jwt;
    protected readonly string _googleClientId;
    private readonly Microsoft.AspNetCore.Hosting.IWebHostEnvironment _env;

    public AuthService(IUnitOfWork uow, IJwtService jwt, string googleClientId, Microsoft.AspNetCore.Hosting.IWebHostEnvironment env)
    {
        _uow = uow;
        _jwt = jwt;
        _googleClientId = googleClientId;
        _env = env;
    }

    /// <summary>
    /// [FIX #3] Find-or-Create flow:
    /// 1. Verify Google ID Token
    /// 2. Kiểm tra domain @fpt.edu.vn / @fe.edu.vn
    /// 3. Tìm user trong DB
    ///    - Tìm thấy  → trả JWT
    ///    - Không thấy → INSERT user + student/organizer → trả JWT
    /// </summary>
    public async Task<ApiResponse<AuthResponse>> GoogleSsoAsync(GoogleSsoRequest request)
    {
        // Bước 1: Verify Google token
        GoogleJsonWebSignature.Payload payload;
        try
        {
            payload = await GoogleJsonWebSignature.ValidateAsync(
                request.IdToken,
                new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = new[] { _googleClientId }
                });
        }
        catch
        {
            return new ApiResponse<AuthResponse>(false, "Google token không hợp lệ.");
        }

        var email = payload.Email.ToLower();

        // Bước 2: Kiểm tra domain
        var role = email switch
        {
            _ when email.EndsWith("@fpt.edu.vn") => UserRole.Student,
            _ when email.EndsWith("@fe.edu.vn") => UserRole.Organizer,
            _ => (UserRole?)null
        };

        if (role is null)
            return new ApiResponse<AuthResponse>(false,
                "Chỉ chấp nhận email @fpt.edu.vn (sinh viên) hoặc @fe.edu.vn (giảng viên/BTC).");

        // Bước 3: Find-or-Create
        var user = await _uow.Users.GetByEmailAsync(email);

        if (user is null)
        {
            // Lần đầu đăng nhập → tạo mới
            await _uow.BeginTransactionAsync();
            try
            {
                user = new User
                {
                    Email = email,
                    PasswordHash = string.Empty, // Google SSO không cần password
                    FullName = payload.Name ?? email,
                    AvatarUrl = payload.Picture,
                    Role = role.Value,
                    IsActive = true,
                };
                await _uow.Users.AddAsync(user);
                await _uow.SaveChangesAsync(); // Flush để có user.UserId

                if (role == UserRole.Student)
                {
                    await _uow.Students.AddAsync(new Student
                    {
                        UserId = user.UserId,
                        StudentCode = email.Split('@')[0].ToUpper(),
                        ClassName = "Chưa cập nhật",
                        Major = "Chưa cập nhật",
                        Campus = CampusType.HCM,
                    });
                }
                else
                {
                    await _uow.Organizers.AddAsync(new Organizer
                    {
                        UserId = user.UserId,
                        OrganizationName = payload.Name ?? "Chưa cập nhật",
                        IsVerified = false,
                    });
                }

                await _uow.CommitAsync();
            }
            catch
            {
                await _uow.RollbackAsync();
                return new ApiResponse<AuthResponse>(false, "Không thể tạo tài khoản. Vui lòng thử lại.");
            }
        }

        if (!user.IsActive)
            return new ApiResponse<AuthResponse>(false, "Tài khoản đã bị khóa.");

        // Bước 4: Cấp JWT
        var token = _jwt.GenerateToken(user.UserId, user.Email, user.Role, out _);

        var profile = await BuildProfileAsync(user.UserId);
        return new ApiResponse<AuthResponse>(true, "Đăng nhập thành công.",
            new AuthResponse(token, "Bearer", 3600, profile!));
    }

    public async Task<ApiResponse<bool>> LogoutAsync(int userId, string jti)
    {
        _jwt.RevokeToken(jti);
        return new ApiResponse<bool>(true, "Đăng xuất thành công.", true);
    }

    private async Task<UserProfileResponse?> BuildProfileAsync(int userId)
    {
        var user = await _uow.Users.GetWithStudentAsync(userId)
                   ?? await _uow.Users.GetWithOrganizerAsync(userId);
        if (user is null) return null;

        return new UserProfileResponse(
            user.UserId, user.Email, user.FullName, user.AvatarUrl, user.Role, user.IsActive,
            user.Student is null ? null : new StudentDetailResponse(
                user.Student.StudentId, user.Student.StudentCode,
                user.Student.ClassName, user.Student.Major,
                user.Student.Campus, user.Student.IsBlacklisted),
            user.Organizer is null ? null : new OrganizerDetailResponse(
                user.Organizer.OrganizerId, user.Organizer.OrganizationName,
                user.Organizer.ContactPhone, user.Organizer.IsVerified)
        );
    }
}

// ─── UserService ─────────────────────────────────────────────────────────────
public class UserService : IUserService
{
    private readonly IUnitOfWork _uow;
    // 🌟 FIX lỗi: "The name '_env' does not exist in the current context"
    private readonly Microsoft.AspNetCore.Hosting.IWebHostEnvironment _env;

    // Inject cả IUnitOfWork và IWebHostEnvironment vào constructor của UserService
    public UserService(IUnitOfWork uow, Microsoft.AspNetCore.Hosting.IWebHostEnvironment env)
    {
        _uow = uow;
        _env = env;
    }

    public async Task<ApiResponse<UserProfileResponse>> GetProfileAsync(int userId)
    {
        var user = await _uow.Users.GetWithStudentAsync(userId)
                   ?? await _uow.Users.GetWithOrganizerAsync(userId);
        if (user is null)
            return new ApiResponse<UserProfileResponse>(false, "Không tìm thấy người dùng.");

        return new ApiResponse<UserProfileResponse>(true, "OK", MapProfile(user));
    }

    public async Task<ApiResponse<UserProfileResponse>> UpdateProfileAsync(
        int userId, UpdateProfileRequest request)
    {
        var user = await _uow.Users.GetByIdAsync(userId);
        if (user is null)
            return new ApiResponse<UserProfileResponse>(false, "Không tìm thấy người dùng.");

        user.FullName = request.FullName;
        user.AvatarUrl = request.AvatarUrl;
        user.UpdatedAt = DateTime.UtcNow;
        _uow.Users.Update(user);

        // Nếu là Organizer thì cập nhật SĐT
        if (user.Role == UserRole.Organizer && request.ContactPhone is not null)
        {
            var org = await _uow.Organizers.GetByUserIdAsync(userId);
            if (org is not null) { org.ContactPhone = request.ContactPhone; _uow.Organizers.Update(org); }
        }

        await _uow.SaveChangesAsync();
        return await GetProfileAsync(userId);
    }

    public async Task<ApiResponse<PagedResponse<NotificationResponse>>> GetNotificationsAsync(
        int userId, bool unreadOnly = false)
    {
        var notifs = (await _uow.Notifications.GetByUserIdAsync(userId, unreadOnly)).ToList();
        var items = notifs.Select(n => new NotificationResponse(
            n.NotificationId, n.Type, n.Title, n.Body, n.IsRead, n.SentAt, n.EventId));
        return new ApiResponse<PagedResponse<NotificationResponse>>(true, "OK",
            new PagedResponse<NotificationResponse>(items, notifs.Count, 1, notifs.Count));
    }

    public async Task<ApiResponse<bool>> MarkNotificationsReadAsync(int userId)
    {
        await _uow.Notifications.MarkAllReadAsync(userId);
        return new ApiResponse<bool>(true, "Đã đánh dấu tất cả là đã đọc.", true);
    }

    private static UserProfileResponse MapProfile(User u) => new(
        u.UserId, u.Email, u.FullName, u.AvatarUrl, u.Role, u.IsActive,
        u.Student is null ? null : new StudentDetailResponse(
            u.Student.StudentId, u.Student.StudentCode, u.Student.ClassName,
            u.Student.Major, u.Student.Campus, u.Student.IsBlacklisted),
        u.Organizer is null ? null : new OrganizerDetailResponse(
            u.Organizer.OrganizerId, u.Organizer.OrganizationName,
            u.Organizer.ContactPhone, u.Organizer.IsVerified)
    );

    // 🌟 FIX lỗi kiểu trả về không khớp Interface: Đổi từ Task<bool> thành Task<ApiResponse<bool>>
    public async Task<ApiResponse<bool>> RegisterFaceProfileAsync(int userId, RegisterFaceProfileRequest req)
    {
        // 🌟 FIX BUG LOGIC: Đổi sang GetWithStudentAsync để tránh user.Student bị null do ko được Include ngầm định
        var user = await _uow.Users.GetWithStudentAsync(userId);
        if (user is null)
            return new ApiResponse<bool>(false, "Không tìm thấy thông tin người dùng.");

        int studentId = user.Student?.StudentId ?? 0;
        if (studentId == 0)
            return new ApiResponse<bool>(false, "Tài khoản của bạn không có quyền đăng ký khuôn mặt sinh viên.");

        // 2. XỬ LÝ LƯU ẢNH BASE64 THÀNH FILE THỰC TẾ
        string relativeImagePath = "";
        if (!string.IsNullOrEmpty(req.FaceImageBase64))
        {
            // Tách bỏ phần Header nếu chuỗi Base64 có dạng "data:image/jpeg;base64,..."
            var base64Data = req.FaceImageBase64;
            if (base64Data.Contains(","))
            {
                base64Data = base64Data.Split(',')[1];
            }

            // Chuyển chuỗi Base64 thành mảng byte
            byte[] imageBytes = Convert.FromBase64String(base64Data);

            // Định nghĩa thư mục lưu ảnh: wwwroot/uploads/faces/
            string uploadsFolder = Path.Combine(_env.WebRootPath, "uploads", "faces");
            if (!Directory.Exists(uploadsFolder))
            {
                Directory.CreateDirectory(uploadsFolder); // Tự động tạo thư mục nếu chưa có
            }

            // Đặt tên file duy nhất theo StudentId và Ticks thời gian để tránh trùng lặp
            string fileName = $"face_student_{studentId}_{DateTime.UtcNow.Ticks}.jpg";
            string physicalPath = Path.Combine(uploadsFolder, fileName);

            // Ghi mảng byte thành file ảnh vật lý lên ổ đĩa cứng server
            await File.WriteAllBytesAsync(physicalPath, imageBytes);

            // Đường dẫn tương đối để lưu xuống Database (FE sẽ dùng link này để hiển thị lại)
            relativeImagePath = $"/uploads/faces/{fileName}";
        }

        // 3. KIỂM TRA HỒ SƠ ĐÃ TỒN TẠI CHƯA ĐỂ INSERT HOẶC UPDATE
        var faceProfile = await _uow.FaceProfiles.GetByStudentIdAsync(studentId);

        if (faceProfile == null)
        {
            // Trường hợp chưa có: Tạo mới bản ghi
            var newProfile = new FaceProfile
            {
                StudentId = studentId,
                FaceVector = req.FaceVector,
                FaceImageUrl = relativeImagePath,       // Lưu link ảnh xịn vừa sinh ra
                ModelVersion = req.ModelVersion,         // Lưu version chuẩn từ FE gửi lên
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            await _uow.FaceProfiles.AddAsync(newProfile);
        }
        else
        {
            // Trường hợp đã đăng ký trước đó rồi: Cập nhật lại toàn bộ thông tin mới
            faceProfile.FaceVector = req.FaceVector;
            faceProfile.FaceImageUrl = relativeImagePath;
            faceProfile.ModelVersion = req.ModelVersion;
            faceProfile.UpdatedAt = DateTime.UtcNow;

            _uow.FaceProfiles.Update(faceProfile);
        }

        // 4. Lưu thay đổi xuống Database
        await _uow.SaveChangesAsync();

        // Trả về định dạng ApiResponse chuẩn chỉnh thành công
        return new ApiResponse<bool>(true, "Đăng ký và lưu hồ sơ khuôn mặt thành công.", true);
    }
}