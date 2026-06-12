using ClosedXML.Excel;
using FPTEventHub.Domain.Enums;
using FPTEventHub.Repository.UnitOfWork;
using FPTEventHub.Service.DTOs.Response;
using FPTEventHub.Service.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace FPTEventHub.Service.Implementations;

// ══════════════════════════════════════════════════════════════════════════════
//  PATCH 3 — UploadService
//  Strategy pattern: tự động chọn Local hoặc Cloudinary dựa trên config.
// ══════════════════════════════════════════════════════════════════════════════

public class UploadService : IUploadService
{
    private readonly IUnitOfWork       _uow;
    private readonly IWebHostEnvironment _env;
    private readonly UploadConfig      _config;

    // Giới hạn loại file và kích thước
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
    private const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB

    public UploadService(IUnitOfWork uow, IWebHostEnvironment env, UploadConfig config)
    {
        _uow    = uow;
        _env    = env;
        _config = config;
    }

    // ── Upload Avatar ─────────────────────────────────────────────────────────
    public async Task<ApiResponse<UploadResponse>> UploadAvatarAsync(int userId, IFormFile file)
    {
        var validation = ValidateImage(file);
        if (validation is not null) return validation;

        var user = await _uow.Users.GetByIdAsync(userId);
        if (user is null)
            return new ApiResponse<UploadResponse>(false, "Không tìm thấy người dùng.");

        var url = _config.UseCloudinary
            ? await UploadToCloudinaryAsync(file, folder: "avatars")
            : await SaveToLocalAsync(file, subFolder: "avatars");

        user.AvatarUrl = url;
        user.UpdatedAt = DateTime.UtcNow;
        _uow.Users.Update(user);
        await _uow.SaveChangesAsync();

        return new ApiResponse<UploadResponse>(true, "Upload avatar thành công.",
            new UploadResponse(url, file.FileName, file.Length,
                _config.UseCloudinary ? "cloudinary" : "local"));
    }

    // ── Upload Banner ─────────────────────────────────────────────────────────
    public async Task<ApiResponse<UploadResponse>> UploadEventBannerAsync(
        int eventId, int organizerUserId, IFormFile file)
    {
        var validation = ValidateImage(file);
        if (validation is not null) return validation;

        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev is null)
            return new ApiResponse<UploadResponse>(false, "Sự kiện không tồn tại.");

        // Kiểm tra Organizer sở hữu sự kiện
        var org = await _uow.Organizers.GetByUserIdAsync(organizerUserId);
        if (org is null || ev.OrganizerId != org.OrganizerId)
            return new ApiResponse<UploadResponse>(false,
                "Bạn không có quyền upload banner cho sự kiện này.");

        var url = _config.UseCloudinary
            ? await UploadToCloudinaryAsync(file, folder: $"events/{eventId}/banners")
            : await SaveToLocalAsync(file, subFolder: "banners");

        ev.BannerUrl  = url;
        ev.UpdatedAt  = DateTime.UtcNow;
        _uow.Events.Update(ev);
        await _uow.SaveChangesAsync();

