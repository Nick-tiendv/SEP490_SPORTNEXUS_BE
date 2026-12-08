using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

public class WalletServiceTests(DbFixture fx) : TestBase(fx)
{
    IWalletService S => Svc<IWalletService>();

    async Task<string> OrderOf(Guid userId) { await using var db = Db(); return await db.Transactions.Where(t => t.Wallet.UserId == userId && t.Type == TransactionType.DEPOSIT).OrderByDescending(t => t.CreatedAt).Select(t => t.ExternalRef!).FirstAsync(); }

    [Fact, UT("GetMyWalletAsync", 'N', "Ví có 300.000đ khả dụng, 50.000đ đang giữ", "userId", "200 + Balance 300.000, FrozenBalance 50.000")]
    public async Task GetMyWalletAsync_01() { var u = await User(balance: 300_000, frozen: 50_000); var r = await S.GetMyWalletAsync(u.Id); Is(r, 200); Assert.Equal(300_000, r.Data!.Balance); Assert.Equal(50_000, r.Data.FrozenBalance); }

    [Fact, UT("GetMyWalletAsync", 'B', "Người dùng chưa có ví (tài khoản mới)", "userId", "200 + ví mới số dư 0")]
    public async Task GetMyWalletAsync_02()
    {
        var u = await User();
        await using (var db = Db()) { db.Wallets.Remove(await db.Wallets.FirstAsync(w => w.UserId == u.Id)); await db.SaveChangesAsync(); }
        var r = await S.GetMyWalletAsync(u.Id); Is(r, 200); Assert.Equal(0, r.Data!.Balance);
    }

    [Fact, UT("DepositAsync", 'N', "PayOS sẵn sàng", "Amount = 100.000, platform = web", "201 + link thanh toán VietQR; giao dịch DEPOSIT PENDING_PAYMENT", "Đã tạo yêu cầu nạp tiền, vui lòng chuyển khoản theo mã QR trước ...")]
    public async Task DepositAsync_01() { var u = await User(); Is(await S.DepositAsync(u.Id, new() { Amount = 100_000 }), 201, "Đã tạo yêu cầu nạp tiền"); }

    [Fact, UT("DepositAsync", 'B', "PayOS sẵn sàng", "Amount = 9.999", "400", "Số tiền nạp phải là số nguyên từ 10,000 Điểm đến 50,000,000 Điểm")]
    public async Task DepositAsync_02() { var u = await User(); Is(await S.DepositAsync(u.Id, new() { Amount = 9_999 }), 400, "Số tiền nạp"); }

    [Fact, UT("DepositAsync", 'B', "PayOS sẵn sàng", "Amount = 50.000.001", "400", "Số tiền nạp phải là số nguyên từ 10,000 Điểm đến 50,000,000 Điểm")]
    public async Task DepositAsync_03() { var u = await User(); Is(await S.DepositAsync(u.Id, new() { Amount = 50_000_001 }), 400); }

    [Fact, UT("DepositAsync", 'A', "PayOS sẵn sàng", "Amount = 10.000,5 (không nguyên)", "400", "Số tiền nạp phải là số nguyên ...")]
    public async Task DepositAsync_04() { var u = await User(); Is(await S.DepositAsync(u.Id, new() { Amount = 10_000.5m }), 400); }

    [Fact, UT("DepositAsync", 'A', "PayOS sẵn sàng", "platform = \"desktop\"", "400", "platform không hợp lệ, chỉ nhận \"web\" hoặc \"mobile\".")]
    public async Task DepositAsync_05() { var u = await User(); Is(await S.DepositAsync(u.Id, new() { Amount = 100_000, Platform = "desktop" }), 400, "platform"); }

    [Fact, UT("DepositAsync", 'A', "PayOS sẵn sàng", "returnUrl = \"abc\"", "400", "returnUrl không hợp lệ.")]
    public async Task DepositAsync_06() { var u = await User(); Is(await S.DepositAsync(u.Id, new() { Amount = 100_000, ReturnUrl = "abc" }), 400, "returnUrl"); }

    [Fact, UT("DepositAsync", 'A', "PayOS lỗi kết nối", "Amount = 100.000", "502", "Không tạo được link thanh toán, vui lòng thử lại sau")]
    public async Task DepositAsync_07() { var u = await User(); Fakes.PayOs.Fail = true; try { Is(await S.DepositAsync(u.Id, new() { Amount = 100_000 }), 502); } finally { Fakes.PayOs.Fail = false; } }

    [Fact, UT("DepositAsync", 'A', "PayOS chưa cấu hình", "Amount = 100.000", "503", "Chức năng nạp tiền tạm thời chưa sẵn sàng")]
    public async Task DepositAsync_08() { var u = await User(); Fakes.PayOs.IsConfigured = false; try { Is(await S.DepositAsync(u.Id, new() { Amount = 100_000 }), 503); } finally { Fakes.PayOs.IsConfigured = true; } }

    [Fact, UT("GetDepositAsync", 'N', "Đã tạo yêu cầu nạp", "orderCode", "200 + trạng thái PENDING")]
    public async Task GetDepositAsync_01() { var u = await User(); await S.DepositAsync(u.Id, new() { Amount = 100_000 }); Is(await S.GetDepositAsync(u.Id, await OrderOf(u.Id)), 200); }

    [Fact, UT("GetDepositAsync", 'A', "Yêu cầu nạp của người khác", "orderCode của người khác", "404", "Không tìm thấy yêu cầu nạp tiền")]
    public async Task GetDepositAsync_02() { var a = await User(); var b = await User(); await S.DepositAsync(a.Id, new() { Amount = 100_000 }); Is(await S.GetDepositAsync(b.Id, await OrderOf(a.Id)), 404); }

    [Fact, UT("GetDepositAsync", 'A', "", "orderCode không tồn tại", "404", "Không tìm thấy yêu cầu nạp tiền")]
    public async Task GetDepositAsync_03() { var u = await User(); Is(await S.GetDepositAsync(u.Id, "123"), 404); }

    [Fact, UT("CancelDepositAsync", 'N', "Yêu cầu nạp đang PENDING", "orderCode", "200; giao dịch CANCELLED", "Đã hủy yêu cầu nạp tiền")]
    public async Task CancelDepositAsync_01() { var u = await User(); await S.DepositAsync(u.Id, new() { Amount = 100_000 }); Is(await S.CancelDepositAsync(u.Id, await OrderOf(u.Id)), 200); }

    [Fact, UT("CancelDepositAsync", 'A', "Yêu cầu nạp đã hủy", "Hủy lần 2", "400", "Không có yêu cầu nạp tiền đang chờ thanh toán")]
    public async Task CancelDepositAsync_02() { var u = await User(); await S.DepositAsync(u.Id, new() { Amount = 100_000 }); var o = await OrderOf(u.Id); await S.CancelDepositAsync(u.Id, o); Is(await S.CancelDepositAsync(u.Id, o), 400); }

    [Fact, UT("ExpirePendingDepositsAsync", 'N', "Yêu cầu nạp PENDING đã quá hạn thanh toán", "now = 1 ngày sau", "Số giao dịch hết hạn >= 1 (trạng thái EXPIRED)")]
    public async Task ExpirePendingDepositsAsync_01() { var u = await User(); await S.DepositAsync(u.Id, new() { Amount = 100_000 }); Assert.True(await S.ExpirePendingDepositsAsync(Now.AddDays(1)) >= 1); }

    [Fact, UT("ExpirePendingDepositsAsync", 'B', "Yêu cầu nạp PENDING còn hạn", "now", "Không có giao dịch nào của người này bị hết hạn")]
    public async Task ExpirePendingDepositsAsync_02()
    {
        var u = await User(); await S.DepositAsync(u.Id, new() { Amount = 100_000 });
        await S.ExpirePendingDepositsAsync(Now);
        await using var db = Db();
        Assert.Equal("PENDING_PAYMENT", (await db.Transactions.FirstAsync(t => t.Wallet.UserId == u.Id)).Status);
    }

    async Task<Guid> Tx(Account u, TransactionType type, decimal amount, string status = "SUCCESS")
    {
        await using var db = Db();
        var w = await db.Wallets.FirstAsync(x => x.UserId == u.Id);
        var t = new Transaction { Id = Guid.NewGuid(), WalletId = w.Id, Type = type, Amount = amount, Status = status };
        db.Add(t); await db.SaveChangesAsync(); return t.Id;
    }

    [Fact, UT("GetMyTransactionAsync", 'N', "Người dùng có giao dịch nạp tiền", "transactionId", "200 + chi tiết giao dịch")]
    public async Task GetMyTransactionAsync_01() { var u = await User(); var id = await Tx(u, TransactionType.DEPOSIT, 100_000); Is(await S.GetMyTransactionAsync(u.Id, id), 200); }

