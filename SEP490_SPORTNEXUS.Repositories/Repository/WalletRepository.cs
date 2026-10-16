using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Repositories.Repository
{
    public class WalletRepository : GenericRepository<Wallet>, IWalletRepository
    {
        public WalletRepository(ApplicationDbContext context) : base(context) {}

        public async Task<Wallet?> GetWalletByUserIdAsync(Guid userId)
        {
            return await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);
        }
        
        public async Task<Wallet> GetOrCreateWalletAsync(Guid userId)
        {
            var wallet = await GetWalletByUserIdAsync(userId);
            if (wallet == null) {
                wallet = new Wallet { Id = Guid.NewGuid(), UserId = userId, Balance = 0, FrozenBalance = 0 };
                await _context.Wallets.AddAsync(wallet);
                await _context.SaveChangesAsync();
            }
            return wallet;
        }

        public async Task<Wallet> GetOrCreateWalletForUpdateAsync(Guid userId)
        {
            var wallets = await GetOrCreateWalletsForUpdateAsync(new[] { userId });
            return wallets[userId];
        }

        public async Task<Dictionary<Guid, Wallet>> GetOrCreateWalletsForUpdateAsync(IEnumerable<Guid> userIds)
        {
            var ids = userIds.Distinct().ToArray();
            if (ids.Length == 0) return new Dictionary<Guid, Wallet>();

            // Tạo trước các ví còn thiếu để câu khóa bên dưới lấy đủ dòng
            var existingIds = await _context.Wallets.Where(w => ids.Contains(w.UserId)).Select(w => w.UserId).ToListAsync();
            var missing = ids.Except(existingIds).ToList();
            if (missing.Count > 0)
            {
                foreach (var id in missing)
                    await _context.Wallets.AddAsync(new Wallet { Id = Guid.NewGuid(), UserId = id, Balance = 0, FrozenBalance = 0 });
                await _context.SaveChangesAsync();
            }

            // Ví đã được context theo dõi mà chưa sửa thì đọc lại sau khi khóa để có số dư mới nhất
            var trackedUnchanged = _context.Wallets.Local
                .Where(w => ids.Contains(w.UserId) && _context.Entry(w).State == EntityState.Unchanged)
                .ToList();

            // ORDER BY "UserId": mọi luồng khóa ví theo cùng một thứ tự nên không bị deadlock
            var locked = await _context.Wallets
                .FromSqlInterpolated($"SELECT * FROM \"Wallets\" WHERE \"UserId\" = ANY({ids}) ORDER BY \"UserId\" FOR UPDATE")
                .ToListAsync();

            foreach (var w in trackedUnchanged)
                await _context.Entry(w).ReloadAsync();

            return locked.ToDictionary(w => w.UserId);
        }

        public async Task UpdateWalletBalanceAsync(Guid walletId, decimal amount, bool isFreeze)
        {
            // Simple update, normally handled inside service transaction
            var w = await GetByIdAsync(walletId);
            if (w == null) return;
            if (isFreeze) {
                w.Balance -= amount;
                w.FrozenBalance += amount;
            } else {
                w.Balance += amount;
            }
            _context.Wallets.Update(w);
            await _context.SaveChangesAsync();
        }
    }
}