        return new ApiResponse<UploadResponse>(true, "Upload banner thành công.",
            new UploadResponse(url, file.FileName, file.Length,
                _config.UseCloudinary ? "cloudinary" : "local"));
    }

    // ── Validation ────────────────────────────────────────────────────────────
    private static ApiResponse<UploadResponse>? ValidateImage(IFormFile file)
    {
        if (file.Length == 0)
            return new ApiResponse<UploadResponse>(false, "File không được rỗng.");

        if (file.Length > MaxFileSizeBytes)
            return new ApiResponse<UploadResponse>(false,
                $"File vượt quá giới hạn {MaxFileSizeBytes / 1024 / 1024} MB.");

        var ext = Path.GetExtension(file.FileName).ToLower();
        if (!AllowedExtensions.Contains(ext))
            return new ApiResponse<UploadResponse>(false,
                $"Chỉ chấp nhận định dạng: {string.Join(", ", AllowedExtensions)}.");

        // Magic bytes check — tránh giả mạo extension
        using var stream = file.OpenReadStream();
        var header = new byte[4];
        stream.Read(header, 0, 4);
        if (!IsValidImageMagicBytes(header))
            return new ApiResponse<UploadResponse>(false, "File không phải ảnh hợp lệ.");

        return null;
    }

    private static bool IsValidImageMagicBytes(byte[] h) =>
        // JPEG: FF D8 FF
        (h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) ||
        // PNG:  89 50 4E 47
        (h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47) ||
        // WebP: 52 49 46 46
        (h[0] == 0x52 && h[1] == 0x49 && h[2] == 0x46 && h[3] == 0x46);

    // ── Local Storage ─────────────────────────────────────────────────────────
    private async Task<string> SaveToLocalAsync(IFormFile file, string subFolder)
    {
        var uploadDir = Path.Combine(_env.WebRootPath, "uploads", subFolder);
        Directory.CreateDirectory(uploadDir);

        // Tên file an toàn: GUID + extension gốc (không dùng tên user nhập)
        var safeFileName = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLower()}";
        var fullPath = Path.Combine(uploadDir, safeFileName);

        await using var stream = new FileStream(fullPath, FileMode.Create);
        await file.CopyToAsync(stream);

        // Trả về relative URL để frontend tự ghép domain
        return $"/uploads/{subFolder}/{safeFileName}";
    }

    // ── Cloudinary (Stub — điền SDK thật nếu dùng) ───────────────────────────
    /// <summary>
    /// Stub Cloudinary upload. Thay thế bằng CloudinaryDotNet SDK:
    /// var uploadResult = await _cloudinary.UploadAsync(uploadParams);
    /// return uploadResult.SecureUrl.ToString();
    /// </summary>
    private async Task<string> UploadToCloudinaryAsync(IFormFile file, string folder)
    {
        // TODO: thay bằng CloudinaryDotNet.Cloudinary.UploadAsync(...)
        // Tạm thời fallback về local để không crash khi chưa cấu hình Cloudinary
        return await SaveToLocalAsync(file, folder.Replace("/", "_"));
    }
}

/// <summary>Config inject từ appsettings.json.</summary>
public record UploadConfig(
    bool   UseCloudinary,
    string CloudName,
    string ApiKey,
    string ApiSecret
);

// ══════════════════════════════════════════════════════════════════════════════
//  PATCH 4 — ExportService (Excel với ClosedXML)
// ══════════════════════════════════════════════════════════════════════════════

public class ExportService : IExportService
{
    private readonly IUnitOfWork _uow;
    public ExportService(IUnitOfWork uow) => _uow = uow;

