using System.Security.Cryptography;
using BCrypt.Net;
using FPTEventHub.Domain.Entities;
using FPTEventHub.Domain.Enums;
using FPTEventHub.Repository.UnitOfWork;
using FPTEventHub.Service.DTOs.Request;
using FPTEventHub.Service.DTOs.Response;
using FPTEventHub.Service.Interfaces;

namespace FPTEventHub.Service.Implementations;

public class AuthServiceExtended : AuthService, IAuthServiceExtended
{
    private const int RefreshTokenTtlDays = 7;

    // 🌟 FIX LỖI: Thêm IWebHostEnvironment vào constructor lớp con và truyền xuống base()
    public AuthServiceExtended(
        IUnitOfWork uow,
        IJwtService jwt,
        string googleClientId,
        Microsoft.AspNetCore.Hosting.IWebHostEnvironment env) // ◄ Nhận thêm env từ DI
        : base(uow, jwt, googleClientId, env) { } // ◄ Truyền đủ 4 tham số xuống lớp cha AuthService

    // ── REGISTER ─────────────────────────────────────────────────────────────
    public async Task<ApiResponse<AuthResponseV2>> RegisterAsync(RegisterRequest req)
    {
        if (!req.Email.EndsWith("@fpt.edu.vn") && !req.Email.EndsWith("@fe.edu.vn"))
            return new ApiResponse<AuthResponseV2>(false, "Chỉ chấp nhận email @fpt.edu.vn hoặc @fe.edu.vn.");

        var existing = await _uow.Users.GetByEmailAsync(req.Email);
        if (existing is not null)
            return new ApiResponse<AuthResponseV2>(false, "Email này đã được đăng ký.");

        // Ép buộc luôn là Student
        if (string.IsNullOrWhiteSpace(req.StudentCode) || string.IsNullOrWhiteSpace(req.ClassName) || string.IsNullOrWhiteSpace(req.Major) || req.Campus is null)
            return new ApiResponse<AuthResponseV2>(false, "Sinh viên cần nhập đủ: StudentCode, ClassName, Major, Campus.");

        await _uow.BeginTransactionAsync();
        try
        {
            var passwordHash = BCrypt.Net.BCrypt.HashPassword(req.Password, workFactor: 12);
            var user = new User
            {
                Email = req.Email.ToLower(),
                PasswordHash = passwordHash,
                FullName = req.FullName,
                Role = UserRole.Student, // ◄ Cố định luôn là Student
                IsActive = true
            };
            await _uow.Users.AddAsync(user);
            await _uow.SaveChangesAsync();

            await _uow.Students.AddAsync(new Student
            {
                UserId = user.UserId,
                StudentCode = req.StudentCode!.ToUpper(),
                ClassName = req.ClassName!,
                Major = req.Major!,
                Campus = req.Campus!.Value
            });

            await _uow.CommitAsync();
            return await IssueTokensAsync(user);
        }
        catch
        {
            await _uow.RollbackAsync();
            return new ApiResponse<AuthResponseV2>(false, "Đăng ký thất bại.");
        }
    }

    // ── LOGIN ─────────────────────────────────────────────────────────────────
    public async Task<ApiResponse<AuthResponseV2>> LoginAsync(LoginRequest req)
    {
        var user = await _uow.Users.GetByEmailAsync(req.Email.ToLower());
        if (user is null || string.IsNullOrEmpty(user.PasswordHash) || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
            return new ApiResponse<AuthResponseV2>(false, "Email hoặc mật khẩu không đúng.");

        if (!user.IsActive)
            return new ApiResponse<AuthResponseV2>(false, "Tài khoản đã bị khóa. Liên hệ Admin.");

        return await IssueTokensAsync(user);
    }

    // ── REFRESH TOKEN ─────────────────────────────────────────────────────────
    public async Task<ApiResponse<AuthResponseV2>> RefreshTokenAsync(RefreshTokenRequest req)
    {
        var tokenHash = HashToken(req.RefreshToken);
        var stored = await _uow.RefreshTokens.GetByTokenHashAsync(tokenHash);

        if (stored is null) return new ApiResponse<AuthResponseV2>(false, "Refresh token không hợp lệ.");
        if (stored.IsUsed)
        {
            await _uow.RefreshTokens.RevokeAllForUserAsync(stored.UserId);
            await _uow.SaveChangesAsync();
            return new ApiResponse<AuthResponseV2>(false, "Phát hiện token bị tái sử dụng. Toàn bộ session đã bị thu hồi vì lý do bảo mật. Vui lòng đăng nhập lại.");
        }
        if (stored.IsRevoked) return new ApiResponse<AuthResponseV2>(false, "Refresh token đã bị thu hồi.");
        if (stored.ExpiresAt < DateTime.UtcNow) return new ApiResponse<AuthResponseV2>(false, "Refresh token đã hết hạn. Vui lòng đăng nhập lại.");

        var user = await _uow.Users.GetByIdAsync(stored.UserId);
        if (user is null || !user.IsActive) return new ApiResponse<AuthResponseV2>(false, "Tài khoản không hợp lệ.");

        stored.IsUsed = true;
        stored.IsRevoked = true;
        _uow.RefreshTokens.Update(stored);
        await _uow.SaveChangesAsync();

        return await IssueTokensAsync(user);
    }

    // ── Private Helpers ───────────────────────────────────────────────────────
    private async Task<ApiResponse<AuthResponseV2>> IssueTokensAsync(User user)
    {
        var accessToken = _jwt.GenerateToken(user.UserId, user.Email, user.Role, out _);
        var plainRefreshToken = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var tokenHash = HashToken(plainRefreshToken);

        await _uow.RefreshTokens.AddAsync(new RefreshToken
        {
            UserId = user.UserId,
            Token = tokenHash,
            IsRevoked = false,
            IsUsed = false,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(RefreshTokenTtlDays),
        });
        await _uow.SaveChangesAsync();

        var profile = await BuildProfileResponseAsync(user.UserId);
        return new ApiResponse<AuthResponseV2>(true, "Thành công.",
            new AuthResponseV2(
                accessToken, "Bearer", 3600,
                plainRefreshToken, RefreshTokenTtlDays * 86400,
                profile!));
    }

    private static string HashToken(string token)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(token);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLower();
    }

