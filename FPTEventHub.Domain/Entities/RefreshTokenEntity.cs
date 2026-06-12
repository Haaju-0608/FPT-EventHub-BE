namespace FPTEventHub.Domain.Entities;

// ══════════════════════════════════════════════════════════════════════════════
//  Entity: RefreshTokens — lưu vào DB, hỗ trợ Rotation strategy
// ══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Mỗi lần Login hoặc RefreshToken thành công tạo 1 bản ghi mới.
/// Bản ghi cũ bị đánh dấu IsRevoked = true ngay lập tức (Rotation).
/// </summary>
public class RefreshToken
{
    public int     Id          { get; set; }
    public int     UserId      { get; set; }
    public string  Token       { get; set; } = null!;  // GUID dạng chuỗi, lưu hash
    public bool    IsRevoked   { get; set; } = false;
    public bool    IsUsed      { get; set; } = false;
    public DateTime CreatedAt  { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt  { get; set; }

    // Navigation
    public User User { get; set; } = null!;
}