    [Fact, UT("GetMyTransactionAsync", 'A', "Giao dịch của người khác", "transactionId", "404", "Không tìm thấy giao dịch")]
    public async Task GetMyTransactionAsync_02() { var a = await User(); var b = await User(); var id = await Tx(a, TransactionType.DEPOSIT, 100_000); Is(await S.GetMyTransactionAsync(b.Id, id), 404); }

    [Fact, UT("GetMyTransactionsAsync", 'N', "Người dùng có 2 giao dịch (DEPOSIT, REFUND)", "Type = DEPOSIT", "200 + 1 giao dịch", "Success")]
    public async Task GetMyTransactionsAsync_01() { var u = await User(); await Tx(u, TransactionType.DEPOSIT, 100_000); await Tx(u, TransactionType.REFUND, 50_000); var r = await S.GetMyTransactionsAsync(u.Id, new() { Type = "DEPOSIT" }); Is(r, 200); Assert.Equal(1, r.Data!.TotalItems); }

    [Fact, UT("GetMyTransactionsAsync", 'A', "", "Type = \"BONUS\"", "400", "type chỉ nhận: ...")]
    public async Task GetMyTransactionsAsync_02() { var u = await User(); Is(await S.GetMyTransactionsAsync(u.Id, new() { Type = "BONUS" }), 400); }

    [Fact, UT("GetMyTransactionsAsync", 'B', "Người dùng chưa có giao dịch", "Không lọc", "200 + rỗng", "Chưa có giao dịch nào")]
    public async Task GetMyTransactionsAsync_03() { var u = await User(); Is(await S.GetMyTransactionsAsync(u.Id, new()), 200, "Chưa có giao dịch"); }

    [Fact, UT("GetMyTransactionsAsync", 'A', "", "From sau To", "400", "Ngày bắt đầu không được sau ngày kết thúc")]
    public async Task GetMyTransactionsAsync_04() { var u = await User(); Is(await S.GetMyTransactionsAsync(u.Id, new() { From = DateTime.Today, To = DateTime.Today.AddDays(-2) }), 400); }

    [Fact, UT("GetOwnerEarningsAsync", 'N', "Chủ sân đã nhận tiền quyết toán", "30 ngày gần nhất", "200 + tổng thu nhập, theo ngày / cơ sở")]
    public async Task GetOwnerEarningsAsync_01() { var o = await Owner(); await Tx(o, TransactionType.PAYOUT, 95_000); Is(await S.GetOwnerEarningsAsync(o.Id, DateTime.Today.AddDays(-29), DateTime.Today), 200); }

    [Fact, UT("GetOwnerEarningsAsync", 'A', "", "from sau to", "400", "Ngày bắt đầu không được sau ngày kết thúc")]
    public async Task GetOwnerEarningsAsync_02() { var o = await Owner(); Is(await S.GetOwnerEarningsAsync(o.Id, DateTime.Today, DateTime.Today.AddDays(-1)), 400); }

    [Fact, UT("GetOwnerEarningsAsync", 'B', "", "Khoảng 367 ngày", "400", "Chỉ xem được tối đa 366 ngày mỗi lần")]
    public async Task GetOwnerEarningsAsync_03() { var o = await Owner(); Is(await S.GetOwnerEarningsAsync(o.Id, DateTime.Today.AddDays(-366), DateTime.Today), 400, "366"); }
}

public class PaymentServiceTests(DbFixture fx) : TestBase(fx)
{
    IPaymentService S => Svc<IPaymentService>();

    async Task<(Account u, string order)> Pending(decimal amount = 100_000)
    {
        var u = await User();
        Is(await Svc<IWalletService>().DepositAsync(u.Id, new() { Amount = amount }), 201);
        await using var db = Db();
        return (u, await db.Transactions.Where(t => t.Wallet.UserId == u.Id).Select(t => t.ExternalRef!).FirstAsync());
    }
    static string Hook(string order, decimal amount, string code = "00") => $"{{\"code\":\"00\",\"data\":{{\"orderCode\":{order},\"amount\":{amount},\"code\":\"{code}\"}},\"signature\":\"sig\"}}";

    [Fact, UT("ProcessPayOsWebhookAsync", 'N', "Có yêu cầu nạp 100.000đ đang chờ", "Webhook đúng chữ ký, code = 00, amount = 100.000", "200; ví +100.000đ, giao dịch SUCCESS", "Đã cộng tiền vào ví")]
    public async Task ProcessPayOsWebhookAsync_01() { var (u, o) = await Pending(); Is(await S.ProcessPayOsWebhookAsync(Hook(o, 100_000)), 200, "Đã cộng tiền"); Assert.Equal(100_000, (await WalletOf(u.Id))[0]); }

    [Fact, UT("ProcessPayOsWebhookAsync", 'A', "Webhook đã xử lý", "Gửi lại cùng webhook", "200; không cộng tiền lần 2", "Giao dịch đã được xử lý trước đó")]
    public async Task ProcessPayOsWebhookAsync_02() { var (u, o) = await Pending(); await S.ProcessPayOsWebhookAsync(Hook(o, 100_000)); Is(await S.ProcessPayOsWebhookAsync(Hook(o, 100_000)), 200, "đã được xử lý"); Assert.Equal(100_000, (await WalletOf(u.Id))[0]); }

    [Fact, UT("ProcessPayOsWebhookAsync", 'A', "Có yêu cầu nạp", "Sai chữ ký", "400", "Sai chữ ký webhook")]
    public async Task ProcessPayOsWebhookAsync_03() { var (_, o) = await Pending(); Fakes.PayOs.ValidSignature = false; try { Is(await S.ProcessPayOsWebhookAsync(Hook(o, 100_000)), 400, "chữ ký"); } finally { Fakes.PayOs.ValidSignature = true; } }

    [Fact, UT("ProcessPayOsWebhookAsync", 'A', "Có yêu cầu nạp 100.000đ", "amount = 10.000 (không khớp)", "400; không cộng tiền", "Số tiền không khớp với giao dịch nạp")]
    public async Task ProcessPayOsWebhookAsync_04() { var (u, o) = await Pending(); Is(await S.ProcessPayOsWebhookAsync(Hook(o, 10_000)), 400, "không khớp"); Assert.Equal(0, (await WalletOf(u.Id))[0]); }

    [Fact, UT("ProcessPayOsWebhookAsync", 'A', "Có yêu cầu nạp", "code = \"01\" (chưa thanh toán)", "200; không cộng tiền", "Giao dịch chưa thành công")]
    public async Task ProcessPayOsWebhookAsync_05() { var (u, o) = await Pending(); Is(await S.ProcessPayOsWebhookAsync(Hook(o, 100_000, "01")), 200, "chưa thành công"); Assert.Equal(0, (await WalletOf(u.Id))[0]); }

    [Fact, UT("ProcessPayOsWebhookAsync", 'B', "", "orderCode không có trong hệ thống (webhook thử của PayOS)", "200, bỏ qua", "Không có giao dịch tương ứng, bỏ qua")]
    public async Task ProcessPayOsWebhookAsync_06() => Is(await S.ProcessPayOsWebhookAsync(Hook("123", 10_000)), 200, "bỏ qua");

    [Fact, UT("ProcessPayOsWebhookAsync", 'A', "", "Body không phải JSON", "400", "Dữ liệu webhook không hợp lệ")]
    public async Task ProcessPayOsWebhookAsync_07() => Is(await S.ProcessPayOsWebhookAsync("not-json"), 400);

    [Fact, UT("ProcessPayOsWebhookAsync", 'N', "Yêu cầu nạp đã bị người dùng hủy nhưng tiền vẫn về", "Webhook code = 00", "200; vẫn cộng tiền (tránh mất tiền khách)", "Đã cộng tiền vào ví")]
    public async Task ProcessPayOsWebhookAsync_08() { var (u, o) = await Pending(); await Svc<IWalletService>().CancelDepositAsync(u.Id, o); Is(await S.ProcessPayOsWebhookAsync(Hook(o, 100_000)), 200, "Đã cộng"); Assert.Equal(100_000, (await WalletOf(u.Id))[0]); }
}

