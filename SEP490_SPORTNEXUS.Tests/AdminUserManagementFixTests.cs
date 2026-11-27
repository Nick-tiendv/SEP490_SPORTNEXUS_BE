using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;
using static SEP490_SPORTNEXUS_BE.Services.RequestModel.AccountRequest;

namespace SportNexus.ServiceTests;

/// <summary>Các case của đợt sửa luồng Admin quản lý người dùng / chủ sân (docs/QUAN_LY_NGUOI_DUNG_ADMIN.md)</summary>
public class AdminUserManagementFixTests(DbFixture fx) : CheckInBase(fx)
{
    IAccountService S => Svc<IAccountService>();
    IUserProfileService P => Svc<IUserProfileService>();

    async Task<int> ActiveRefreshTokens(Guid userId)
    {
        await using var db = Db();
        return await db.RefreshTokens.CountAsync(r => r.AccountId == userId && !r.IsRevoked);
    }

    async Task Login(SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.Account a) =>
        Is(await Svc<IAuthService>().LoginAsync(new LoginRequest { Username = a.Username, Password = Password }), 200);

    // ---------------- AO-1: khóa chủ sân
    [Fact, UT("ToggleStatusAsync", 'N', "Chủ sân đang hoạt động, đã đăng nhập", "Khóa kèm lý do",
        "200; vẫn giữ phiên, lưu lý do + AuditLogs, chủ sân nhận thông báo", "Đã khóa chủ sân: các cơ sở ngừng nhận đặt sân mới; đơn đã có vẫn vận hành bình thường (chủ sân vẫn đăng nhập để quét QR, điểm danh).")]
    public async Task LockOwner_keepsSession_savesReason()
    {
        var o = await Owner();
        await Login(o);
        var admin = await User("Admin");
        var r = await S.ToggleStatusAsync(o.Id, admin.Id, "Vi phạm điều khoản");
        Is(r, 200, "Đã khóa chủ sân");
        Assert.False(r.Data!.IsActive);
        Assert.Equal("Vi phạm điều khoản", r.Data.LockReason);
        Assert.NotNull(r.Data.LockedAt);
        Assert.True(await ActiveRefreshTokens(o.Id) > 0);
        await using var db = Db();
        Assert.True(await db.AuditLogs.AnyAsync(l => l.UserId == admin.Id && l.Action == AccountService.LockAccountAction));
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == o.Id && n.Title == "Tài khoản chủ sân bị khóa"));
    }

    [Fact, UT("LoginAsync", 'N', "Chủ sân bị Admin khóa", "Đăng nhập đúng mật khẩu", "200; IsOwnerLocked = true", "Đăng nhập thành công.")]
    public async Task LockedOwner_canLogin()
    {
        var o = await Owner();
        await S.ToggleStatusAsync(o.Id);
        var r = await Svc<IAuthService>().LoginAsync(new LoginRequest { Username = o.Username, Password = Password });
        Is(r, 200);
        Assert.True(r.Data!.IsOwnerLocked);
    }

    [Fact, UT("LoginAsync", 'A', "Người chơi bị Admin khóa", "Đăng nhập đúng mật khẩu", "403", "Tài khoản của bạn đã bị vô hiệu hóa hoặc tạm khóa.")]
    public async Task LockedPlayer_cannotLogin()
    {
        var u = await User();
        await Login(u);
        Is(await S.ToggleStatusAsync(u.Id), 200, "thu hồi phiên");
        Assert.Equal(0, await ActiveRefreshTokens(u.Id));
        Is(await Svc<IAuthService>().LoginAsync(new LoginRequest { Username = u.Username, Password = Password }), 403);
    }

    [Fact, UT("CreateBookingAsync", 'A', "Chủ sân của cơ sở bị Admin khóa", "Người chơi đặt ca trống", "400; cơ sở ẩn khỏi danh sách công khai")]
    public async Task LockedOwner_facilityNotBookable()
    {
        var (o, f, c, _) = await Venue();
        var sl = await Slot(c, Hour(5));
        var p = await User(balance: 500_000);
        await S.ToggleStatusAsync(o.Id);
        Is(await Booking.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 400);
        await using var db = Db();
        Assert.False(await db.Facilities.Where(x => x.Id == f.Id).Where(FacilityRules.IsPublic).AnyAsync());
        var detail = await Svc<IFacilityService>().GetFacilityDetailsAsync(f.Id);
        Is(detail, 200);
        Assert.True(detail.Data!.IsOwnerLocked);
    }

    [Fact, UT("OwnerManualCheckInAsync", 'N', "Đơn đã thanh toán trước khi chủ sân bị khóa, ca sắp bắt đầu", "Chủ sân điểm danh tay", "200; đơn cũ vận hành bình thường")]
    public async Task LockedOwner_existingBookingStillWorks()
    {
        var (o, _, _, _, _, b) = await Ready();
        await S.ToggleStatusAsync(o.Id);
        Is(await Booking.OwnerManualCheckInAsync(o.Id, b, new()), 200);
    }

    [Fact, UT("CreateFacilityAsync / CreateAsync (rút tiền)", 'A', "Chủ sân đã eKYC bị Admin khóa", "Tạo cơ sở mới, rút tiền", "403 cả hai", "Tài khoản chủ sân đang bị Quản trị viên khóa")]
    public async Task LockedOwner_cannotCreateFacilityOrWithdraw()
    {
        var o = await Owner(balance: 1_000_000);
        await S.ToggleStatusAsync(o.Id);
        Is(await Svc<IFacilityService>().CreateFacilityAsync(o.Id, new CreateFacilityRequest { Name = "Sân mới" }), 403, "bị Quản trị viên khóa");
        Is(await Svc<IWithdrawalService>().CreateAsync(o.Id, new CreateWithdrawalRequest { Amount = 100_000 }), 403, "bị Quản trị viên khóa");
    }

    [Fact, UT("ToggleStatusAsync", 'N', "Chủ sân đang bị khóa có lý do", "Mở khóa", "200; xóa lý do, cơ sở nhận đặt lại", "Đã kích hoạt tài khoản.")]
    public async Task UnlockOwner_clearsReason_bookableAgain()
    {
        var (o, _, c, _) = await Venue();
        await S.ToggleStatusAsync(o.Id, null, "Tạm khóa");
        var r = await S.ToggleStatusAsync(o.Id);
        Is(r, 200, "kích hoạt");
        Assert.Null(r.Data!.LockReason);
        var p = await User(balance: 500_000);
        Is(await Booking.CreateBookingAsync(p.Id, new() { CourtSlotId = (await Slot(c, Hour(5))).Id }), 201);
    }

    [Fact, UT("ToggleStatusAsync", 'B', "Tài khoản đang hoạt động", "Lý do dài 501 ký tự", "400", "Lý do khóa tối đa 500 ký tự")]
    public async Task Lock_reasonTooLong() { var u = await User(); Is(await S.ToggleStatusAsync(u.Id, null, new string('a', 501)), 400, "500 ký tự"); }

    // ---------------- AU-1, AU-2, AU-6: đổi vai trò
    [Fact, UT("UpdateAsync", 'N', "Người chơi đang đăng nhập", "RoleId = Owner", "200; thu hồi mọi phiên, ghi AuditLogs", "Người dùng cần đăng nhập lại để nhận vai trò mới.")]
    public async Task ChangeRole_revokesSessions()
    {
        var u = await User();
        await Login(u);
        Is(await S.UpdateAsync(u.Id, new UpdateAccountRequest { RoleId = OwnerRole }), 200, "đăng nhập lại");
        Assert.Equal(0, await ActiveRefreshTokens(u.Id));
        await using var db = Db();
        Assert.NotNull((await db.Accounts.FindAsync(u.Id))!.TokenRevokedAt);
        var logs = await db.AuditLogs.Where(l => l.Action == AccountService.ChangeRoleAction).Select(l => l.NewValues).ToListAsync();
        Assert.Contains(logs, v => v!.Contains(u.Id.ToString()));
    }

    [Fact, UT("UpdateAsync", 'A', "Chủ sân đang sở hữu cơ sở", "RoleId = Player", "400", "Tài khoản đang sở hữu cơ sở thể thao, hãy đóng hoặc chuyển cơ sở trước khi đổi vai trò.")]
    public async Task DemoteOwnerWithFacility_blocked()
    {
        var o = await Owner(); await Facility(o);
        Is(await S.UpdateAsync(o.Id, new UpdateAccountRequest { RoleId = PlayerRole }), 400, "sở hữu cơ sở");
    }

    [Fact, UT("UpdateAsync", 'A', "Người chơi", "RoleId = Admin", "400", "Không thể nâng tài khoản lên Quản trị viên.")]
    public async Task PromoteToAdmin_blocked() { var u = await User(); Is(await S.UpdateAsync(u.Id, new UpdateAccountRequest { RoleId = AdminRole }), 400, "nâng tài khoản lên Quản trị viên"); }

    [Fact, UT("CreateAsync", 'A', "", "RoleId = Admin", "400", "Không tạo Quản trị viên tại đây.")]
    public async Task CreateAdmin_blocked()
    {
        var r = new CreateAccountRequest { Username = Uniq(), FullName = "Nguyễn Văn A", Phone = Phone(), Email = Uniq("m") + "@ut.vn", RoleId = AdminRole };
        Is(await S.CreateAsync(r), 400, "register-admin");
    }

    [Fact, UT("UpdateAsync", 'A', "Người chơi đang bị khóa", "RoleId = Owner", "400", "Tài khoản đang bị khóa, hãy mở khóa trước khi đổi vai trò.")]
    public async Task ChangeRoleWhileLocked_blocked() { var u = await User(active: false); Is(await S.UpdateAsync(u.Id, new UpdateAccountRequest { RoleId = OwnerRole }), 400, "mở khóa trước"); }

    // ---------------- AU-3: xóa khi còn đơn sắp tới
    [Fact, UT("DeleteAsync", 'A', "Người chơi có đơn PAID ca sắp tới, ví đã về 0", "id", "400", "Tài khoản còn lịch đặt sân chưa diễn ra")]
    public async Task Delete_withUpcomingBooking_blocked()
    {
        var (_, _, c, _) = await Venue();
        var p = await User(balance: 100_000);
        Is(await Booking.CreateBookingAsync(p.Id, new() { CourtSlotId = (await Slot(c, Hour(5))).Id }), 201);
        await using (var db = Db()) await db.Wallets.Where(w => w.UserId == p.Id).ExecuteUpdateAsync(x => x.SetProperty(w => w.Balance, 0).SetProperty(w => w.FrozenBalance, 0));
        Is(await S.DeleteAsync(p.Id), 400, "lịch đặt sân chưa diễn ra");
    }

    // ---------------- AU-4: Fair Play
    [Fact, UT("UpdateAsync", 'A', "Người chơi điểm 100", "FairPlayScore = 80", "400", "Không sửa trực tiếp điểm Fair Play.")]
    public async Task UpdateFairPlay_blocked() { var u = await User(); Is(await S.UpdateAsync(u.Id, new UpdateAccountRequest { FairPlayScore = 80 }), 400, "Fair Play"); }

    [Fact, UT("UpdateAsync", 'B', "Người chơi điểm 100", "FairPlayScore = 100 (không đổi), IsActive = true", "200 (bỏ qua điểm không đổi)")]
    public async Task UpdateFairPlay_sameValue_ignored() { var u = await User(); Is(await S.UpdateAsync(u.Id, new UpdateAccountRequest { FairPlayScore = 100, IsActive = true }), 200); }

    // ---------------- AU-5: tài khoản đã xóa
    [Fact, UT("ToggleStatusAsync / UpdateAsync / GetByIdAsync", 'A', "Tài khoản đã xóa", "Mở khóa, sửa, xem chi tiết", "400, 400, 200 kèm IsDeleted = true", "Tài khoản đã bị xóa, không thể thay đổi.")]
    public async Task DeletedAccount_readOnly()
    {
        var u = await User();
        Is(await S.DeleteAsync(u.Id), 200);
        Is(await S.ToggleStatusAsync(u.Id), 400, "đã bị xóa");
        Is(await S.UpdateAsync(u.Id, new UpdateAccountRequest { IsActive = true }), 400, "đã bị xóa");
        Assert.True((await S.GetByIdAsync(u.Id)).Data!.IsDeleted);
    }

    // ---------------- AU-8, AO-5: lọc, phân trang, trường mới
    [Fact, UT("GetPagedAsync", 'N', "Có chủ sân đã eKYC, 1 cơ sở", "keyword = username, roleId = Owner, page = 1",
        "200; đúng 1 dòng, VerificationStatus = APPROVED, FacilityCount = 1")]
    public async Task Paged_filtersAndOwnerFields()
    {
        var o = await Owner(); await Facility(o);
        var r = await S.GetPagedAsync(new AccountFilterRequest { Keyword = o.Username, RoleId = OwnerRole, Page = 1, PageSize = 10 });
        Is(r, 200);
        var item = Assert.Single(r.Data!.Items);
        Assert.Equal(1, r.Data.TotalItems);
        Assert.Equal(UserProfileService.Approved, item.VerificationStatus);
        Assert.Equal(1, item.FacilityCount);
    }

    [Fact, UT("GetAllAsync", 'N', "Có người chơi đang hoạt động", "keyword = SĐT dạng +84, isActive = true", "200; tìm ra người đó")]
    public async Task GetAll_keywordPhone84()
    {
        var u = await User();
        var r = await S.GetAllAsync(new AccountFilterRequest { Keyword = "+84" + u.Phone[1..], IsActive = true });
        Assert.Contains(r.Data!, a => a.Id == u.Id);
    }

    // ---------------- AO-2, AO-3, AO-4: eKYC
    [Fact, UT("RevokeVerificationAsync", 'N', "Chủ sân đã eKYC", "Thu hồi kèm lý do", "200; REVOKED, không tạo được cơ sở mới, nhận thông báo", "Đã thu hồi xác minh")]
    public async Task Revoke_approved()
    {
        var o = await User("Owner");
        var v = await Verify(o, UserProfileService.Approved);
        var admin = await User("Admin");
        var r = await P.RevokeVerificationAsync(admin.Id, v.Id, "Giấy tờ giả");
        Is(r, 200, "thu hồi");
        Assert.Equal(UserProfileService.Revoked, r.Data!.Status);
        Assert.Equal("Giấy tờ giả", r.Data.RejectReason);
        Is(await Svc<IFacilityService>().CreateFacilityAsync(o.Id, new CreateFacilityRequest { Name = "Sân mới" }), 403, "eKYC");
        await using var db = Db();
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == o.Id && n.Title == "Xác minh danh tính đã bị thu hồi"));
    }

    [Fact, UT("RevokeVerificationAsync", 'A', "Hồ sơ đang PENDING", "Thu hồi", "400", "Chỉ thu hồi được hồ sơ đã duyệt")]
    public async Task Revoke_pending_blocked()
    {
        var v = await Verify(await User("Owner"), UserProfileService.Pending);
        Is(await P.RevokeVerificationAsync((await User("Admin")).Id, v.Id, "x"), 400, "đã duyệt");
    }

    [Fact, UT("RevokeVerificationAsync", 'A', "Hồ sơ đã duyệt", "Lý do rỗng", "400", "Vui lòng nhập lý do thu hồi")]
    public async Task Revoke_noReason() { var v = await Verify(await User("Owner"), UserProfileService.Approved); Is(await P.RevokeVerificationAsync(Guid.NewGuid(), v.Id, " "), 400, "lý do"); }

    [Fact, UT("ReviewVerificationAsync", 'A', "Hồ sơ PENDING", "2 Admin cùng bấm duyệt / từ chối một lúc", "Đúng 1 lượt 200, lượt còn lại 400", "Hồ sơ đã được xử lý trước đó")]
    public async Task Review_concurrent_onlyOneWins()
    {
        var v = await Verify(await User("Owner"), UserProfileService.Pending);
        var a1 = await User("Admin"); var a2 = await User("Admin");
        var results = await Task.WhenAll(
            Svc<IUserProfileService>().ReviewVerificationAsync(a1.Id, v.Id, true, null),
            Svc<IUserProfileService>().ReviewVerificationAsync(a2.Id, v.Id, false, "Ảnh mờ"));
        Assert.Equal(1, results.Count(r => r.StatusCode == 200));
        Assert.Equal(1, results.Count(r => r.StatusCode == 400));
    }

    [Fact, UT("ReviewVerificationAsync / GetVerificationsAsync", 'A', "Hồ sơ PENDING của tài khoản đã xóa", "Duyệt; xem danh sách", "400; hồ sơ không còn trong danh sách", "Tài khoản đã bị xóa, không thể duyệt hồ sơ")]
    public async Task Review_deletedAccount_blocked_andHidden()
    {
        var u = await User("Owner");
        var v = await Verify(u, UserProfileService.Pending);
        Is(await S.DeleteAsync(u.Id), 200);
        Is(await P.ReviewVerificationAsync((await User("Admin")).Id, v.Id, true, null), 400, "đã bị xóa");
        var list = await P.GetVerificationsAsync(null, u.Phone, 1, 50);
        Assert.DoesNotContain(list.Data!.Items, x => x.Id == v.Id);
    }

    [Fact, UT("GetVerificationsAsync", 'N', "Hồ sơ của chủ sân đang bị khóa", "status = REVOKED / keyword = SĐT", "200; status REVOKED hợp lệ; AccountIsActive = false")]
    public async Task List_revokedFilter_andAccountIsActive()
    {
        Is(await P.GetVerificationsAsync("REVOKED", null, 1, 5), 200);
        var o = await User("Owner", active: false);
        await Verify(o, UserProfileService.Pending);
        var r = await P.GetVerificationsAsync(null, o.Phone, 1, 5);
        Assert.False(Assert.Single(r.Data!.Items).AccountIsActive);
    }
}
