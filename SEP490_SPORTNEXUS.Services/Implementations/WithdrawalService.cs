using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Rút tiền duyệt thủ công: chủ sân / người chơi đã eKYC gửi yêu cầu (tiền bị giữ tạm ngay), Admin chuyển khoản tay rồi bấm "Đã chuyển"
    /// kèm mã giao dịch ngân hàng (chuyển Amount - Fee), hoặc "Từ chối" kèm lý do (trả lại ví toàn bộ, gồm cả phí)
    /// </summary>
    public class WithdrawalService : IWithdrawalService
    {
        public const string Pending = "PENDING";
        /// <summary>Admin đã gửi lệnh chi PayOS, chờ PayOS báo kết quả (tiền vẫn đang giữ)</summary>
        public const string Processing = "PROCESSING";
        public const string Completed = "COMPLETED";
        public const string Rejected = "REJECTED";
        public const string Cancelled = "CANCELLED";
        /// <summary>Giao dịch RELEASE ghi phí rút tiền khi Admin xác nhận (doanh thu nền tảng)</summary>
        public const string FeeStatus = "WITHDRAW_FEE";
        private const decimal DefaultMinWithdrawal = 50_000m;
        public const decimal PlayerMinWithdrawal = 200_000m;
        public const decimal PlayerWithdrawalFee = 5_000m;
        private static readonly Regex AccountNumberRegex = new(@"^[0-9]{6,20}$");
        private static readonly Regex BankBinRegex = new(@"^[0-9]{6}$");
        /// <summary>Lệnh chi đã gửi mà quá thời gian này PayOS vẫn không có (gọi lỗi mạng trước khi PayOS nhận): trả về chờ xử lý</summary>
        private static readonly TimeSpan PayoutNotFoundGrace = TimeSpan.FromMinutes(15);

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly IConfiguration _configuration;
        private readonly INotificationService _notificationService;
        private readonly IPayOsPayoutClient _payout;
        private readonly ILogger<WithdrawalService> _logger;

        public WithdrawalService(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration,
            INotificationService notificationService, IPayOsPayoutClient payout, ILogger<WithdrawalService> logger)
        {
            _context = context;
            _walletRepo = walletRepo;
            _configuration = configuration;
            _notificationService = notificationService;
            _payout = payout;
            _logger = logger;
        }

        private decimal MinWithdrawal =>
            decimal.TryParse(_configuration["Wallet:MinWithdrawal"], NumberStyles.Number, CultureInfo.InvariantCulture, out var m) && m > 0 ? m : DefaultMinWithdrawal;

        public async Task<ApiResponse<BankAccountResponse?>> GetBankAccountAsync(Guid userId)
        {
            var acc = await _context.Accounts.AsNoTracking().Where(a => a.Id == userId)
                .Select(a => new BankAccountResponse { BankName = a.BankName, BankBin = a.BankBin, BankAccountNumber = a.BankAccountNumber, BankAccountHolder = a.BankAccountHolder })
                .FirstOrDefaultAsync();
            if (acc == null) return Fail<BankAccountResponse?>(404, "Không tìm thấy tài khoản");
            if (acc.BankAccountHolder != null) acc.HolderMatchesKyc = await HolderMatchesKycAsync(userId, acc.BankAccountHolder);
            return new ApiResponse<BankAccountResponse?> { StatusCode = 200, Message = acc.BankAccountNumber == null ? "Chưa lưu tài khoản ngân hàng" : "Success", Data = acc };
        }

        public async Task<ApiResponse<BankAccountResponse?>> UpdateBankAccountAsync(Guid userId, BankAccountRequest request)
        {
            var bankName = request?.BankName?.Trim();
            var number = request?.BankAccountNumber?.Replace(" ", "").Trim();
            var holder = request?.BankAccountHolder?.Trim();
            if (string.IsNullOrWhiteSpace(bankName) || bankName.Length > 100) return Fail<BankAccountResponse?>(400, "Vui lòng nhập tên ngân hàng (tối đa 100 ký tự)");
            if (number == null || !AccountNumberRegex.IsMatch(number)) return Fail<BankAccountResponse?>(400, "Số tài khoản chỉ gồm 6 đến 20 chữ số");
            if (string.IsNullOrWhiteSpace(holder) || holder.Length > 100) return Fail<BankAccountResponse?>(400, "Vui lòng nhập tên chủ tài khoản (tối đa 100 ký tự)");
            var bin = string.IsNullOrWhiteSpace(request!.BankBin) ? null : request.BankBin.Trim();
            if (bin != null && !BankBinRegex.IsMatch(bin)) return Fail<BankAccountResponse?>(400, "Mã BIN ngân hàng gồm 6 chữ số");

            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId);
            if (account == null) return Fail<BankAccountResponse?>(404, "Không tìm thấy tài khoản");
            bool changed = account.BankAccountNumber != null && (account.BankAccountNumber != number || account.BankName != bankName);
            account.BankName = bankName;
            account.BankBin = bin;
            account.BankAccountNumber = number;
            account.BankAccountHolder = holder.ToUpperInvariant();
            await _context.SaveChangesAsync();
            bool? matches = await HolderMatchesKycAsync(userId, account.BankAccountHolder);
            // Đổi tài khoản nhận tiền: báo chủ tài khoản (phòng tài khoản bị chiếm đổi sang số tài khoản khác)
            if (changed)
                await NotifyAsync(userId, "Tài khoản ngân hàng nhận tiền đã thay đổi",
                    $"Tài khoản nhận tiền vừa đổi sang {account.BankName} - {Mask(account.BankAccountNumber)}. Nếu không phải bạn, hãy đổi mật khẩu và liên hệ Quản trị viên ngay.", userId);
            return new ApiResponse<BankAccountResponse?>
            {
                StatusCode = 200,
                Message = matches == false
                    ? "Đã lưu tài khoản ngân hàng. Lưu ý: tên chủ tài khoản khác tên đã xác minh danh tính, Quản trị viên có thể từ chối chuyển tiền"
                    : "Đã lưu tài khoản ngân hàng",
                Data = new BankAccountResponse { BankName = account.BankName, BankBin = account.BankBin, BankAccountNumber = account.BankAccountNumber, BankAccountHolder = account.BankAccountHolder, HolderMatchesKyc = matches }
            };
        }

        public async Task<ApiResponse<WithdrawalResponse?>> CreateAsync(Guid userId, CreateWithdrawalRequest request)
        {
            var amount = request?.Amount ?? 0;
            var account = await _context.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == userId);
            if (account == null) return Fail<WithdrawalResponse?>(404, "Không tìm thấy tài khoản");
            bool isPlayer = account.RoleId == RoleIds.Player;
            if (!isPlayer && account.RoleId != RoleIds.Owner)
                return Fail<WithdrawalResponse?>(403, "Chỉ chủ sân và người chơi được rút tiền");
            if (!account.IsActive) return Fail<WithdrawalResponse?>(403, AccountRules.OwnerLockedMessage);
            // Người chơi rút tiền: phải đã xác minh danh tính (eKYC), tối thiểu 200.000 Điểm và chịu phí cố định mỗi giao dịch
            if (isPlayer)
            {
                var kyc = await _context.OwnerVerifications.AsNoTracking().Where(v => v.UserId == userId && !v.IsDeleted)
                    .OrderByDescending(v => v.CreatedAt).Select(v => v.Status).FirstOrDefaultAsync();
                if (kyc != UserProfileService.Approved)
                    return Fail<WithdrawalResponse?>(403, "Bạn cần xác minh danh tính (eKYC) và được Quản trị viên duyệt trước khi rút tiền");
            }
            decimal min = isPlayer ? PlayerMinWithdrawal : MinWithdrawal;
            decimal fee = isPlayer ? PlayerWithdrawalFee : 0;
            if (amount < min || amount != Math.Floor(amount))
                return Fail<WithdrawalResponse?>(400, $"Số tiền rút phải là số nguyên, tối thiểu {min:N0} Điểm");
            if (string.IsNullOrWhiteSpace(account.BankAccountNumber))
                return Fail<WithdrawalResponse?>(400, "Vui lòng lưu tài khoản ngân hàng trước khi rút tiền");
            if (await _context.Facilities.AnyAsync(f => f.OwnerId == userId && !f.IsDeleted && f.IsSuspended))
                return Fail<WithdrawalResponse?>(400, FacilitySuspensionRules.WithdrawalBlockedMessage);

            using var tx = await _context.Database.BeginTransactionAsync();
            var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(userId);
            // Kiểm tra sau khi khóa ví: 2 request rút cùng lúc không tạo được 2 yêu cầu chờ xử lý
            if (await _context.WithdrawalRequests.AnyAsync(w => w.UserId == userId && (w.Status == Pending || w.Status == Processing) && !w.IsDeleted))
            {
                await tx.RollbackAsync();
                return Fail<WithdrawalResponse?>(400, "Bạn đang có 1 yêu cầu rút tiền chờ xử lý");
            }
            if (wallet.Balance < 0)
            {
                await tx.RollbackAsync();
                return Fail<WithdrawalResponse?>(400, "Ví đang âm (còn nợ do hoàn tiền cho khách), chưa thể rút tiền");
            }
            if (wallet.Balance < amount)
            {
                await tx.RollbackAsync();
                return Fail<WithdrawalResponse?>(400, $"Số dư không đủ (hiện có {wallet.Balance:N0} Điểm)");
            }

            var withdrawal = new WithdrawalRequest
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Amount = amount,
                Fee = fee,
                BankName = account.BankName!,
                BankBin = account.BankBin,
                BankAccountNumber = account.BankAccountNumber!,
                BankAccountHolder = account.BankAccountHolder!,
                Status = Pending
            };
            _context.WithdrawalRequests.Add(withdrawal);
            // Giữ tạm ngay để không tiêu được nữa
            wallet.Balance -= amount;
            wallet.FrozenBalance += amount;
            _context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.FREEZE, Amount = amount,
                Status = "WITHDRAW_HOLD", ReferenceId = withdrawal.Id
            });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            var message = "Đã gửi yêu cầu rút tiền, vui lòng chờ Quản trị viên xử lý";
            if (fee > 0) message += $" (phí rút tiền {fee:N0} Điểm, thực nhận {amount - fee:N0} Điểm)";
            return new ApiResponse<WithdrawalResponse?> { StatusCode = 201, Message = message, Data = Map(withdrawal, account.FullName) };
        }

        /// <summary>Cấu hình rút tiền của người đang đăng nhập: số tối thiểu, phí, và lý do hiện chưa rút được (null = rút được)</summary>
        public async Task<ApiResponse<WithdrawalConfigResponse?>> GetConfigAsync(Guid userId)
        {
            var account = await _context.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == userId);
            if (account == null) return Fail<WithdrawalConfigResponse?>(404, "Không tìm thấy tài khoản");
            bool isPlayer = account.RoleId == RoleIds.Player;
            decimal min = isPlayer ? PlayerMinWithdrawal : MinWithdrawal;
            var wallet = await _context.Wallets.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId);
            decimal balance = wallet?.Balance ?? 0;
            string? code = null, reason = null;
            var kyc = await _context.OwnerVerifications.AsNoTracking().Where(v => v.UserId == userId && !v.IsDeleted)
                .OrderByDescending(v => v.CreatedAt).Select(v => v.Status).FirstOrDefaultAsync();
            if (isPlayer && kyc != UserProfileService.Approved)
            { code = "KYC_REQUIRED"; reason = "Bạn cần xác minh danh tính (eKYC) và được Quản trị viên duyệt trước khi rút tiền"; }
            else if (string.IsNullOrWhiteSpace(account.BankAccountNumber))
            { code = "NO_BANK_ACCOUNT"; reason = "Vui lòng lưu tài khoản ngân hàng trước khi rút tiền"; }
            else if (await _context.Facilities.AnyAsync(f => f.OwnerId == userId && !f.IsDeleted && f.IsSuspended))
            { code = "FACILITY_SUSPENDED"; reason = FacilitySuspensionRules.WithdrawalBlockedMessage; }
            else if (await _context.WithdrawalRequests.AnyAsync(w => w.UserId == userId && (w.Status == Pending || w.Status == Processing) && !w.IsDeleted))
            { code = "PENDING_REQUEST"; reason = "Bạn đang có 1 yêu cầu rút tiền chờ xử lý"; }
            else if (balance < 0)
            { code = "NEGATIVE_BALANCE"; reason = "Ví đang âm (còn nợ do hoàn tiền cho khách), chưa thể rút tiền"; }
            else if (balance < min)
            { code = "INSUFFICIENT_BALANCE"; reason = $"Số dư chưa đạt mức rút tối thiểu {min:N0} Điểm"; }
            return new ApiResponse<WithdrawalConfigResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = new WithdrawalConfigResponse
                {
                    MinAmount = min, Fee = isPlayer ? PlayerWithdrawalFee : 0, Balance = balance,
                    CanWithdraw = code == null, BlockedCode = code, BlockedReason = reason
                }
            };
        }

        /// <summary>So tên chủ tài khoản ngân hàng với tên eKYC đã duyệt (bỏ dấu, viết hoa). null = chưa có eKYC</summary>
        private async Task<bool?> HolderMatchesKycAsync(Guid userId, string holder)
        {
            var kycName = await _context.OwnerVerifications.AsNoTracking().Where(v => v.UserId == userId && !v.IsDeleted && v.Status == UserProfileService.Approved)
                .OrderByDescending(v => v.CreatedAt).Select(v => v.FullName).FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(kycName)) return null;
            return NormalizeName(kycName) == NormalizeName(holder);
        }

        private static string NormalizeName(string s)
        {
            var d = s.Trim().ToUpperInvariant().Replace('Đ', 'D').Normalize(System.Text.NormalizationForm.FormD);
            var chars = d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray();
            return string.Join(" ", new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        private static string Mask(string number) => number.Length <= 4 ? number : new string('*', number.Length - 4) + number.Substring(number.Length - 4);

        public async Task<ApiResponse<PagedResponse<WithdrawalResponse>?>> GetMineAsync(Guid userId, int page, int pageSize)
        {
            var filter = new AdminWithdrawalFilterRequest { UserId = userId, Page = page, PageSize = pageSize };
            return await QueryAsync(filter);
        }

        public async Task<ApiResponse<WithdrawalResponse?>> CancelAsync(Guid userId, Guid withdrawalId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            var w = await LockAsync(withdrawalId);
            if (w == null || w.UserId != userId) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(404, "Không tìm thấy yêu cầu rút tiền"); }
            if (w.Status != Pending) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(400, "Chỉ hủy được yêu cầu đang chờ xử lý"); }

            await ReturnToWalletAsync(w, "WITHDRAW_CANCELLED");
            w.Status = Cancelled;
            w.ProcessedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return new ApiResponse<WithdrawalResponse?> { StatusCode = 200, Message = "Đã hủy yêu cầu rút tiền, tiền đã trả lại ví", Data = Map(w, null) };
        }

        public Task<ApiResponse<PagedResponse<WithdrawalResponse>?>> GetAllAsync(AdminWithdrawalFilterRequest filter) => QueryAsync(filter ?? new AdminWithdrawalFilterRequest());

        public async Task<ApiResponse<WithdrawalResponse?>> CompleteAsync(Guid adminId, Guid withdrawalId, CompleteWithdrawalRequest request)
        {
            var reference = request?.BankTransactionRef?.Trim();
            if (string.IsNullOrWhiteSpace(reference) || reference.Length > 100) return Fail<WithdrawalResponse?>(400, "Vui lòng nhập mã giao dịch ngân hàng (tối đa 100 ký tự)");

            using var tx = await _context.Database.BeginTransactionAsync();
            var w = await LockAsync(withdrawalId);
            if (w == null) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(404, "Không tìm thấy yêu cầu rút tiền"); }
            if (w.Status != Pending) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(400, "Yêu cầu đã được xử lý trước đó"); }
            var blocked = await TransferBlockedReasonAsync(w);
            if (blocked != null) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(400, blocked); }
            // Mã giao dịch ngân hàng đã dùng cho yêu cầu khác: dễ là nhập nhầm, tránh xác nhận 1 lần chuyển khoản cho 2 yêu cầu
            if (await _context.WithdrawalRequests.AnyAsync(x => x.Id != w.Id && x.Status == Completed && x.BankTransactionRef == reference))
            {
                await tx.RollbackAsync();
                return Fail<WithdrawalResponse?>(400, $"Mã giao dịch ngân hàng {reference} đã được dùng cho một yêu cầu rút tiền khác");
            }

            await RecordCompletedAsync(w, reference);
            w.ProcessedById = adminId;
            w.ProcessedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            await NotifyCompletedAsync(w);
            return new ApiResponse<WithdrawalResponse?> { StatusCode = 200, Message = "Đã xác nhận chuyển tiền", Data = Map(w, null) };
        }

        /// <summary>
        /// Admin duyệt và chuyển tiền tự động qua PayOS chi hộ (số chuyển = Amount - Fee). Yêu cầu sang PROCESSING, tiền vẫn giữ;
        /// job PayoutStatusWorker hỏi PayOS rồi hoàn tất (ghi sổ như xác nhận tay) hoặc trả tiền lại ví nếu chuyển thất bại.
        /// </summary>
        public async Task<ApiResponse<WithdrawalResponse?>> PayoutAsync(Guid adminId, Guid withdrawalId)
        {
            if (!_payout.IsConfigured) return Fail<WithdrawalResponse?>(503, "Chưa cấu hình PayOS chi hộ, vui lòng chuyển khoản thủ công rồi xác nhận");

            WithdrawalRequest? w;
            using (var tx = await _context.Database.BeginTransactionAsync())
            {
                w = await LockAsync(withdrawalId);
                if (w == null) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(404, "Không tìm thấy yêu cầu rút tiền"); }
                if (w.Status != Pending) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(400, "Yêu cầu đã được xử lý trước đó"); }
                var blocked = await TransferBlockedReasonAsync(w);
                if (blocked != null) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(400, blocked); }
                if (string.IsNullOrWhiteSpace(w.BankBin))
                {
                    await tx.RollbackAsync();
                    return Fail<WithdrawalResponse?>(400, "Yêu cầu chưa có mã BIN ngân hàng nên không chuyển tự động được. Vui lòng chuyển khoản thủ công hoặc từ chối để người rút cập nhật tài khoản ngân hàng");
                }
                // Chuyển trạng thái trước khi gọi PayOS: 2 Admin bấm cùng lúc không tạo được 2 lệnh chi
                w.Status = Processing;
                w.ProcessedById = adminId;
                w.ProcessedAt = DateTimeOffset.UtcNow;
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }

            PayOsPayoutResult result;
            try
            {
                result = await _payout.CreatePayoutAsync(PayoutReference(w.Id), (int)(w.Amount - w.Fee),
                    $"SPORTNEXUS RUT {w.Id.ToString("N")[..8].ToUpperInvariant()}", w.BankBin!, w.BankAccountNumber);
            }
            catch (PayOsPayoutRejectedException ex)
            {
                // PayOS chắc chắn chưa chuyển: trả yêu cầu về chờ xử lý
                await _context.WithdrawalRequests.Where(x => x.Id == w.Id && x.Status == Processing)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, Pending).SetProperty(x => x.ProcessedById, (Guid?)null).SetProperty(x => x.ProcessedAt, (DateTimeOffset?)null));
                return Fail<WithdrawalResponse?>(502, $"PayOS từ chối lệnh chuyển tiền: {ex.Message}. Yêu cầu vẫn đang chờ xử lý");
            }
            catch (Exception ex)
            {
                // Lỗi mạng / hết giờ: chưa rõ PayOS đã nhận chưa, job sẽ tra theo mã tham chiếu
                _logger.LogWarning(ex, "Create PayOS payout for withdrawal {Id} failed, will check later", w.Id);
                return new ApiResponse<WithdrawalResponse?> { StatusCode = 202, Message = "Đã gửi lệnh chuyển tiền, đang chờ PayOS xác nhận", Data = Map(w, null) };
            }

            await _context.WithdrawalRequests.Where(x => x.Id == w.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.PayoutId, result.PayoutId));
            w.PayoutId = result.PayoutId;
            if (result.State != PayOsPayoutState.Processing && await ApplyPayoutResultAsync(w.Id, result, DateTimeOffset.UtcNow))
            {
                var done = await _context.WithdrawalRequests.AsNoTracking().FirstAsync(x => x.Id == w.Id);
                return new ApiResponse<WithdrawalResponse?>
                {
                    StatusCode = 200,
                    Message = done.Status == Completed ? "Đã chuyển tiền thành công qua PayOS" : "PayOS chuyển tiền thất bại, tiền đã trả lại ví người rút",
                    Data = Map(done, null)
                };
            }
            return new ApiResponse<WithdrawalResponse?> { StatusCode = 202, Message = "Đã gửi lệnh chuyển tiền, đang chờ PayOS xác nhận", Data = Map(w, null) };
        }

        /// <summary>Job: hỏi PayOS kết quả các lệnh chi đang PROCESSING; trả về số yêu cầu đã chốt (hoàn tất / thất bại / trả về chờ)</summary>
        public async Task<int> ProcessPayoutsAsync(DateTimeOffset now, System.Threading.CancellationToken ct = default)
        {
            if (!_payout.IsConfigured) return 0;
            var ids = await _context.WithdrawalRequests.AsNoTracking()
                .Where(w => w.Status == Processing && !w.IsDeleted)
                .OrderBy(w => w.ProcessedAt).Select(w => w.Id).Take(50).ToListAsync(ct);
            int count = 0;
            foreach (var id in ids)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var result = await _payout.GetByReferenceAsync(PayoutReference(id));
                    if (await ApplyPayoutResultAsync(id, result, now)) count++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Check PayOS payout for withdrawal {Id} failed", id);
                }
            }
            return count;
        }

        private static string PayoutReference(Guid withdrawalId) => withdrawalId.ToString("N");

        /// <summary>Chốt yêu cầu PROCESSING theo kết quả PayOS. result null = PayOS không có lệnh nào (quá hạn chờ thì trả về PENDING). true = đã chốt</summary>
        private async Task<bool> ApplyPayoutResultAsync(Guid withdrawalId, PayOsPayoutResult? result, DateTimeOffset now)
        {
            if (result?.State == PayOsPayoutState.Processing) return false;
            _context.ChangeTracker.Clear();
            using var tx = await _context.Database.BeginTransactionAsync();
            var w = await LockAsync(withdrawalId);
            if (w == null || w.Status != Processing) { await tx.RollbackAsync(); return false; }

            if (result == null)
            {
                if (w.ProcessedAt > now - PayoutNotFoundGrace) { await tx.RollbackAsync(); return false; }
                w.Status = Pending;
                w.ProcessedById = null;
                w.ProcessedAt = null;
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                _logger.LogWarning("PayOS has no payout for withdrawal {Id}, moved back to PENDING", w.Id);
                return true;
            }

            w.PayoutId ??= result.PayoutId;
            if (result.State == PayOsPayoutState.Succeeded)
            {
                await RecordCompletedAsync(w, result.BankReference ?? $"PAYOS-{result.PayoutId}");
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                await NotifyCompletedAsync(w);
                return true;
            }

            var reason = "Chuyển tiền tự động qua PayOS thất bại" + (string.IsNullOrWhiteSpace(result.Error) ? "" : $": {result.Error}");
            if (reason.Length > 500) reason = reason[..500];
            await ReturnToWalletAsync(w, "WITHDRAW_REJECTED");
            w.Status = Rejected;
            w.RejectReason = reason;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            await NotifyAsync(w.UserId, "Rút tiền không thành công",
                $"Không chuyển được {w.Amount - w.Fee:N0} Điểm về tài khoản {w.BankName} - {w.BankAccountNumber}. {reason}. Tiền đã được trả lại ví, vui lòng kiểm tra lại tài khoản ngân hàng.", w.Id);
            return true;
        }

        /// <summary>Tài khoản bị khóa / có cơ sở tạm ngưng do khiếu nại: không chuyển tiền, Admin từ chối để trả tiền lại ví. null = được chuyển</summary>
        private async Task<string?> TransferBlockedReasonAsync(WithdrawalRequest w)
        {
            if (await _context.Accounts.AnyAsync(a => a.Id == w.UserId && !a.IsActive))
                return "Tài khoản người rút đang bị khóa, không thể xác nhận chuyển tiền. Vui lòng từ chối yêu cầu";
            if (await _context.Facilities.AnyAsync(f => f.OwnerId == w.UserId && !f.IsDeleted && f.IsSuspended))
                return "Người rút có cơ sở đang tạm ngưng do khiếu nại chưa xử lý, không thể xác nhận chuyển tiền. Vui lòng từ chối yêu cầu hoặc xử lý khiếu nại trước";
            return null;
        }

        /// <summary>Ghi sổ đã chuyển tiền: giải phóng tiền giữ, tách số thực chuyển khoản và phí rút tiền (doanh thu nền tảng) thành 2 giao dịch</summary>
        private async Task RecordCompletedAsync(WithdrawalRequest w, string reference)
        {
            var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(w.UserId);
            wallet.FrozenBalance = Math.Max(0, wallet.FrozenBalance - w.Amount);
            _context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.RELEASE, Amount = w.Amount - w.Fee,
                Status = "WITHDRAWN", ReferenceId = w.Id, Note = $"Mã giao dịch ngân hàng: {reference}"
            });
            if (w.Fee > 0)
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.RELEASE, Amount = w.Fee,
                    Status = FeeStatus, ReferenceId = w.Id
                });
            w.Status = Completed;
            w.BankTransactionRef = reference;
        }

        private Task NotifyCompletedAsync(WithdrawalRequest w) => NotifyAsync(w.UserId, "Rút tiền thành công",
            $"Đã chuyển {w.Amount - w.Fee:N0} Điểm về tài khoản {w.BankName} - {w.BankAccountNumber}" + (w.Fee > 0 ? $" (đã trừ phí rút tiền {w.Fee:N0} Điểm)" : "")
            + $". Mã giao dịch: {w.BankTransactionRef}.", w.Id);

        public async Task<ApiResponse<WithdrawalResponse?>> RejectAsync(Guid adminId, Guid withdrawalId, RejectWithdrawalRequest request)
        {
            var reason = request?.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500) return Fail<WithdrawalResponse?>(400, "Vui lòng nhập lý do từ chối (tối đa 500 ký tự)");

            using var tx = await _context.Database.BeginTransactionAsync();
            var w = await LockAsync(withdrawalId);
            if (w == null) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(404, "Không tìm thấy yêu cầu rút tiền"); }
            if (w.Status != Pending) { await tx.RollbackAsync(); return Fail<WithdrawalResponse?>(400, "Yêu cầu đã được xử lý trước đó"); }

            await ReturnToWalletAsync(w, "WITHDRAW_REJECTED");
            w.Status = Rejected;
            w.RejectReason = reason;
            w.ProcessedById = adminId;
            w.ProcessedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            await NotifyAsync(w.UserId, "Yêu cầu rút tiền bị từ chối", $"Yêu cầu rút {w.Amount:N0} Điểm bị từ chối. Lý do: {reason}. Tiền đã được trả lại ví.", w.Id);
            return new ApiResponse<WithdrawalResponse?> { StatusCode = 200, Message = "Đã từ chối yêu cầu, tiền đã trả lại ví", Data = Map(w, null) };
        }

        private async Task ReturnToWalletAsync(WithdrawalRequest w, string status)
        {
            var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(w.UserId);
            wallet.FrozenBalance = Math.Max(0, wallet.FrozenBalance - w.Amount);
            wallet.Balance += w.Amount;
            _context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.REFUND, Amount = w.Amount, Status = status, ReferenceId = w.Id
            });
        }

        private async Task<WithdrawalRequest?> LockAsync(Guid id)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"WithdrawalRequests\" WHERE \"Id\" = {id} FOR UPDATE");
            var w = await _context.WithdrawalRequests.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (w != null) await _context.Entry(w).ReloadAsync();
            return w;
        }

        private async Task<ApiResponse<PagedResponse<WithdrawalResponse>?>> QueryAsync(AdminWithdrawalFilterRequest filter)
        {
            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);
            var query = _context.WithdrawalRequests.AsNoTracking().Where(w => !w.IsDeleted);
            if (filter.UserId.HasValue) query = query.Where(w => w.UserId == filter.UserId.Value);
            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                var status = filter.Status.Trim().ToUpperInvariant();
                if (status is not (Pending or Processing or Completed or Rejected or Cancelled))
                    return Fail<PagedResponse<WithdrawalResponse>?>(400, "status chỉ nhận: PENDING, PROCESSING, COMPLETED, REJECTED, CANCELLED");
                query = query.Where(w => w.Status == status);
            }
            if (!string.IsNullOrWhiteSpace(filter.Keyword))
            {
                var pattern = $"%{filter.Keyword.Trim()}%";
                query = query.Where(w => EF.Functions.ILike(w.User.FullName, pattern) || EF.Functions.ILike(w.BankAccountNumber, pattern) || EF.Functions.ILike(w.User.Email, pattern));
            }
            if (filter.FromDate.HasValue && filter.ToDate.HasValue && filter.FromDate.Value.Date > filter.ToDate.Value.Date)
                return Fail<PagedResponse<WithdrawalResponse>?>(400, "Ngày bắt đầu không được sau ngày kết thúc");
            if (filter.FromDate.HasValue)
            {
                var fromUtc = VietnamTime.StartOfDayUtc(filter.FromDate.Value.Date);
                query = query.Where(w => w.CreatedAt >= fromUtc);
            }
            if (filter.ToDate.HasValue)
            {
                var toUtc = VietnamTime.StartOfDayUtc(filter.ToDate.Value.Date.AddDays(1));
                query = query.Where(w => w.CreatedAt < toUtc);
            }

            int total = await query.CountAsync();
            // Yêu cầu đang chờ xử lý lên trước
            var rows = await query
                .OrderBy(w => w.Status == Pending ? 0 : 1).ThenByDescending(w => w.CreatedAt)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(w => new
                {
                    W = w, w.User.FullName, w.User.Email, w.User.Phone, RoleName = w.User.Role.Name, w.User.IsActive,
                    FacilitySuspended = _context.Facilities.Any(f => f.OwnerId == w.UserId && !f.IsDeleted && f.IsSuspended),
                    KycName = _context.OwnerVerifications.Where(v => v.UserId == w.UserId && !v.IsDeleted && v.Status == UserProfileService.Approved)
                        .OrderByDescending(v => v.CreatedAt).Select(v => v.FullName).FirstOrDefault(),
                    ProcessedByName = _context.Accounts.Where(a => a.Id == w.ProcessedById).Select(a => a.FullName).FirstOrDefault()
                })
                .ToListAsync();
            var items = rows.Select(r =>
            {
                var m = Map(r.W, r.FullName);
                m.Email = r.Email; m.Phone = r.Phone; m.RoleName = r.RoleName; m.UserIsActive = r.IsActive;
                m.FacilitySuspended = r.FacilitySuspended; m.ProcessedByName = r.ProcessedByName;
                m.HolderMatchesKyc = string.IsNullOrWhiteSpace(r.KycName) ? null : NormalizeName(r.KycName) == NormalizeName(r.W.BankAccountHolder);
                return m;
            }).ToList();
            return new ApiResponse<PagedResponse<WithdrawalResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Chưa có yêu cầu rút tiền nào" : "Success",
                Data = new PagedResponse<WithdrawalResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        private static WithdrawalResponse Map(WithdrawalRequest w, string? fullName) => new()
        {
            Id = w.Id, UserId = w.UserId, FullName = fullName, Amount = w.Amount, Fee = w.Fee, NetAmount = w.Amount - w.Fee,
            BankName = w.BankName, BankBin = w.BankBin, BankAccountNumber = w.BankAccountNumber, BankAccountHolder = w.BankAccountHolder,
            Status = w.Status, RejectReason = w.RejectReason, BankTransactionRef = w.BankTransactionRef, PayoutId = w.PayoutId,
            ProcessedAt = w.ProcessedAt, CreatedAt = w.CreatedAt
        };

        private async Task NotifyAsync(Guid userId, string title, string body, Guid id)
        {
            try { await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.Wallet, NotificationReferenceTypes.Wallet, id); }
            catch (Exception ex) { _logger.LogWarning(ex, "Notify withdrawal {Id} failed", id); }
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