public class WithdrawalServiceTests(DbFixture fx) : TestBase(fx)
{
    IWithdrawalService S => Svc<IWithdrawalService>();
    static BankAccountRequest Bank => new() { BankName = "Vietcombank", BankBin = "970436", BankAccountNumber = "0123456789", BankAccountHolder = "NGUYEN VAN A" };
    async Task<Account> Ready(decimal balance = 500_000) { var u = await User("Owner", balance); Is(await S.UpdateBankAccountAsync(u.Id, Bank), 200); return u; }
    async Task<Guid> Requested(Account u, decimal amount = 100_000) => (await S.CreateAsync(u.Id, new() { Amount = amount })).Data!.Id;
    async Task<Account> PlayerReady(decimal balance = 500_000, string? kyc = UserProfileService.Approved)
    {
        var u = await User(balance: balance);
        if (kyc != null) await Verify(u, kyc);
        Is(await S.UpdateBankAccountAsync(u.Id, Bank), 200);
        return u;
    }
    /// <summary>Người chơi đã eKYC, ví nạp 300.000 qua webhook (số dư khớp sổ giao dịch để đối soát)</summary>
    async Task<Account> FundedPlayer()
    {
        var u = await PlayerReady(0);
        Is(await Svc<IWalletService>().DepositAsync(u.Id, new() { Amount = 300_000 }), 201);
        await using var db = Db();
        var o = await db.Transactions.Where(t => t.Wallet.UserId == u.Id).Select(t => t.ExternalRef).FirstAsync();
        Is(await Svc<IPaymentService>().ProcessPayOsWebhookAsync($"{{\"data\":{{\"orderCode\":{o},\"amount\":300000,\"code\":\"00\"}},\"signature\":\"s\"}}"), 200);
        return u;
    }
    async Task<Dictionary<string, decimal>> ReleasesOf(Guid withdrawalId)
    {
        await using var db = Db();
        return await db.Transactions.Where(t => t.ReferenceId == withdrawalId && t.Type == TransactionType.RELEASE).ToDictionaryAsync(t => t.Status, t => t.Amount);
    }
    async Task AssertReconciled(Guid userId) => Assert.Equal(0, (await Svc<IWalletReconciliationService>().ReconcileAsync(userId, true)).Data!.MismatchedWallets);

    [Fact, UT("GetBankAccountAsync", 'N', "Đã lưu tài khoản ngân hàng", "userId", "200 + thông tin ngân hàng", "Success")]
    public async Task GetBankAccountAsync_01() { var u = await Ready(); var r = await S.GetBankAccountAsync(u.Id); Is(r, 200, "Success"); Assert.Equal("0123456789", r.Data!.BankAccountNumber); }

    [Fact, UT("GetBankAccountAsync", 'B', "Chưa lưu tài khoản ngân hàng", "userId", "200", "Chưa lưu tài khoản ngân hàng")]
    public async Task GetBankAccountAsync_02() { var u = await User(); Is(await S.GetBankAccountAsync(u.Id), 200, "Chưa lưu"); }

