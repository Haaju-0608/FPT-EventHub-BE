using FPTEventHub.Domain.Entities;
using FPTEventHub.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FPTEventHub.Repository.Implementations
{
    public class RefreshTokenRepository : IRefreshTokenRepository
    {
        private readonly AppDbContext _ctx;

        public RefreshTokenRepository(AppDbContext ctx)
        {
            _ctx = ctx;
        }

        public async Task<RefreshToken?> GetByTokenHashAsync(string tokenHash)
        {
            // Tìm token khớp với chuỗi mã hóa trong DB
            return await _ctx.RefreshTokens
                .FirstOrDefaultAsync(t => t.Token == tokenHash);
        }

        public async Task RevokeAllForUserAsync(int userId)
        {
            // Lấy toàn bộ token chưa bị thu hồi của user đó
            var activeTokens = await _ctx.RefreshTokens
                .Where(t => t.UserId == userId && !t.IsRevoked)
                .ToListAsync();

            // Đánh dấu hủy kích hoạt toàn bộ
            foreach (var token in activeTokens)
            {
                token.IsRevoked = true;
                token.IsUsed = true;
            }

            // EF Core sẽ tự track trạng thái thay đổi này, khi UnitOfWork SaveChanges sẽ update một lượt
        }

        public async Task AddAsync(RefreshToken token)
        {
            await _ctx.RefreshTokens.AddAsync(token);
        }

        public void Update(RefreshToken token)
        {
            _ctx.RefreshTokens.Update(token);
        }
    }
}