    private async Task<UserProfileResponse?> BuildProfileResponseAsync(int userId)
    {
        var user = await _uow.Users.GetWithStudentAsync(userId) ?? await _uow.Users.GetWithOrganizerAsync(userId);
        if (user is null) return null;
        return new UserProfileResponse(
            user.UserId, user.Email, user.FullName, user.AvatarUrl, user.Role, user.IsActive,
            user.Student is null ? null : new StudentDetailResponse(user.Student.StudentId, user.Student.StudentCode, user.Student.ClassName, user.Student.Major, user.Student.Campus, user.Student.IsBlacklisted),
            user.Organizer is null ? null : new OrganizerDetailResponse(user.Organizer.OrganizerId, user.Organizer.OrganizationName, user.Organizer.ContactPhone, user.Organizer.IsVerified));
    }

    // ── ADMIN: CAP QUYEN CHU NHIEM (ASSIGN) ───────────────────────────────────
    public async Task<ApiResponse<bool>> AssignOrganizerAsync(int userId, string orgName, string phone)
    {
        // 1. Kiểm tra tài khoản có tồn tại không
        var user = await _uow.Users.GetByIdAsync(userId);
        if (user is null)
            return new ApiResponse<bool>(false, "Không tìm thấy người dùng này.", false);

        // 2. Nếu đã là Organizer rồi thì không cần cấp nữa
        if (user.Role == UserRole.Organizer)
            return new ApiResponse<bool>(false, "Người dùng này hiện tại đã là Ban tổ chức rồi.", false);

        await _uow.BeginTransactionAsync();
        try
        {
            // 3. Cập nhật Role của User lên Organizer
            user.Role = UserRole.Organizer;
            _uow.Users.Update(user);

            // 4. Khởi tạo và thêm mới thông tin vào bảng Organizers
            var organizer = new Organizer
            {
                UserId = user.UserId,
                OrganizationName = orgName,
                ContactPhone = phone,
                IsVerified = true // Vì Admin đích thân cấp quyền nên mặc định duyệt luôn
            };
            await _uow.Organizers.AddAsync(organizer);
            await _uow.SaveChangesAsync();

            // 5. Commit hoàn tất tiến trình
            await _uow.CommitAsync();
            return new ApiResponse<bool>(true, $"Đã cấp quyền Ban tổ chức cho tài khoản {user.FullName} thành công.", true);
        }
        catch (Exception)
        {
            await _uow.RollbackAsync();
            return new ApiResponse<bool>(false, "Đã xảy ra lỗi hệ thống trong quá trình cấp quyền.", false);
        }
    }

    // ── ADMIN: THU HOI QUYEN CHU NHIEM (REVOKE) ─────────────────────────────────
    public async Task<ApiResponse<bool>> RevokeOrganizerAsync(int userId)
    {
        // 1. Kiểm tra tài khoản có tồn tại không
        var user = await _uow.Users.GetByIdAsync(userId);
        if (user is null)
            return new ApiResponse<bool>(false, "Không tìm thấy người dùng này.", false);

        // 2. Kiểm tra xem họ có đang giữ quyền Organizer hay không
        if (user.Role != UserRole.Organizer)
            return new ApiResponse<bool>(false, "Người dùng này không phải là Ban tổ chức nên không thể hạ quyền.", false);

        await _uow.BeginTransactionAsync();
        try
        {
            // 3. Hạ Role của User xuống lại thành Student
            user.Role = UserRole.Student;
            _uow.Users.Update(user);

            // 4. Tìm kiếm thông tin profile Organizer cũ để xóa bỏ khỏi bảng Organizers
            var organizer = await _uow.Organizers.GetByUserIdAsync(userId);
            if (organizer is not null)
            {
                _uow.Organizers.Remove(organizer);
                await _uow.SaveChangesAsync();
            }

            // 5. Commit hoàn tất tiến trình
            await _uow.CommitAsync();
            return new ApiResponse<bool>(true, $"Đã thu hồi quyền Ban tổ chức của {user.FullName}. Tài khoản đã trở lại làm Sinh viên.", true);
        }
        catch (Exception)
        {
            await _uow.RollbackAsync();
            return new ApiResponse<bool>(false, "Đã xảy ra lỗi hệ thống trong quá trình thu hồi quyền.", false);
        }
    }
}