    [Fact, UT("GetBankAccountAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task GetBankAccountAsync_03() => Is(await S.GetBankAccountAsync(Guid.NewGuid()), 404);

    [Fact, UT("UpdateBankAccountAsync", 'N', "Tài khoản tồn tại", "Tên ngân hàng, STK 10 số, chủ TK", "200", "Đã lưu tài khoản ngân hàng")]
    public async Task UpdateBankAccountAsync_01() { var u = await User(); Is(await S.UpdateBankAccountAsync(u.Id, Bank), 200); }

    [Fact, UT("UpdateBankAccountAsync", 'B', "Tài khoản tồn tại", "STK 5 chữ số", "400", "Số tài khoản chỉ gồm 6 đến 20 chữ số")]
    public async Task UpdateBankAccountAsync_02() { var u = await User(); var b = Bank; b.BankAccountNumber = "12345"; Is(await S.UpdateBankAccountAsync(u.Id, b), 400, "6 đến 20"); }

    [Fact, UT("UpdateBankAccountAsync", 'A', "Tài khoản tồn tại", "STK có chữ cái", "400", "Số tài khoản chỉ gồm 6 đến 20 chữ số")]
    public async Task UpdateBankAccountAsync_03() { var u = await User(); var b = Bank; b.BankAccountNumber = "12345abc"; Is(await S.UpdateBankAccountAsync(u.Id, b), 400); }

    [Fact, UT("UpdateBankAccountAsync", 'A', "Tài khoản tồn tại", "BankName rỗng", "400", "Vui lòng nhập tên ngân hàng (tối đa 100 ký tự)")]
    public async Task UpdateBankAccountAsync_04() { var u = await User(); var b = Bank; b.BankName = ""; Is(await S.UpdateBankAccountAsync(u.Id, b), 400, "tên ngân hàng"); }

    [Fact, UT("UpdateBankAccountAsync", 'A', "Tài khoản tồn tại", "Chủ tài khoản rỗng", "400", "Vui lòng nhập tên chủ tài khoản (tối đa 100 ký tự)")]
    public async Task UpdateBankAccountAsync_05() { var u = await User(); var b = Bank; b.BankAccountHolder = " "; Is(await S.UpdateBankAccountAsync(u.Id, b), 400, "chủ tài khoản"); }

    [Fact, UT("CreateAsync", 'N', "Ví 500.000đ, đã lưu tài khoản ngân hàng", "Amount = 100.000", "201; ví 400.000 khả dụng + 100.000 giữ", "Đã gửi yêu cầu rút tiền, vui lòng chờ Quản trị viên xử lý")]
    public async Task CreateAsync_01() { var u = await Ready(); Is(await S.CreateAsync(u.Id, new() { Amount = 100_000 }), 201); Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(u.Id)); }

    [Fact, UT("CreateAsync", 'B', "Đã lưu tài khoản ngân hàng", "Amount = 49.999", "400", "Số tiền rút phải là số nguyên, tối thiểu 50,000 Điểm")]
    public async Task CreateAsync_02() { var u = await Ready(); Is(await S.CreateAsync(u.Id, new() { Amount = 49_999 }), 400, "tối thiểu"); }

    [Fact, UT("CreateAsync", 'B', "Ví đúng 50.000đ", "Amount = 50.000", "201 (biên dưới hợp lệ)", "Đã gửi yêu cầu rút tiền")]
    public async Task CreateAsync_03() { var u = await Ready(50_000); Is(await S.CreateAsync(u.Id, new() { Amount = 50_000 }), 201); }

    [Fact, UT("CreateAsync", 'A', "Chưa lưu tài khoản ngân hàng", "Amount = 100.000", "400", "Vui lòng lưu tài khoản ngân hàng trước khi rút tiền")]
    public async Task CreateAsync_04() { var u = await User("Owner", 500_000); Is(await S.CreateAsync(u.Id, new() { Amount = 100_000 }), 400, "lưu tài khoản ngân hàng"); }

    [Fact, UT("CreateAsync", 'A', "Người chơi chưa gửi hồ sơ eKYC, ví 500.000 Điểm, đã lưu tài khoản ngân hàng", "Amount = 200.000", "403; ví không đổi", "Bạn cần xác minh danh tính (eKYC) và được Quản trị viên duyệt trước khi rút tiền")]
    public async Task CreateAsync_04b() { var u = await PlayerReady(kyc: null); Is(await S.CreateAsync(u.Id, new() { Amount = 200_000 }), 403, "eKYC"); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id)); }

    [Fact, UT("CreateAsync", 'A', "Người chơi có hồ sơ eKYC đang chờ duyệt", "Amount = 200.000", "403; ví không đổi", "Bạn cần xác minh danh tính (eKYC) ...")]
    public async Task CreateAsync_04c() { var u = await PlayerReady(kyc: UserProfileService.Pending); Is(await S.CreateAsync(u.Id, new() { Amount = 200_000 }), 403, "eKYC"); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id)); }

    [Fact, UT("CreateAsync", 'B', "Người chơi đã eKYC", "Amount = 199.999", "400; ví không đổi", "Số tiền rút phải là số nguyên, tối thiểu 200,000 Điểm")]
    public async Task CreateAsync_04d() { var u = await PlayerReady(); Is(await S.CreateAsync(u.Id, new() { Amount = 199_999 }), 400, "tối thiểu 200"); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id)); }

    [Fact, UT("CreateAsync", 'B', "Người chơi đã eKYC, ví 500.000 Điểm", "Amount = 200.000", "201; Amount 200.000, Fee 5.000, NetAmount 195.000; ví 300.000 khả dụng + 200.000 giữ", "Đã gửi yêu cầu rút tiền ... thực nhận 195,000 Điểm")]
    public async Task CreateAsync_04e()
    {
        var u = await PlayerReady();
        var r = await S.CreateAsync(u.Id, new() { Amount = 200_000 }); Is(r, 201, "thực nhận");
        Assert.Equal(200_000m, r.Data!.Amount); Assert.Equal(5_000m, r.Data.Fee); Assert.Equal(195_000m, r.Data.NetAmount);
        Assert.Equal(new[] { 300_000m, 200_000m }, await WalletOf(u.Id));
    }

    [Fact, UT("CreateAsync", 'N', "Chủ sân, ví 500.000 Điểm", "Amount = 100.000", "201; không mất phí: Fee 0, NetAmount 100.000")]
    public async Task CreateAsync_04f() { var u = await Ready(); var r = await S.CreateAsync(u.Id, new() { Amount = 100_000 }); Is(r, 201); Assert.Equal(0m, r.Data!.Fee); Assert.Equal(100_000m, r.Data.NetAmount); }

    [Fact, UT("CreateAsync", 'A', "Tài khoản Admin", "Amount = 200.000", "403", "Chỉ chủ sân và người chơi được rút tiền")]
    public async Task CreateAsync_04g() { var a = await User("Admin", 500_000); Is(await S.UpdateBankAccountAsync(a.Id, Bank), 200); Is(await S.CreateAsync(a.Id, new() { Amount = 200_000 }), 403); }

    [Fact, UT("CreateAsync", 'A', "Đang có 1 yêu cầu chờ xử lý", "Tạo thêm yêu cầu", "400", "Bạn đang có 1 yêu cầu rút tiền chờ xử lý")]
    public async Task CreateAsync_05() { var u = await Ready(); await Requested(u); Is(await S.CreateAsync(u.Id, new() { Amount = 50_000 }), 400, "chờ xử lý"); }

    [Fact, UT("CreateAsync", 'B', "Ví 100.000đ", "Amount = 100.001đ... (số nguyên lớn hơn số dư: 150.000)", "400", "Số dư không đủ (hiện có 100,000 Điểm)")]
    public async Task CreateAsync_06() { var u = await Ready(100_000); Is(await S.CreateAsync(u.Id, new() { Amount = 150_000 }), 400, "Số dư không đủ"); }

    [Fact, UT("CreateAsync", 'A', "Ví đang âm -10.000đ", "Amount = 50.000", "400", "Ví đang âm (còn nợ do hoàn tiền cho khách), chưa thể rút tiền")]
    public async Task CreateAsync_07() { var u = await Ready(-10_000); Is(await S.CreateAsync(u.Id, new() { Amount = 50_000 }), 400, "Ví đang âm"); }

    [Fact, UT("CreateAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task CreateAsync_08() => Is(await S.CreateAsync(Guid.NewGuid(), new() { Amount = 100_000 }), 404);

    [Fact, UT("GetMineAsync", 'N', "Có 1 yêu cầu rút tiền", "page 1", "200 + 1 yêu cầu")]
    public async Task GetMineAsync_01() { var u = await Ready(); await Requested(u); var r = await S.GetMineAsync(u.Id, 1, 20); Is(r, 200); Assert.Equal(1, r.Data!.TotalItems); }

    [Fact, UT("GetMineAsync", 'B', "Chưa có yêu cầu nào", "page 1", "200 + rỗng")]
    public async Task GetMineAsync_02() { var u = await Ready(); var r = await S.GetMineAsync(u.Id, 1, 20); Is(r, 200); Assert.Empty(r.Data!.Items); }

    [Fact, UT("CancelAsync", 'N', "Yêu cầu đang chờ xử lý", "withdrawalId", "200; tiền trả lại ví khả dụng", "Đã hủy yêu cầu rút tiền, tiền đã trả lại ví")]
    public async Task CancelAsync_01() { var u = await Ready(); var id = await Requested(u); Is(await S.CancelAsync(u.Id, id), 200); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id)); }

    [Fact, UT("CancelAsync", 'A', "Yêu cầu của người khác", "withdrawalId", "404", "Không tìm thấy yêu cầu rút tiền")]
    public async Task CancelAsync_02() { var u = await Ready(); var id = await Requested(u); var x = await User(); Is(await S.CancelAsync(x.Id, id), 404); }

    [Fact, UT("CancelAsync", 'A', "Yêu cầu đã được Admin xử lý", "withdrawalId", "400", "Chỉ hủy được yêu cầu đang chờ xử lý")]
    public async Task CancelAsync_03() { var u = await Ready(); var id = await Requested(u); var a = await User("Admin"); await S.CompleteAsync(a.Id, id, new() { BankTransactionRef = Uniq("FT") }); Is(await S.CancelAsync(u.Id, id), 400, "đang chờ xử lý"); }

    [Fact, UT("GetAllAsync", 'N', "Có yêu cầu PENDING", "Status = PENDING", "200 + danh sách yêu cầu chờ")]
    public async Task GetAllAsync_01() { var u = await Ready(); await Requested(u); var r = await S.GetAllAsync(new() { Status = "PENDING", UserId = u.Id }); Is(r, 200); Assert.Equal(1, r.Data!.TotalItems); }

    [Fact, UT("GetAllAsync", 'A', "", "Status = \"DONE\"", "400", "status chỉ nhận: ...")]
    public async Task GetAllAsync_02() => Is(await S.GetAllAsync(new() { Status = "DONE" }), 400);

    [Fact, UT("CompleteAsync", 'N', "Yêu cầu 100.000đ đang chờ", "BankTransactionRef = \"FT123\"", "200; tiền giữ bị trừ, giao dịch WITHDRAW thành công", "Đã xác nhận chuyển tiền")]
    public async Task CompleteAsync_01() { var u = await Ready(); var id = await Requested(u); var a = await User("Admin"); Is(await S.CompleteAsync(a.Id, id, new() { BankTransactionRef = "FT123" }), 200); Assert.Equal(new[] { 400_000m, 0m }, await WalletOf(u.Id)); }

    [Fact, UT("CompleteAsync", 'A', "Yêu cầu đang chờ", "BankTransactionRef rỗng", "400", "Vui lòng nhập mã giao dịch ngân hàng (tối đa 100 ký tự)")]
    public async Task CompleteAsync_02() { var u = await Ready(); var id = await Requested(u); var a = await User("Admin"); Is(await S.CompleteAsync(a.Id, id, new() { BankTransactionRef = "" }), 400); }

    [Fact, UT("CompleteAsync", 'A', "Yêu cầu đã hoàn tất", "Hoàn tất lần 2", "400", "Yêu cầu đã được xử lý trước đó")]
    public async Task CompleteAsync_03() { var u = await Ready(); var id = await Requested(u); var a = await User("Admin"); await S.CompleteAsync(a.Id, id, new() { BankTransactionRef = Uniq("FT") }); Is(await S.CompleteAsync(a.Id, id, new() { BankTransactionRef = Uniq("FT") }), 400, "đã được xử lý"); }

    [Fact, UT("CompleteAsync", 'A', "", "withdrawalId không tồn tại", "404", "Không tìm thấy yêu cầu rút tiền")]
    public async Task CompleteAsync_04() { var a = await User("Admin"); Is(await S.CompleteAsync(a.Id, Guid.NewGuid(), new() { BankTransactionRef = "FT1" }), 404); }

    [Fact, UT("RejectAsync", 'N', "Yêu cầu đang chờ", "Reason = \"Sai tên chủ TK\"", "200; tiền trả lại ví", "Đã từ chối yêu cầu, tiền đã trả lại ví")]
    public async Task RejectAsync_01() { var u = await Ready(); var id = await Requested(u); var a = await User("Admin"); Is(await S.RejectAsync(a.Id, id, new() { Reason = "Sai tên chủ TK" }), 200); Assert.Equal(new[] { 500_000m, 0m }, await WalletOf(u.Id)); }

    [Fact, UT("CompleteAsync", 'N', "Người chơi đã eKYC nạp 300.000, yêu cầu rút 200.000 đang chờ", "BankTransactionRef = \"FT777\"", "200; ví 100.000 khả dụng + 0 giữ; RELEASE WITHDRAWN 195.000 + RELEASE WITHDRAW_FEE 5.000; đối soát khớp; doanh thu Admin có phí rút tiền", "Đã xác nhận chuyển tiền")]
    public async Task CompleteAsync_05()
    {
        var u = await FundedPlayer(); var id = await Requested(u, 200_000);
        await AssertReconciled(u.Id);
        var a = await User("Admin");
        var r = await S.CompleteAsync(a.Id, id, new() { BankTransactionRef = "FT777" }); Is(r, 200);
        Assert.Equal(195_000m, r.Data!.NetAmount);
        Assert.Equal(new[] { 100_000m, 0m }, await WalletOf(u.Id));
        var releases = await ReleasesOf(id);
        Assert.Equal(195_000m, releases["WITHDRAWN"]); Assert.Equal(5_000m, releases[WithdrawalService.FeeStatus]);
        await AssertReconciled(u.Id);
        var stats = await Svc<IAdminWalletService>().GetStatisticsAsync(VietnamTime.Today, VietnamTime.Today);
        Assert.True(stats.Data!.WithdrawalFeeRevenue >= 5_000m);
        var revenue = await Svc<IAdminDashboardService>().GetRevenueStatsAsync(new() { FromDate = VietnamTime.Today, ToDate = VietnamTime.Today });
        Assert.Equal(stats.Data.WithdrawalFeeRevenue, revenue.Data!.RevenueBySource.Single(s => s.Source == RevenueStats.SourceWithdrawalFee).Revenue);
    }

    [Fact, UT("CompleteAsync", 'N', "Chủ sân yêu cầu rút 100.000 đang chờ", "BankTransactionRef = \"FT1\"", "200; chỉ 1 RELEASE WITHDRAWN 100.000, không có phí")]
    public async Task CompleteAsync_06() { var u = await Ready(); var id = await Requested(u); var a = await User("Admin"); Is(await S.CompleteAsync(a.Id, id, new() { BankTransactionRef = "FT1" }), 200); Assert.Equal(new Dictionary<string, decimal> { ["WITHDRAWN"] = 100_000m }, await ReleasesOf(id)); }

    [Fact, UT("UpdateBankAccountAsync", 'A', "Tài khoản tồn tại", "BankBin = \"97043\" (5 chữ số)", "400", "Mã BIN ngân hàng gồm 6 chữ số")]
    public async Task UpdateBankAccountAsync_06() { var u = await User(); var b = Bank; b.BankBin = "97043"; Is(await S.UpdateBankAccountAsync(u.Id, b), 400, "BIN"); }

    [Fact, UT("PayoutAsync", 'N', "Người chơi đã eKYC nạp 300.000, yêu cầu rút 200.000 đang chờ; PayOS nhận lệnh (PROCESSING) rồi báo thành công", "withdrawalId; job ProcessPayoutsAsync", "202 PROCESSING, tiền vẫn giữ; sau job: COMPLETED, ví 100.000 + 0 giữ, RELEASE WITHDRAWN 195.000 + phí 5.000, mã GD ngân hàng của PayOS; đối soát khớp", "Đã gửi lệnh chuyển tiền, đang chờ PayOS xác nhận")]
    public async Task PayoutAsync_01()
    {
        var u = await FundedPlayer(); var id = await Requested(u, 200_000); var a = await User("Admin");
        var r = await S.PayoutAsync(a.Id, id); Is(r, 202, "đang chờ PayOS");
        Assert.Equal(WithdrawalService.Processing, r.Data!.Status);
        Assert.Equal(195_000m, r.Data.NetAmount);
        Assert.Equal(new[] { 100_000m, 200_000m }, await WalletOf(u.Id));
        await AssertReconciled(u.Id);

        Fakes.Payout.Set(id, PayOsPayoutState.Succeeded, "FT999");
        Assert.True(await S.ProcessPayoutsAsync(Now) >= 1);
        var w = (await S.GetMineAsync(u.Id, 1, 20)).Data!.Items.Single();
        Assert.Equal(WithdrawalService.Completed, w.Status); Assert.Equal("FT999", w.BankTransactionRef); Assert.Equal("po-" + FakePayOsPayout.Ref(id), w.PayoutId);
        Assert.Equal(new[] { 100_000m, 0m }, await WalletOf(u.Id));
        var releases = await ReleasesOf(id);
        Assert.Equal(195_000m, releases["WITHDRAWN"]); Assert.Equal(5_000m, releases[WithdrawalService.FeeStatus]);
        await AssertReconciled(u.Id);
    }

    [Fact, UT("PayoutAsync", 'N', "Chủ sân yêu cầu rút 100.000 đang chờ; PayOS chuyển xong ngay", "withdrawalId", "200 COMPLETED; ví 400.000 + 0 giữ", "Đã chuyển tiền thành công qua PayOS")]
    public async Task PayoutAsync_02()
    {
        var u = await Ready(); var id = await Requested(u); var a = await User("Admin");
        Fakes.Payout.OnCreate[FakePayOsPayout.Ref(id)] = PayOsPayoutState.Succeeded;
        var r = await S.PayoutAsync(a.Id, id); Is(r, 200, "thành công");
        Assert.Equal(WithdrawalService.Completed, r.Data!.Status);
        Assert.Equal(new[] { 400_000m, 0m }, await WalletOf(u.Id));
    }

    [Fact, UT("ProcessPayoutsAsync", 'A', "Người chơi nạp 300.000, rút 200.000 đang chuyển qua PayOS", "PayOS báo FAILED \"Sai số tài khoản\"", "REJECTED kèm lý do; trả lại đủ 200.000: ví 300.000 + 0 giữ; không có RELEASE; đối soát khớp")]
    public async Task ProcessPayoutsAsync_01()
    {
        var u = await FundedPlayer(); var id = await Requested(u, 200_000); var a = await User("Admin");
        Is(await S.PayoutAsync(a.Id, id), 202);
        Fakes.Payout.Set(id, PayOsPayoutState.Failed, error: "Sai số tài khoản");
        Assert.True(await S.ProcessPayoutsAsync(Now) >= 1);
        var w = (await S.GetMineAsync(u.Id, 1, 20)).Data!.Items.Single();
        Assert.Equal(WithdrawalService.Rejected, w.Status); Assert.Contains("Sai số tài khoản", w.RejectReason);
        Assert.Equal(new[] { 300_000m, 0m }, await WalletOf(u.Id));
        Assert.Empty(await ReleasesOf(id));
        await AssertReconciled(u.Id);
    }

    [Fact, UT("ProcessPayoutsAsync", 'B', "Gọi PayOS lỗi mạng (PayOS không nhận lệnh), yêu cầu ở PROCESSING", "Job chạy ngay và sau 16 phút", "Ngay: vẫn PROCESSING; sau 16 phút: trả về PENDING, tiền vẫn giữ")]
    public async Task ProcessPayoutsAsync_02()
    {
        var u = await Ready(); var id = await Requested(u); var a = await User("Admin");
        Fakes.Payout.CreateErrors[FakePayOsPayout.Ref(id)] = new HttpRequestException("timeout");
        Is(await S.PayoutAsync(a.Id, id), 202);
        await S.ProcessPayoutsAsync(Now);
        Assert.Equal(WithdrawalService.Processing, (await S.GetMineAsync(u.Id, 1, 20)).Data!.Items.Single().Status);
        await S.ProcessPayoutsAsync(Now.AddMinutes(16));
        Assert.Equal(WithdrawalService.Pending, (await S.GetMineAsync(u.Id, 1, 20)).Data!.Items.Single().Status);
        Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(u.Id));
    }

    [Fact, UT("PayoutAsync", 'A', "Yêu cầu đang chờ; PayOS từ chối (số dư kênh chi không đủ)", "withdrawalId", "502; yêu cầu vẫn PENDING, có thể chuyển tay", "PayOS từ chối lệnh chuyển tiền: Số dư không đủ. Yêu cầu vẫn đang chờ xử lý")]
    public async Task PayoutAsync_03()
    {
        var u = await Ready(); var id = await Requested(u); var a = await User("Admin");
        Fakes.Payout.CreateErrors[FakePayOsPayout.Ref(id)] = new PayOsPayoutRejectedException("Số dư không đủ");
        Is(await S.PayoutAsync(a.Id, id), 502, "Số dư không đủ");
        Assert.Equal(WithdrawalService.Pending, (await S.GetMineAsync(u.Id, 1, 20)).Data!.Items.Single().Status);
        Is(await S.CompleteAsync(a.Id, id, new() { BankTransactionRef = Uniq("FT") }), 200);
    }

    [Fact, UT("PayoutAsync", 'A', "Yêu cầu tạo khi tài khoản ngân hàng chưa có mã BIN", "withdrawalId", "400; không gọi PayOS", "Yêu cầu chưa có mã BIN ngân hàng nên không chuyển tự động được...")]
    public async Task PayoutAsync_04()
    {
        var u = await User("Owner", 500_000); var b = Bank; b.BankBin = null; Is(await S.UpdateBankAccountAsync(u.Id, b), 200);
        var id = await Requested(u); var a = await User("Admin");
        Is(await S.PayoutAsync(a.Id, id), 400, "BIN");
        Assert.False(Fakes.Payout.Payouts.ContainsKey(FakePayOsPayout.Ref(id)));
    }

    [Fact, UT("PayoutAsync", 'A', "Yêu cầu đang chuyển qua PayOS (PROCESSING)", "Gọi chuyển lần 2; người rút hủy; Admin từ chối", "400 cả 3, không tạo lệnh chi thứ 2", "Yêu cầu đã được xử lý trước đó")]
    public async Task PayoutAsync_05()
    {
        var u = await Ready(); var id = await Requested(u); var a = await User("Admin");
        Is(await S.PayoutAsync(a.Id, id), 202);
        Is(await S.PayoutAsync(a.Id, id), 400, "đã được xử lý");
        Is(await S.CancelAsync(u.Id, id), 400);
        Is(await S.RejectAsync(a.Id, id, new() { Reason = "x" }), 400);
        Is(await S.CreateAsync(u.Id, new() { Amount = 50_000 }), 400, "chờ xử lý");
    }

    [Fact, UT("PayoutAsync", 'A', "Chưa cấu hình PayOS chi hộ", "withdrawalId", "503", "Chưa cấu hình PayOS chi hộ, vui lòng chuyển khoản thủ công rồi xác nhận")]
    public async Task PayoutAsync_06()
    {
        var u = await Ready(); var id = await Requested(u); var a = await User("Admin");
        Fakes.Payout.IsConfigured = false;
        try { Is(await S.PayoutAsync(a.Id, id), 503, "Chưa cấu hình"); }
        finally { Fakes.Payout.IsConfigured = true; }
    }

    [Fact, UT("PayoutAsync", 'A', "", "withdrawalId không tồn tại", "404", "Không tìm thấy yêu cầu rút tiền")]
    public async Task PayoutAsync_07() { var a = await User("Admin"); Is(await S.PayoutAsync(a.Id, Guid.NewGuid()), 404); }

    [Fact, UT("RejectAsync", 'N', "Người chơi đã eKYC nạp 300.000, yêu cầu rút 200.000 đang chờ", "Reason = \"Sai STK\"", "200; trả lại đủ 200.000 (gồm phí): ví 300.000 + 0 giữ; không có giao dịch phí; đối soát khớp", "Đã từ chối yêu cầu, tiền đã trả lại ví")]
    public async Task RejectAsync_05()
    {
        var u = await FundedPlayer(); var id = await Requested(u, 200_000); var a = await User("Admin");
        Is(await S.RejectAsync(a.Id, id, new() { Reason = "Sai STK" }), 200);
        Assert.Equal(new[] { 300_000m, 0m }, await WalletOf(u.Id));
        Assert.Empty(await ReleasesOf(id));
        await AssertReconciled(u.Id);
    }

    [Fact, UT("CancelAsync", 'N', "Người chơi đã eKYC, yêu cầu rút 200.000 đang chờ", "withdrawalId", "200; trả lại đủ 200.000 (gồm phí); đối soát khớp", "Đã hủy yêu cầu rút tiền, tiền đã trả lại ví")]
    public async Task CancelAsync_04() { var u = await FundedPlayer(); var id = await Requested(u, 200_000); Is(await S.CancelAsync(u.Id, id), 200); Assert.Equal(new[] { 300_000m, 0m }, await WalletOf(u.Id)); await AssertReconciled(u.Id); }

    [Fact, UT("RejectAsync", 'A', "Yêu cầu đang chờ", "Reason rỗng", "400", "Vui lòng nhập lý do từ chối (tối đa 500 ký tự)")]
    public async Task RejectAsync_02() { var u = await Ready(); var id = await Requested(u); var a = await User("Admin"); Is(await S.RejectAsync(a.Id, id, new() { Reason = "" }), 400); }

    [Fact, UT("RejectAsync", 'B', "Yêu cầu đang chờ", "Reason 501 ký tự", "400", "Vui lòng nhập lý do từ chối (tối đa 500 ký tự)")]
    public async Task RejectAsync_03() { var u = await Ready(); var id = await Requested(u); var a = await User("Admin"); Is(await S.RejectAsync(a.Id, id, new() { Reason = new string('r', 501) }), 400); }

    [Fact, UT("RejectAsync", 'A', "Yêu cầu đã bị người dùng hủy", "Reason hợp lệ", "400", "Yêu cầu đã được xử lý trước đó")]
    public async Task RejectAsync_04() { var u = await Ready(); var id = await Requested(u); await S.CancelAsync(u.Id, id); var a = await User("Admin"); Is(await S.RejectAsync(a.Id, id, new() { Reason = "x" }), 400); }
}

