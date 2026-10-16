using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Repositories.Repository
{
    public interface IWalletRepository : IGenericRepository<Wallet>
    {
        Task<Wallet?> GetWalletByUserIdAsync(Guid userId);
        Task<Wallet> GetOrCreateWalletAsync(Guid userId);
        Task UpdateWalletBalanceAsync(Guid walletId, decimal amount, bool isFreeze);
        /// <summary>
        /// Lấy (tạo nếu chưa có) và khóa ví bằng SELECT ... FOR UPDATE. Phải gọi bên trong transaction của luồng gọi;
        /// khóa được giữ tới khi transaction kết thúc.
        /// </summary>
        Task<Wallet> GetOrCreateWalletForUpdateAsync(Guid userId);
        /// <summary>Khóa nhiều ví cùng lúc theo thứ tự UserId cố định để tránh deadlock. Trả về map UserId -> Wallet.</summary>
        Task<Dictionary<Guid, Wallet>> GetOrCreateWalletsForUpdateAsync(IEnumerable<Guid> userIds);
    }
}