    public async Task<ExportResult> ExportRegistrationsToExcelAsync(int eventId, int organizerUserId)
    {
        // Kiểm tra quyền sở hữu
        var ev = await _uow.Events.GetByIdAsync(eventId)
            ?? throw new KeyNotFoundException($"Sự kiện #{eventId} không tồn tại.");

        var org = await _uow.Organizers.GetByUserIdAsync(organizerUserId)
            ?? throw new UnauthorizedAccessException("Không tìm thấy thông tin Ban tổ chức.");

        if (ev.OrganizerId != org.OrganizerId)
            throw new UnauthorizedAccessException("Bạn không có quyền xuất danh sách sự kiện này.");

        var registrations = (await _uow.Registrations.GetByEventIdAsync(eventId)).ToList();

        using var workbook  = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Danh sách đăng ký");

        // ── Tiêu đề file ──────────────────────────────────────────────────────
        ws.Cell(1, 1).Value = $"DANH SÁCH ĐĂNG KÝ — {ev.Title.ToUpper()}";
        ws.Range(1, 1, 1, 9).Merge();
        var titleCell = ws.Cell(1, 1);
        titleCell.Style.Font.Bold      = true;
        titleCell.Style.Font.FontSize  = 14;
        titleCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        ws.Cell(2, 1).Value = $"Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm} | " +
                              $"Tổng đăng ký: {registrations.Count} | " +
                              $"Đã check-in: {registrations.Count(r => r.CheckIn?.IsValid == true)}";
        ws.Range(2, 1, 2, 9).Merge();
        ws.Cell(2, 1).Style.Font.Italic  = true;
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.Gray;

        // ── Header row ────────────────────────────────────────────────────────
        var headers = new[]
        {
            "STT", "MSSV", "Họ và Tên", "Email", "Lớp", "Campus",
            "Thời gian đăng ký", "Trạng thái", "Thời gian Check-in"
        };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(4, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold               = true;
            cell.Style.Fill.BackgroundColor    = XLColor.FromHtml("#2E86C1");
            cell.Style.Font.FontColor          = XLColor.White;
            cell.Style.Alignment.Horizontal    = XLAlignmentHorizontalValues.Center;
            cell.Style.Border.OutsideBorder    = XLBorderStyleValues.Thin;
        }

        // ── Data rows ─────────────────────────────────────────────────────────
        for (int i = 0; i < registrations.Count; i++)
        {
            var r   = registrations[i];
            var row = 5 + i;

            ws.Cell(row, 1).Value = i + 1;
            ws.Cell(row, 2).Value = r.Student?.StudentCode ?? "";
            ws.Cell(row, 3).Value = r.Student?.User?.FullName ?? "";
            ws.Cell(row, 4).Value = r.Student?.User?.Email ?? "";
            ws.Cell(row, 5).Value = r.Student?.ClassName ?? "";
            ws.Cell(row, 6).Value = r.Student?.Campus.ToString() ?? "";
            ws.Cell(row, 7).Value = r.RegisteredAt.ToString("dd/MM/yyyy HH:mm");
            ws.Cell(row, 8).Value = r.Status.ToString();
            ws.Cell(row, 9).Value = r.CheckIn?.CheckinTime.ToString("dd/MM/yyyy HH:mm") ?? "Chưa check-in";

            // Tô màu theo trạng thái
            var statusColor = r.Status switch
            {
                RegistrationStatus.Attended  => XLColor.FromHtml("#D5F5E3"), // Xanh nhạt
                RegistrationStatus.Confirmed => XLColor.FromHtml("#EBF5FB"), // Xanh dương nhạt
                RegistrationStatus.Cancelled => XLColor.FromHtml("#FDFEFE"), // Xám nhạt
                _                            => XLColor.White,
            };

            var dataRange = ws.Range(row, 1, row, 9);
            dataRange.Style.Fill.BackgroundColor = statusColor;
            dataRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            dataRange.Style.Border.InsideBorder  = XLBorderStyleValues.Hair;

            // Dòng chẵn lẻ — stripe
            if (i % 2 == 0 && r.Status == RegistrationStatus.Confirmed)
                dataRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#D6EAF8");
        }

        // ── Auto-fit và freeze header ─────────────────────────────────────────
        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(4); // Đóng băng 4 dòng đầu khi scroll

        // ── Sheet tóm tắt ─────────────────────────────────────────────────────
        var summary = workbook.Worksheets.Add("Tóm tắt");
        summary.Cell(1, 1).Value = "Chỉ số";
        summary.Cell(1, 2).Value = "Giá trị";
        summary.Cell(1, 1).Style.Font.Bold = true;
        summary.Cell(1, 2).Style.Font.Bold = true;

        var summaryData = new[]
        {
            ("Tên sự kiện",     ev.Title),
            ("Tổng đăng ký",    registrations.Count.ToString()),
            ("Đã xác nhận",     registrations.Count(r => r.Status == RegistrationStatus.Confirmed).ToString()),
            ("Đã check-in",     registrations.Count(r => r.CheckIn?.IsValid == true).ToString()),
            ("Đã hủy",          registrations.Count(r => r.Status == RegistrationStatus.Cancelled).ToString()),
            ("Sức chứa",        ev.MaxCapacity.ToString()),
            ("Tỉ lệ tham dự",   ev.CurrentRegistered > 0
                ? $"{(double)registrations.Count(r => r.CheckIn?.IsValid == true) / ev.CurrentRegistered:P1}"
                : "N/A"),
        };

        for (int i = 0; i < summaryData.Length; i++)
        {
            summary.Cell(i + 2, 1).Value = summaryData[i].Item1;
            summary.Cell(i + 2, 2).Value = summaryData[i].Item2;
        }
        summary.Columns().AdjustToContents();

        // ── Serialize ra bytes ────────────────────────────────────────────────
        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        var fileName = $"registrations_event_{eventId}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";
        return new ExportResult(
            ms.ToArray(),
            fileName,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }
}

// ══════════════════════════════════════════════════════════════════════════════
//  PATCH 5 — MasterDataService
// ══════════════════════════════════════════════════════════════════════════════

public class MasterDataService : IMasterDataService
{
    // ── Campus ────────────────────────────────────────────────────────────────
    private static readonly List<MasterDataResponse> Campuses = new()
    {
        new("HN",  "Hà Nội",       null),
        new("HCM", "Hồ Chí Minh",  null),
        new("DN",  "Đà Nẵng",      null),
        new("CT",  "Cần Thơ",      null),
    };