public class AdminWalletServiceTests(DbFixture fx) : TestBase(fx)
{
    IAdminWalletService S => Svc<IAdminWalletService>();

    [Fact, UT("GetWalletsAsync", 'N', "Có ví đang âm", "Negative = true, Keyword = email người dùng", "200 + chỉ ví âm", "Success")]
    public async Task GetWalletsAsync_01() { var u = await User(balance: -5_000); var r = await S.GetWalletsAsync(new() { Negative = true, Keyword = u.Email }); Is(r, 200); Assert.Single(r.Data!.Items); }

    [Fact, UT("GetWalletsAsync", 'N', "Có ví của chủ sân", "Role = Owner, SortBy = balance_desc", "200", "Success")]
    public async Task GetWalletsAsync_02() { await User("Owner", 1_000_000); Is(await S.GetWalletsAsync(new() { Role = "Owner", SortBy = "balance_desc" }), 200); }

    [Fact, UT("GetWalletsAsync", 'A', "", "SortBy = \"name\"", "400", "sortBy chỉ nhận: balance_desc, balance_asc, frozen_desc, recent")]
    public async Task GetWalletsAsync_03() => Is(await S.GetWalletsAsync(new() { SortBy = "name" }), 400, "sortBy");

    [Fact, UT("GetWalletsAsync", 'B', "", "Keyword không khớp ai", "200 + rỗng", "Không có ví nào phù hợp")]
    public async Task GetWalletsAsync_04() => Is(await S.GetWalletsAsync(new() { Keyword = Uniq("nobody") }), 200, "Không có ví");

