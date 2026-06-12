using FPTEventHub.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FPTEventHub.Repository.Interfaces
{
    public interface IRefreshTokenRepository
    {
        /// <summary>
        /// Tìm Refresh Token bằng chuỗi Hash SHA-256.
        /// </summary>
        Task<RefreshToken?> GetByTokenHashAsync(string tokenHash);

        /// <summary>
        /// Thu hồi tất cả token đang hoạt động của 1 User (Dùng khi phát hiện Reuse Attack).
        /// </summary>
        Task RevokeAllForUserAsync(int userId);

        /// <summary>
        /// Thêm mới một bản ghi Refresh Token.
        /// </summary>
        Task AddAsync(RefreshToken token);

        /// <summary>
        /// Cập nhật trạng thái của Refresh Token (IsUsed, IsRevoked).
        /// </summary>
        void Update(RefreshToken token);
    }
}