    // ── Majors (phân theo campus — tất cả campus FPT đều dạy giống nhau) ─────
    private static readonly List<MasterDataResponse> Majors = new()
    {
        new("Software Engineering",          "Kỹ thuật Phần mềm",           "ALL"),
        new("Artificial Intelligence",       "Trí tuệ Nhân tạo",            "ALL"),
        new("Information Assurance",         "An toàn Thông tin",            "ALL"),
        new("Internet of Things",            "Internet of Things",           "ALL"),
        new("Digital Art & Design",          "Thiết kế Mỹ thuật số",        "ALL"),
        new("Business Administration",       "Quản trị Kinh doanh",         "ALL"),
        new("Finance",                       "Tài chính",                    "ALL"),
        new("International Business",        "Kinh doanh Quốc tế",          "ALL"),
        new("Japanese Language",             "Ngôn ngữ Nhật",               "ALL"),
        new("Korean Language",               "Ngôn ngữ Hàn",                "ALL"),
        new("English Language",              "Ngôn ngữ Anh",                "ALL"),
        new("Security Systems",              "Hệ thống An ninh",            "HN"),   // Chỉ HN
        new("Embedded Systems",              "Hệ thống Nhúng",              "HN"),   // Chỉ HN
    };

    // ── Event Categories ──────────────────────────────────────────────────────
    private static readonly List<MasterDataResponse> EventCategories = new()
    {
        new("Workshop",   "Workshop / Thực hành",   null),
        new("Seminar",    "Hội thảo / Seminar",      null),
        new("Hackathon",  "Hackathon / Thi lập trình", null),
        new("Career",     "Hướng nghiệp / Tuyển dụng", null),
        new("Culture",    "Văn hóa / Giải trí",     null),
        new("Sports",     "Thể thao",                null),
        new("Volunteer",  "Tình nguyện",             null),
        new("Academic",   "Học thuật / Nghiên cứu", null),
        new("Other",      "Khác",                   null),
    };

    public ApiResponse<IEnumerable<MasterDataResponse>> GetCampuses()
        => new(true, "OK", Campuses);

    public ApiResponse<IEnumerable<MasterDataResponse>> GetMajors(string? campus = null)
    {
        var filtered = string.IsNullOrWhiteSpace(campus)
            ? Majors
            : Majors.Where(m => m.Group == "ALL" || m.Group == campus.ToUpper()).ToList();
        return new(true, "OK", filtered);
    }

    public ApiResponse<IEnumerable<MasterDataResponse>> GetEventCategories()
        => new(true, "OK", EventCategories);
}