    [Fact, UT("GetWalletDetailAsync", 'N', "Tài khoản có ví", "userId", "200 + số dư, tiền giữ, giao dịch gần đây", "Success")]
    public async Task GetWalletDetailAsync_01() { var u = await User(balance: 10_000); Is(await S.GetWalletDetailAsync(u.Id), 200); }

    [Fact, UT("GetWalletDetailAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task GetWalletDetailAsync_02() => Is(await S.GetWalletDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetTransactionsAsync", 'N', "Người dùng có giao dịch điều chỉnh", "UserId", "200 + giao dịch của người dùng", "Success")]
    public async Task GetTransactionsAsync_01() { var a = await User("Admin"); var u = await User(); await S.AdjustBalanceAsync(a.Id, u.Id, new() { Amount = 10_000, Reason = "Bù" }); var r = await S.GetTransactionsAsync(new() { UserId = u.Id }); Is(r, 200); Assert.Equal(1, r.Data!.TotalItems); }

    [Fact, UT("GetTransactionsAsync", 'A', "", "Type = \"X\"", "400", "type chỉ nhận: ...")]
    public async Task GetTransactionsAsync_02() => Is(await S.GetTransactionsAsync(new() { Type = "X" }), 400);

    [Fact, UT("GetTransactionsAsync", 'B', "", "MinAmount = 999.999.999", "200 + rỗng", "Không có giao dịch nào phù hợp")]
    public async Task GetTransactionsAsync_03() => Is(await S.GetTransactionsAsync(new() { MinAmount = 999_999_999 }), 200, "Không có giao dịch");

    [Fact, UT("AdjustBalanceAsync", 'N', "Ví 0đ", "Amount = +50.000, Reason = \"Bù lỗi hệ thống\"", "200; ví 50.000đ, ghi giao dịch", "Đã điều chỉnh số dư")]
    public async Task AdjustBalanceAsync_01() { var a = await User("Admin"); var u = await User(); Is(await S.AdjustBalanceAsync(a.Id, u.Id, new() { Amount = 50_000, Reason = "Bù lỗi hệ thống" }), 200); Assert.Equal(50_000, (await WalletOf(u.Id))[0]); }

    [Fact, UT("AdjustBalanceAsync", 'N', "Ví 50.000đ", "Amount = -50.000", "200; ví 0đ", "Đã điều chỉnh số dư")]
    public async Task AdjustBalanceAsync_02() { var a = await User("Admin"); var u = await User(balance: 50_000); Is(await S.AdjustBalanceAsync(a.Id, u.Id, new() { Amount = -50_000, Reason = "Thu hồi" }), 200); Assert.Equal(0, (await WalletOf(u.Id))[0]); }

    [Fact, UT("AdjustBalanceAsync", 'B', "Ví 50.000đ", "Amount = -50.001", "400", "Số dư hiện tại (50,000 Điểm) không đủ để trừ 50,001 Điểm")]
    public async Task AdjustBalanceAsync_03() { var a = await User("Admin"); var u = await User(balance: 50_000); Is(await S.AdjustBalanceAsync(a.Id, u.Id, new() { Amount = -50_001, Reason = "x" }), 400, "không đủ"); }

    [Fact, UT("AdjustBalanceAsync", 'B', "", "Amount = 0", "400", "Số tiền điều chỉnh phải khác 0 và không vượt quá 100,000,000 Điểm")]
    public async Task AdjustBalanceAsync_04() { var a = await User("Admin"); var u = await User(); Is(await S.AdjustBalanceAsync(a.Id, u.Id, new() { Amount = 0, Reason = "x" }), 400, "khác 0"); }

    [Fact, UT("AdjustBalanceAsync", 'B', "", "Amount = 100.000.001", "400", "Số tiền điều chỉnh phải khác 0 và không vượt quá 100,000,000 Điểm")]
    public async Task AdjustBalanceAsync_05() { var a = await User("Admin"); var u = await User(); Is(await S.AdjustBalanceAsync(a.Id, u.Id, new() { Amount = 100_000_001, Reason = "x" }), 400); }

    [Fact, UT("AdjustBalanceAsync", 'A', "Production: Wallet:AllowAdminCredit = false", "Amount = +50.000", "403; ví không đổi", "Không được cộng tiền tay vào ví trên hệ thống thật...")]
    public async Task AdjustBalanceAsync_creditDisabled()
    {
        var a = await User("Admin"); var u = await User(balance: 10_000);
        var cfg = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Wallet:AllowAdminCredit"] = "false" }).Build();
        using var scope = Fx.Provider.CreateScope();
        var svc = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<SEP490_SPORTNEXUS_BE.Services.Implementations.AdminWalletService>(scope.ServiceProvider, (Microsoft.Extensions.Configuration.IConfiguration)cfg);
        Is(await svc.AdjustBalanceAsync(a.Id, u.Id, new() { Amount = 50_000, Reason = "Bù" }), 403, "Không được cộng");
        Is(await svc.AdjustBalanceAsync(a.Id, u.Id, new() { Amount = -5_000, Reason = "Thu hồi" }), 200);
        Assert.Equal(5_000, (await WalletOf(u.Id))[0]);
    }

    [Fact, UT("AdjustBalanceAsync", 'A', "", "Reason rỗng", "400", "Vui lòng nhập lý do điều chỉnh")]
    public async Task AdjustBalanceAsync_06() { var a = await User("Admin"); var u = await User(); Is(await S.AdjustBalanceAsync(a.Id, u.Id, new() { Amount = 1_000, Reason = "" }), 400, "lý do"); }

    [Fact, UT("AdjustBalanceAsync", 'A', "", "userId không tồn tại", "404", "Không tìm thấy tài khoản")]
    public async Task AdjustBalanceAsync_07() { var a = await User("Admin"); Is(await S.AdjustBalanceAsync(a.Id, Guid.NewGuid(), new() { Amount = 1_000, Reason = "x" }), 404); }

    [Fact, UT("GetCommissionAsync", 'N', "Chưa cấu hình hoa hồng riêng", "", "200 + % hoa hồng hiện tại (mặc định)", "Success")]
    public async Task GetCommissionAsync_01() { var r = await S.GetCommissionAsync(); Is(r, 200); Assert.True(r.Data!.BookingFeePercent >= 0); }

    [Fact, UT("UpdateCommissionAsync", 'N', "", "BookingFeePercent = 8", "200; hoa hồng 8%", "Đã đặt hoa hồng 8% (áp dụng cho các đơn chuyển tiền cho chủ sân từ bây giờ)")]
    public async Task UpdateCommissionAsync_01() { var a = await User("Admin"); Is(await S.UpdateCommissionAsync(a.Id, new() { BookingFeePercent = 8 }), 200, "8%"); Assert.Equal(8, (await S.GetCommissionAsync()).Data!.BookingFeePercent); await S.UpdateCommissionAsync(a.Id, new() { BookingFeePercent = 5 }); }

    [Fact, UT("UpdateCommissionAsync", 'B', "", "BookingFeePercent = 51", "400", "% hoa hồng phải từ 0 đến 50")]
    public async Task UpdateCommissionAsync_02() { var a = await User("Admin"); Is(await S.UpdateCommissionAsync(a.Id, new() { BookingFeePercent = 51 }), 400); }

    [Fact, UT("UpdateCommissionAsync", 'B', "", "BookingFeePercent = -1", "400", "% hoa hồng phải từ 0 đến 50")]
    public async Task UpdateCommissionAsync_03() { var a = await User("Admin"); Is(await S.UpdateCommissionAsync(a.Id, new() { BookingFeePercent = -1 }), 400); }

    [Fact, UT("RunSettlementAsync", 'N', "Có đơn đã kết thúc chưa quyết toán", "Admin chạy quyết toán thủ công", "200; chủ sân nhận tiền", "Đã chuyển tiền cho chủ sân của 1 đơn")]
    public async Task RunSettlementAsync_01()
    {
        var (o, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(30));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        await using (var db = Db()) { var s = await db.CourtSlots.FindAsync(sl.Id); s!.StartTime = Now.AddHours(-26); s.EndTime = Now.AddHours(-25); await db.SaveChangesAsync(); }
        Is(await S.RunSettlementAsync(), 200, "Đã chuyển tiền");
        Assert.True((await WalletOf(o.Id))[0] > 0);
    }

    [Fact, UT("GetStatisticsAsync", 'N', "", "30 ngày gần nhất", "200 + dòng tiền nạp / rút / hoa hồng", "Success")]
    public async Task GetStatisticsAsync_01() => Is(await S.GetStatisticsAsync(DateTime.Today.AddDays(-29), DateTime.Today), 200);

    [Fact, UT("GetStatisticsAsync", 'A', "", "from sau to", "400", "Ngày bắt đầu không được sau ngày kết thúc")]
    public async Task GetStatisticsAsync_02() => Is(await S.GetStatisticsAsync(DateTime.Today, DateTime.Today.AddDays(-1)), 400);

    [Fact, UT("GetStatisticsAsync", 'B', "", "Khoảng 367 ngày", "400", "Chỉ xem được tối đa 366 ngày mỗi lần")]
    public async Task GetStatisticsAsync_03() => Is(await S.GetStatisticsAsync(DateTime.Today.AddDays(-366), DateTime.Today), 400);
}

public partial class BookingSettlementServiceTests(DbFixture fx) : TestBase(fx)
{
    IBookingSettlementService S => Svc<IBookingSettlementService>();

    /// <summary>Đơn 100.000đ PAID, ca kết thúc endedHoursAgo giờ trước (mặc định 25, đã quá hạn khiếu nại 24 giờ)</summary>
    async Task<(Account owner, Account player, Guid slot)> Ended(int endedHoursAgo = 25)
    {
        var (o, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(30));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        await using var db = Db(); var s = await db.CourtSlots.FindAsync(sl.Id); s!.StartTime = Now.AddHours(-endedHoursAgo - 1); s.EndTime = Now.AddHours(-endedHoursAgo); await db.SaveChangesAsync();
        return (o, p, sl.Id);
    }

    [Fact, UT("SettleDueAsync", 'N', "Đơn 100.000đ PAID, hết ca 25 giờ trước (quá hạn khiếu nại 24 giờ), hoa hồng 5%", "now", "Quyết toán >= 1 đơn; tiền giữ của người chơi về 0, chủ sân +95.000đ; đánh dấu No-show vì không ai check-in")]
    public async Task SettleDueAsync_01()
    {
        var (o, p, sl) = await Ended();
        Assert.True(await S.SettleDueAsync(Now) >= 1);
        Assert.Equal(0, (await WalletOf(p.Id))[1]);
        Assert.Equal(95_000, (await WalletOf(o.Id))[0]);
        await using var db = Db(); Assert.True(await db.Bookings.Where(b => b.CourtSlotId == sl).Select(b => b.IsNoShow).FirstAsync());
    }

    [Fact, UT("SettleDueAsync", 'B', "Đơn PAID, hết ca 1 giờ trước (còn trong hạn khiếu nại 24 giờ)", "now", "Không quyết toán; tiền vẫn giữ")]
    public async Task SettleDueAsync_04() { var (o, p, _) = await Ended(1); await S.SettleDueAsync(Now); Assert.Equal(100_000, (await WalletOf(p.Id))[1]); Assert.Equal(0, (await WalletOf(o.Id))[0]); }

    [Fact, UT("SettleDueAsync", 'A', "Đơn PAID đã quá hạn khiếu nại nhưng có khiếu nại đang chờ xử lý", "now", "Không quyết toán tới khi Admin xử lý xong")]
    public async Task SettleDueAsync_05()
    {
        var (o, p, sl) = await Ended();
        await using (var db = Db())
        {
            var b = await db.Bookings.Where(x => x.CourtSlotId == sl).FirstAsync();
            db.Add(new SEP490_SPORTNEXUS_BE.Repositories.Entities.System.SystemReport { Id = Guid.NewGuid(), ReporterId = p.Id, TargetType = ReportTargetType.BOOKING, BookingId = b.Id, Reason = "Sân hỏng", Description = "x", Status = ReportStatus.PENDING });
            await db.SaveChangesAsync();
        }
        await S.SettleDueAsync(Now);
        Assert.Equal(100_000, (await WalletOf(p.Id))[1]); Assert.Equal(0, (await WalletOf(o.Id))[0]);
    }

    [Fact, UT("SettleDueAsync", 'B', "Đơn PAID, ca chưa kết thúc", "now", "Không quyết toán đơn này; tiền vẫn giữ")]
    public async Task SettleDueAsync_02()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(30));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        await S.SettleDueAsync(Now);
        Assert.Equal(100_000, (await WalletOf(p.Id))[1]);
    }

    [Fact, UT("SettleDueAsync", 'A', "Đơn đã quyết toán", "Chạy lại", "Không chuyển tiền lần 2")]
    public async Task SettleDueAsync_03() { var (o, _, _) = await Ended(); await S.SettleDueAsync(Now); await S.SettleDueAsync(Now); Assert.Equal(95_000, (await WalletOf(o.Id))[0]); }
}

public class WalletReconciliationServiceTests(DbFixture fx) : TestBase(fx)
{
    IWalletReconciliationService S => Svc<IWalletReconciliationService>();

    [Fact, UT("ReconcileAsync", 'N', "Ví khớp với lịch sử giao dịch (nạp 100.000đ qua webhook)", "userId", "200, không có ví lệch", "Không phát hiện ví lệch")]
    public async Task ReconcileAsync_01()
    {
        var u = await User();
        Is(await Svc<IWalletService>().DepositAsync(u.Id, new() { Amount = 100_000 }), 201);
        await using (var db = Db()) { var o = await db.Transactions.Where(t => t.Wallet.UserId == u.Id).Select(t => t.ExternalRef).FirstAsync(); Is(await Svc<IPaymentService>().ProcessPayOsWebhookAsync($"{{\"data\":{{\"orderCode\":{o},\"amount\":100000,\"code\":\"00\"}},\"signature\":\"s\"}}"), 200); }
        Is(await S.ReconcileAsync(u.Id, true), 200, "Không phát hiện ví lệch");
    }

    [Fact, UT("ReconcileAsync", 'A', "Số dư ví bị sửa tay lệch khỏi lịch sử giao dịch (+77.000đ)", "userId", "200, phát hiện 1 ví lệch", "Phát hiện 1 ví lệch")]
    public async Task ReconcileAsync_02() { var u = await User(balance: 77_000); Is(await S.ReconcileAsync(u.Id, false), 200, "Phát hiện 1 ví lệch"); }

    [Fact, UT("ReconcileAsync", 'B', "Ví đang âm", "userId", "200, cảnh báo ví âm")]
    public async Task ReconcileAsync_03() { var u = await User(balance: -1_000); var r = await S.ReconcileAsync(u.Id, true); Is(r, 200); Assert.NotEmpty(r.Data!.Wallets); }
}

public class BookingReminderServiceTests(DbFixture fx) : TestBase(fx)
{
    IBookingReminderService S => Svc<IBookingReminderService>();

    async Task<Guid> Booked(double hours)
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, At(hours));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        return p.Id;
    }

    [Fact, UT("SendDueRemindersAsync", 'N', "Đơn PAID bắt đầu sau 1 giờ", "leadTime = 2 giờ", "Gửi >= 1 nhắc lịch; đánh dấu ReminderSentAt")]
    public async Task SendDueRemindersAsync_01() { var p = await Booked(1); Assert.True(await S.SendDueRemindersAsync(Now, TimeSpan.FromHours(2)) >= 1); await using var db = Db(); Assert.NotNull((await db.Bookings.FirstAsync(b => b.HostId == p)).ReminderSentAt); }

    [Fact, UT("SendDueRemindersAsync", 'A', "Đơn đã được nhắc", "Chạy lại", "Không nhắc lần 2")]
    public async Task SendDueRemindersAsync_02() { var p = await Booked(1); await S.SendDueRemindersAsync(Now, TimeSpan.FromHours(2)); var t1 = (await Db().Bookings.FirstAsync(b => b.HostId == p)).ReminderSentAt; await S.SendDueRemindersAsync(Now, TimeSpan.FromHours(2)); Assert.Equal(t1, (await Db().Bookings.FirstAsync(b => b.HostId == p)).ReminderSentAt); }

    [Fact, UT("SendDueRemindersAsync", 'B', "Đơn bắt đầu sau 5 giờ", "leadTime = 2 giờ", "Chưa nhắc đơn này")]
    public async Task SendDueRemindersAsync_03() { var p = await Booked(5); await S.SendDueRemindersAsync(Now, TimeSpan.FromHours(2)); await using var db = Db(); Assert.Null((await db.Bookings.FirstAsync(b => b.HostId == p)).ReminderSentAt); }
}

/// <summary>Client PayOS chi hộ thật, gọi qua HttpClient giả: kiểm tra header, chữ ký và cách đọc kết quả</summary>
public class PayOsPayoutClientTests
{
    sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler
    {
        public HttpRequestMessage? Last;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) { Last = request; return Task.FromResult(f(request)); }
    }

    static (PayOsPayoutClient client, Stub stub) Client(object body, System.Net.HttpStatusCode status = System.Net.HttpStatusCode.OK)
    {
        var stub = new Stub(_ => new HttpResponseMessage(status) { Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json") });
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PayOS:Payout:ClientId"] = "cid", ["PayOS:Payout:ApiKey"] = "key", ["PayOS:Payout:ChecksumKey"] = "checksum"
        }).Build();
        return (new PayOsPayoutClient(new HttpClient(stub), config), stub);
    }

    static object Payout(string approval, string txState, string? reference = null, string? error = null) => new
    {
        code = "00", desc = "success",
        data = new { id = "po1", referenceId = "r1", approvalState = approval, transactions = new Dictionary<string, object?> { ["0"] = new { state = txState, reference, errorMessage = error } } }
    };

    [Fact, UT("PayOsPayoutClient.CreatePayoutAsync", 'N', "Đã cấu hình kênh chi", "referenceId r1, 195.000, BIN 970436, STK 0123456789", "POST /v1/payouts, x-idempotency-key = r1, x-signature = HMAC-SHA256 các trường sắp theo tên; PROCESSING")]
    public async Task CreatePayoutAsync_01()
    {
        var (c, stub) = Client(Payout("PROCESSING", "PROCESSING"));
        var r = await c.CreatePayoutAsync("r1", 195_000, "SPORTNEXUS RUT AB", "970436", "0123456789");
        Assert.Equal(PayOsPayoutState.Processing, r.State); Assert.Equal("po1", r.PayoutId);
        Assert.Equal("https://api-merchant.payos.vn/v1/payouts", stub.Last!.RequestUri!.ToString());
        Assert.Equal("r1", stub.Last.Headers.GetValues("x-idempotency-key").Single());
        using var hmac = new System.Security.Cryptography.HMACSHA256(System.Text.Encoding.UTF8.GetBytes("checksum"));
        var expected = Convert.ToHexString(hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(
            "amount=195000&description=SPORTNEXUS%20RUT%20AB&referenceId=r1&toAccountNumber=0123456789&toBin=970436"))).ToLowerInvariant();
        Assert.Equal(expected, stub.Last.Headers.GetValues("x-signature").Single());
    }

    [Fact, UT("PayOsPayoutClient.CreatePayoutAsync", 'A', "Kênh chi hết tiền", "code 400, desc \"Số dư không đủ\"", "Ném PayOsPayoutRejectedException")]
    public async Task CreatePayoutAsync_02()
    {
        var (c, _) = Client(new { code = "231", desc = "Số dư không đủ" }, System.Net.HttpStatusCode.BadRequest);
        var ex = await Assert.ThrowsAsync<PayOsPayoutRejectedException>(() => c.CreatePayoutAsync("r1", 1000, "x", "970436", "0123456789"));
        Assert.Contains("Số dư không đủ", ex.Message);
    }

    [Fact, UT("PayOsPayoutClient.CreatePayoutAsync", 'B', "PayOS lỗi máy chủ", "HTTP 500", "Ném HttpRequestException (chưa rõ đã chuyển), không phải từ chối")]
    public async Task CreatePayoutAsync_03()
    {
        var (c, _) = Client(new { code = "99", desc = "Lỗi hệ thống" }, System.Net.HttpStatusCode.InternalServerError);
        await Assert.ThrowsAsync<HttpRequestException>(() => c.CreatePayoutAsync("r1", 1000, "x", "970436", "0123456789"));
    }

    [Fact, UT("PayOsPayoutClient.GetByReferenceAsync", 'N', "Lệnh chi đã chuyển xong", "referenceId r1", "SUCCEEDED + mã giao dịch ngân hàng")]
    public async Task GetByReferenceAsync_01()
    {
        var (c, stub) = Client(new { code = "00", desc = "success", data = new { payouts = new[] { ((dynamic)Payout("COMPLETED", "SUCCEEDED", "FT123")).data } } });
        var r = await c.GetByReferenceAsync("r1");
        Assert.Equal(PayOsPayoutState.Succeeded, r!.State); Assert.Equal("FT123", r.BankReference);
        Assert.Contains("referenceId=r1", stub.Last!.RequestUri!.Query);
    }

    [Fact, UT("PayOsPayoutClient.GetByReferenceAsync", 'B', "PayOS không có lệnh nào", "referenceId r1", "null")]
    public async Task GetByReferenceAsync_02()
    {
        var (c, _) = Client(new { code = "00", desc = "success", data = new { payouts = Array.Empty<object>() } });
        Assert.Null(await c.GetByReferenceAsync("r1"));
    }

    [Fact, UT("PayOsPayoutClient.Parse", 'A', "", "approvalState PROCESSING, giao dịch FAILED + errorMessage", "Failed kèm lỗi")]
    public void Parse_01()
    {
        var json = System.Text.Json.JsonSerializer.SerializeToElement(((dynamic)Payout("PROCESSING", "FAILED", error: "Sai STK")).data);
        var r = PayOsPayoutClient.Parse(json);
        Assert.Equal(PayOsPayoutState.Failed, r.State); Assert.Equal("Sai STK", r.Error);
    }
}
