using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using Xunit;

namespace SportNexus.ServiceTests;

public abstract class ReviewBase(DbFixture fx) : TestBase(fx)
{
    /// <summary>Người chơi đã đặt sân, được chủ sân check-in và (mặc định) đã check-out (đủ điều kiện đánh giá đơn này).</summary>
    protected async Task<(Account owner, Facility fac, Account player, Guid booking)> Played(bool checkOut = true)
    {
        var (o, f, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Min(20));
        var bs = Svc<IBookingService>();
        Is(await bs.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        Is(await bs.OwnerManualCheckInAsync(o.Id, b, new()), 200);
        if (checkOut) await CheckOut(c => c.BookingParticipant!.BookingId == b);
        return (o, f, p, b);
    }

    /// <summary>Đóng các lượt check-in khớp điều kiện (như chủ sân kết thúc ca)</summary>
    protected async Task CheckOut(System.Linq.Expressions.Expression<Func<CheckInLog, bool>> match)
    {
        await using var db = Db();
        foreach (var l in await db.CheckInLogs.Where(match).ToListAsync()) { l.CheckedOutAt = DateTimeOffset.UtcNow; l.CheckOutType = CheckOutType.OWNER; }
        await db.SaveChangesAsync();
    }

    /// <summary>Đánh giá 4 sao ghi thẳng vào DB cho cơ sở của chủ sân mới.</summary>
    protected async Task<(Account owner, Facility fac, Account player, Guid review)> Review(int rating = 4, string? reply = null)
    {
        var (o, f, _, _) = await Venue(); var p = await User();
        var r = await Add(new FacilityReview { Id = Guid.NewGuid(), FacilityId = f.Id, UserId = p.Id, Rating = rating, Comment = Uniq("Sân đẹp "), OwnerReply = reply, RepliedAt = reply == null ? null : Now });
        return (o, f, p, r.Id);
    }
}

public class FacilityReviewServiceTests(DbFixture fx) : ReviewBase(fx)
{
    IFacilityReviewService S => Svc<IFacilityReviewService>();

    [Fact, UT("CheckEligibilityAsync", 'N', "Người chơi đã check-in và check-out ở đơn đặt sân", "bookingId", "200, CanReview = true", "Success")]
    public async Task CheckEligibilityAsync_01() { var (_, _, p, b) = await Played(); var r = await S.CheckEligibilityAsync(p.Id, new() { BookingId = b }); Is(r, 200); Assert.True(r.Data!.CanReview); }

    [Fact, UT("CheckEligibilityAsync", 'B', "Người chơi không có trong đơn đặt sân", "bookingId của người khác", "200, CanReview = false, lý do: cần check-in")]
    public async Task CheckEligibilityAsync_02() { var (_, _, _, b) = await Played(); var r = await S.CheckEligibilityAsync((await User()).Id, new() { BookingId = b }); Is(r, 200); Assert.False(r.Data!.CanReview); Assert.Contains("check-in", r.Data.Reason); }

    [Fact, UT("CheckEligibilityAsync", 'B', "Người chơi đã check-in, chưa check-out", "bookingId", "200, CanReview = false, lý do: cần check-out")]
    public async Task CheckEligibilityAsync_03() { var (_, _, p, b) = await Played(checkOut: false); var r = await S.CheckEligibilityAsync(p.Id, new() { BookingId = b }); Is(r, 200); Assert.False(r.Data!.CanReview); Assert.Contains("check-out", r.Data.Reason); }

    [Fact, UT("CreateAsync", 'N', "Người chơi đã check-in và check-out", "BookingId, Rating = 5, Comment", "201 + tên sân con, giờ chơi", "Cảm ơn bạn đã đánh giá sân!")]
    public async Task CreateAsync_01()
    {
        var (_, _, p, b) = await Played(); var r = await S.CreateAsync(p.Id, new() { BookingId = b, Rating = 5, Comment = "Sân tốt" });
        Is(r, 201, "Cảm ơn"); Assert.Equal(b, r.Data!.BookingId); Assert.NotNull(r.Data.CourtName); Assert.NotNull(r.Data.PlayedAt); Assert.NotNull(r.Data.EditableUntil);
    }

    [Fact, UT("CreateAsync", 'A', "Người chơi không có trong đơn đặt sân", "BookingId của người khác, Rating = 5", "403", "Bạn cần check-in chơi lượt này trước khi đánh giá.")]
    public async Task CreateAsync_02() { var (_, _, _, b) = await Played(); Is(await S.CreateAsync((await User()).Id, new() { BookingId = b, Rating = 5 }), 403, "check-in"); }

    [Fact, UT("CreateAsync", 'A', "Đã đánh giá đơn này", "Đánh giá lần 2 cùng BookingId", "409", "Bạn đã đánh giá lượt chơi này rồi.")]
    public async Task CreateAsync_03() { var (_, _, p, b) = await Played(); await S.CreateAsync(p.Id, new() { BookingId = b, Rating = 5 }); Is(await S.CreateAsync(p.Id, new() { BookingId = b, Rating = 4 }), 409); }

    [Fact, UT("CreateAsync", 'A', "Chủ sân", "BookingId tại cơ sở của mình", "403", "Bạn không thể tự đánh giá cơ sở của mình.")]
    public async Task CreateAsync_04() { var (o, _, _, b) = await Played(); Is(await S.CreateAsync(o.Id, new() { BookingId = b, Rating = 5 }), 403, "tự đánh giá"); }

    [Fact, UT("CreateAsync", 'B', "", "Rating = 0", "400", "Số sao phải từ 1 đến 5.")]
    public async Task CreateAsync_05() { var (_, _, p, b) = await Played(); Is(await S.CreateAsync(p.Id, new() { BookingId = b, Rating = 0 }), 400, "1 đến 5"); }

    [Fact, UT("CreateAsync", 'B', "", "Rating = 6", "400", "Số sao phải từ 1 đến 5.")]
    public async Task CreateAsync_06() { var (_, _, p, b) = await Played(); Is(await S.CreateAsync(p.Id, new() { BookingId = b, Rating = 6 }), 400); }

    [Fact, UT("CreateAsync", 'B', "", "Comment 1001 ký tự", "400", "Nội dung đánh giá tối đa 1000 ký tự.")]
    public async Task CreateAsync_07() { var (_, _, p, b) = await Played(); Is(await S.CreateAsync(p.Id, new() { BookingId = b, Rating = 5, Comment = new string('c', 1001) }), 400, "1000"); }

    [Fact, UT("CreateAsync", 'A', "", "BookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân.")]
    public async Task CreateAsync_08() => Is(await S.CreateAsync((await User()).Id, new() { BookingId = Guid.NewGuid(), Rating = 5 }), 404);

    [Fact, UT("CreateAsync", 'A', "Người chơi đã check-in, chưa check-out", "BookingId, Rating = 5", "403", "Bạn chỉ được đánh giá sau khi đã check-out (kết thúc lượt chơi).")]
    public async Task CreateAsync_09() { var (_, _, p, b) = await Played(checkOut: false); Is(await S.CreateAsync(p.Id, new() { BookingId = b, Rating = 5 }), 403, "check-out"); }

    [Fact, UT("CreateAsync", 'B', "", "Không truyền lượt chơi / truyền cả BookingId và LfgCardId", "400", "Vui lòng chọn đúng 1 lượt chơi cần đánh giá")]
    public async Task CreateAsync_10()
    {
        var (_, _, p, b) = await Played();
        Is(await S.CreateAsync(p.Id, new() { Rating = 5 }), 400, "đúng 1 lượt chơi");
        Is(await S.CreateAsync(p.Id, new() { BookingId = b, LfgCardId = Guid.NewGuid(), Rating = 5 }), 400, "đúng 1 lượt chơi");
    }

    [Fact, UT("CreateAsync", 'N', "Người chơi đã chơi 2 đơn khác nhau tại cùng cơ sở", "Đánh giá từng đơn", "201 cả 2", "Cảm ơn bạn đã đánh giá sân!")]
    public async Task CreateAsync_11()
    {
        var (o, f, p, b1) = await Played();
        var c = await Court(f, await Sport());
        var sl = await Slot(c, Min(30)); var bs = Svc<IBookingService>();
        Is(await bs.CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b2; await using (var db = Db()) b2 = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        Is(await bs.OwnerManualCheckInAsync(o.Id, b2, new()), 200);
        await CheckOut(l => l.BookingParticipant!.BookingId == b2);
        Is(await S.CreateAsync(p.Id, new() { BookingId = b1, Rating = 5 }), 201);
        Is(await S.CreateAsync(p.Id, new() { BookingId = b2, Rating = 3 }), 201);
    }

    [Fact, UT("CreateAsync", 'N', "Người nhận suất kèo LFG đã check-in và check-out", "LfgCardId, Rating = 4", "201, gắn với kèo", "Cảm ơn bạn đã đánh giá sân!")]
    public async Task CreateAsync_12()
    {
        var (_, _, c, _) = await Venue(); var h = await User(balance: 1_000_000); var sl = await Slot(c, Hour(72), price: 150_000);
        var lfg = Svc<ILfgService>();
        var card = await lfg.CreateAsync(h.Id, new() { CourtSlotId = sl.Id, SlotsNeeded = 2, Description = Uniq("Giao lưu ") }); Is(card, 201);
        var p = await User(balance: 500_000); Is(await lfg.ClaimSlotAsync(p.Id, card.Data!.Id), 200);
        await using (var db = Db())
        {
            var lp = await db.LfgParticipants.FirstAsync(x => x.LfgCardId == card.Data.Id && x.UserId == p.Id);
            db.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = c.FacilityId, LfgParticipantId = lp.Id, CheckedOutAt = DateTimeOffset.UtcNow, CheckOutType = CheckOutType.AUTO });
            await db.SaveChangesAsync();
        }
        var r = await S.CreateAsync(p.Id, new() { LfgCardId = card.Data.Id, Rating = 4 });
        Is(r, 201); Assert.Equal(card.Data.Id, r.Data!.LfgCardId); Assert.Null(r.Data.BookingId); Assert.Equal(c.Name, r.Data.CourtName);
    }

    [Fact, UT("UpdateAsync", 'N', "Đánh giá của chính mình", "Rating = 3", "200", "Cập nhật đánh giá thành công.")]
    public async Task UpdateAsync_01() { var (_, _, p, r) = await Review(); Is(await S.UpdateAsync(p.Id, r, new() { Rating = 3 }), 200, "Cập nhật"); }

    [Fact, UT("UpdateAsync", 'A', "", "Không truyền Rating và Comment", "400", "Vui lòng nhập số sao hoặc nội dung cần sửa.")]
    public async Task UpdateAsync_02() { var (_, _, p, r) = await Review(); Is(await S.UpdateAsync(p.Id, r, new()), 400, "số sao hoặc nội dung"); }

    [Fact, UT("UpdateAsync", 'A', "Đánh giá của người khác", "Rating = 1", "403", "Bạn chỉ có thể sửa đánh giá của chính mình.")]
    public async Task UpdateAsync_03() { var (_, _, _, r) = await Review(); Is(await S.UpdateAsync((await User()).Id, r, new() { Rating = 1 }), 403); }

    [Fact, UT("UpdateAsync", 'B', "Đánh giá của chính mình", "Rating = 6", "400", "Số sao phải từ 1 đến 5.")]
    public async Task UpdateAsync_04() { var (_, _, p, r) = await Review(); Is(await S.UpdateAsync(p.Id, r, new() { Rating = 6 }), 400); }

    [Fact, UT("UpdateAsync", 'A', "", "reviewId không tồn tại", "404", "Không tìm thấy đánh giá.")]
    public async Task UpdateAsync_05() => Is(await S.UpdateAsync((await User()).Id, Guid.NewGuid(), new() { Rating = 3 }), 404);

    [Fact, UT("UpdateAsync", 'A', "Đánh giá đã được sửa 1 lần", "Sửa lần 2", "400", "Bạn đã sửa đánh giá này 1 lần, không thể sửa thêm.")]
    public async Task UpdateAsync_06()
    {
        var (_, _, p, r) = await Review();
        Is(await S.UpdateAsync(p.Id, r, new() { Rating = 3 }), 200);
        Is(await S.UpdateAsync(p.Id, r, new() { Rating = 2 }), 400, "1 lần");
    }

    [Fact, UT("UpdateAsync", 'A', "Đánh giá tạo cách đây 49 giờ, chưa sửa", "Rating = 3", "400", "Chỉ được sửa đánh giá trong 48 giờ kể từ lúc đánh giá.")]
    public async Task UpdateAsync_07()
    {
        var (_, _, p, r) = await Review();
        await using (var db = Db()) { (await db.FacilityReviews.FindAsync(r))!.CreatedAt = DateTimeOffset.UtcNow.AddHours(-49); await db.SaveChangesAsync(); }
        Is(await S.UpdateAsync(p.Id, r, new() { Rating = 3 }), 400, "48 giờ");
    }

    [Fact, UT("UpdateAsync", 'N', "Đánh giá chưa sửa", "Gửi lại y nguyên số sao cũ, rồi sửa thật", "200 cả 2 (gửi y nguyên không tính lượt sửa)", "Cập nhật đánh giá thành công.")]
    public async Task UpdateAsync_08()
    {
        var (_, _, p, r) = await Review(4);
        Is(await S.UpdateAsync(p.Id, r, new() { Rating = 4 }), 200);
        Is(await S.UpdateAsync(p.Id, r, new() { Rating = 5 }), 200);
    }

    [Fact, UT("DeleteAsync", 'N', "Đánh giá của chính mình", "reviewId", "200", "Đã xóa đánh giá.")]
    public async Task DeleteAsync_01() { var (_, _, p, r) = await Review(); Is(await S.DeleteAsync(p.Id, r), 200, "Đã xóa"); }

    [Fact, UT("DeleteAsync", 'N', "Đánh giá của người khác", "Admin xóa (isAdmin = true)", "200", "Đã xóa đánh giá.")]
    public async Task DeleteAsync_02() { var (_, _, _, r) = await Review(); Is(await S.DeleteAsync((await User("Admin")).Id, r, true), 200); }

    [Fact, UT("DeleteAsync", 'A', "Đánh giá của người khác", "Người chơi khác xóa", "403", "Bạn chỉ có thể xóa đánh giá của chính mình.")]
    public async Task DeleteAsync_03() { var (_, _, _, r) = await Review(); Is(await S.DeleteAsync((await User()).Id, r), 403); }

    [Fact, UT("DeleteAsync", 'A', "", "reviewId không tồn tại", "404", "Không tìm thấy đánh giá.")]
    public async Task DeleteAsync_04() => Is(await S.DeleteAsync((await User()).Id, Guid.NewGuid()), 404);

    [Fact, UT("GetByIdAsync", 'N', "Đánh giá tồn tại", "reviewId", "200", "Success")]
    public async Task GetByIdAsync_01() { var (_, _, _, r) = await Review(); Is(await S.GetByIdAsync(r), 200); }

    [Fact, UT("GetByIdAsync", 'A', "", "reviewId không tồn tại", "404", "Không tìm thấy đánh giá.")]
    public async Task GetByIdAsync_02() => Is(await S.GetByIdAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetMyReviewsAsync", 'N', "Người chơi có 1 đánh giá", "page 1", "200 + 1 đánh giá", "Success")]
    public async Task GetMyReviewsAsync_01() { var (_, _, p, _) = await Review(); Assert.Single((await S.GetMyReviewsAsync(p.Id, 1, 10)).Data!.Items); }

    [Fact, UT("GetMyReviewsAsync", 'B', "Chưa đánh giá sân nào", "page 1", "200 + rỗng", "Bạn chưa đánh giá sân nào")]
    public async Task GetMyReviewsAsync_02() => Is(await S.GetMyReviewsAsync((await User()).Id, 1, 10), 200, "chưa đánh giá");
}

public class OwnerFacilityReviewServiceTests(DbFixture fx) : ReviewBase(fx)
{
    IOwnerFacilityReviewService S => Svc<IOwnerFacilityReviewService>();

    [Fact, UT("GetReviewsAsync", 'N', "Cơ sở có 1 đánh giá 4 sao chưa phản hồi", "FacilityId, Rating = 4, Replied = false", "200 + 1 đánh giá", "Success")]
    public async Task GetReviewsAsync_01() { var (o, f, _, _) = await Review(); Assert.Single((await S.GetReviewsAsync(o.Id, new() { FacilityId = f.Id, Rating = 4, Replied = false })).Data!.Items); }

    [Fact, UT("GetReviewsAsync", 'B', "", "Rating = 6", "400", "Số sao lọc phải từ 1 đến 5.")]
    public async Task GetReviewsAsync_02() => Is(await S.GetReviewsAsync((await Owner()).Id, new() { Rating = 6 }), 400);

    [Fact, UT("GetReviewsAsync", 'A', "Cơ sở của chủ sân khác", "FacilityId đó", "403", "Bạn không có quyền quản lý cơ sở này.")]
    public async Task GetReviewsAsync_03() { var (_, f, _, _) = await Review(); Is(await S.GetReviewsAsync((await Owner()).Id, new() { FacilityId = f.Id }), 403); }

    [Fact, UT("GetReviewsAsync", 'B', "Chủ sân chưa có đánh giá", "", "200 + rỗng", "Chưa có đánh giá nào phù hợp")]
    public async Task GetReviewsAsync_04() => Is(await S.GetReviewsAsync((await Owner()).Id, new()), 200, "Chưa có đánh giá");

    [Fact, UT("GetStatisticsAsync", 'N', "Cơ sở có 1 đánh giá 4 sao", "facilityId", "200 + điểm trung bình 4, phân bố sao", "Success")]
    public async Task GetStatisticsAsync_01() { var (o, f, _, _) = await Review(); Is(await S.GetStatisticsAsync(o.Id, f.Id), 200); }

    [Fact, UT("GetStatisticsAsync", 'A', "", "facilityId không tồn tại", "404", "Không tìm thấy cơ sở thể thao.")]
    public async Task GetStatisticsAsync_02() => Is(await S.GetStatisticsAsync((await Owner()).Id, Guid.NewGuid()), 404);

    [Fact, UT("ReplyAsync", 'N', "Đánh giá chưa phản hồi", "Reply = \"Cảm ơn bạn\"", "201; lưu phản hồi, thông báo người đánh giá", "Đã phản hồi đánh giá.")]
    public async Task ReplyAsync_01() { var (o, _, _, r) = await Review(); Is(await S.ReplyAsync(o.Id, r, new() { Reply = "Cảm ơn bạn" }), 201, "Đã phản hồi"); }

    [Fact, UT("ReplyAsync", 'A', "Đánh giá đã có phản hồi", "Reply mới", "409", "Bạn đã phản hồi đánh giá này. Vui lòng dùng chức năng sửa phản hồi.")]
    public async Task ReplyAsync_02() { var (o, _, _, r) = await Review(reply: "Đã trả lời"); Is(await S.ReplyAsync(o.Id, r, new() { Reply = "x" }), 409); }

    [Fact, UT("ReplyAsync", 'A', "Đánh giá chưa phản hồi", "Reply rỗng", "400", "Vui lòng nhập nội dung phản hồi.")]
    public async Task ReplyAsync_03() { var (o, _, _, r) = await Review(); Is(await S.ReplyAsync(o.Id, r, new() { Reply = "" }), 400, "nội dung phản hồi"); }

    [Fact, UT("ReplyAsync", 'A', "Đánh giá thuộc cơ sở khác", "Reply", "403", "Bạn chỉ có thể phản hồi đánh giá thuộc cơ sở của mình.")]
    public async Task ReplyAsync_04() { var (_, _, _, r) = await Review(); Is(await S.ReplyAsync((await Owner()).Id, r, new() { Reply = "x" }), 403); }

    [Fact, UT("ReplyAsync", 'A', "", "reviewId không tồn tại", "404", "Không tìm thấy đánh giá.")]
    public async Task ReplyAsync_05() => Is(await S.ReplyAsync((await Owner()).Id, Guid.NewGuid(), new() { Reply = "x" }), 404);

    [Fact, UT("UpdateReplyAsync", 'N', "Đánh giá đã có phản hồi", "Reply mới", "200", "Đã cập nhật phản hồi.")]
    public async Task UpdateReplyAsync_01() { var (o, _, _, r) = await Review(reply: "Cũ"); Is(await S.UpdateReplyAsync(o.Id, r, new() { Reply = "Mới" }), 200); }

    [Fact, UT("UpdateReplyAsync", 'A', "Đánh giá chưa có phản hồi", "Reply mới", "404", "Đánh giá này chưa có phản hồi để sửa.")]
    public async Task UpdateReplyAsync_02() { var (o, _, _, r) = await Review(); Is(await S.UpdateReplyAsync(o.Id, r, new() { Reply = "Mới" }), 404, "chưa có phản hồi"); }

    [Fact, UT("UpdateReplyAsync", 'A', "Đánh giá đã có phản hồi", "Reply = \"  \"", "400", "Vui lòng nhập nội dung phản hồi.")]
    public async Task UpdateReplyAsync_03() { var (o, _, _, r) = await Review(reply: "Cũ"); Is(await S.UpdateReplyAsync(o.Id, r, new() { Reply = "  " }), 400); }

    [Fact, UT("DeleteReplyAsync", 'N', "Đánh giá đã có phản hồi", "reviewId", "200", "Đã xóa phản hồi.")]
    public async Task DeleteReplyAsync_01() { var (o, _, _, r) = await Review(reply: "Cũ"); Is(await S.DeleteReplyAsync(o.Id, r), 200, "Đã xóa"); }

    [Fact, UT("DeleteReplyAsync", 'A', "Đánh giá chưa có phản hồi", "reviewId", "404", "Đánh giá này chưa có phản hồi để xóa.")]
    public async Task DeleteReplyAsync_02() { var (o, _, _, r) = await Review(); Is(await S.DeleteReplyAsync(o.Id, r), 404); }

    [Fact, UT("DeleteReplyAsync", 'A', "Đánh giá thuộc cơ sở khác", "reviewId", "403", "Bạn chỉ có thể phản hồi đánh giá thuộc cơ sở của mình.")]
    public async Task DeleteReplyAsync_03() { var (_, _, _, r) = await Review(reply: "Cũ"); Is(await S.DeleteReplyAsync((await Owner()).Id, r), 403); }
}

public class AdminFacilityReviewServiceTests(DbFixture fx) : ReviewBase(fx)
{
    IAdminFacilityReviewService S => Svc<IAdminFacilityReviewService>();

    [Fact, UT("GetReviewsAsync", 'N', "Có đánh giá của người chơi U", "UserId = U, Status = visible", "200 + 1 đánh giá", "Success")]
    public async Task GetReviewsAsync_01() { var (_, _, p, _) = await Review(); Assert.Single((await S.GetReviewsAsync(new() { UserId = p.Id, Status = "visible" })).Data!.Items); }

    [Fact, UT("GetReviewsAsync", 'B', "", "Rating = 0", "400", "Số sao lọc phải từ 1 đến 5.")]
    public async Task GetReviewsAsync_02() => Is(await S.GetReviewsAsync(new() { Rating = 0 }), 400);

    [Fact, UT("GetReviewsAsync", 'A', "", "FromDate sau ToDate", "400", "Ngày bắt đầu không được lớn hơn ngày kết thúc.")]
    public async Task GetReviewsAsync_03() => Is(await S.GetReviewsAsync(new() { FromDate = Now, ToDate = Now.AddDays(-1) }), 400);

    [Fact, UT("GetReviewsAsync", 'A', "", "Status = \"deleted\"", "400", "status chỉ nhận: all, visible, hidden.")]
    public async Task GetReviewsAsync_04() => Is(await S.GetReviewsAsync(new() { Status = "deleted" }), 400);

    [Fact, UT("GetReviewsAsync", 'B', "", "Keyword không khớp", "200 + rỗng", "Không có đánh giá nào phù hợp")]
    public async Task GetReviewsAsync_05() => Is(await S.GetReviewsAsync(new() { Keyword = Uniq("zz") }), 200, "Không có đánh giá");

    [Fact, UT("GetByIdAsync", 'N', "Đánh giá tồn tại", "reviewId", "200", "Success")]
    public async Task GetByIdAsync_01() { var (_, _, _, r) = await Review(); Is(await S.GetByIdAsync(r), 200); }

    [Fact, UT("GetByIdAsync", 'A', "", "reviewId không tồn tại", "404", "Không tìm thấy đánh giá.")]
    public async Task GetByIdAsync_02() => Is(await S.GetByIdAsync(Guid.NewGuid()), 404);

    [Fact, UT("GetStatisticsAsync", 'N', "Có đánh giá trong hệ thống", "", "200 + tổng số, số bị ẩn, phân bố sao")]
    public async Task GetStatisticsAsync_01() { await Review(); Is(await S.GetStatisticsAsync(), 200); }

    [Fact, UT("HideAsync", 'N', "Đánh giá đang hiển thị", "Reason = \"Ngôn từ xúc phạm\"", "200; IsHidden = true")]
    public async Task HideAsync_01() { var (_, _, _, r) = await Review(); Is(await S.HideAsync((await User("Admin")).Id, r, new() { Reason = "Ngôn từ xúc phạm" }), 200); }

    [Fact, UT("HideAsync", 'A', "", "Reason rỗng", "400", "Vui lòng nhập lý do ẩn đánh giá.")]
    public async Task HideAsync_02() { var (_, _, _, r) = await Review(); Is(await S.HideAsync((await User("Admin")).Id, r, new() { Reason = "" }), 400); }

    [Fact, UT("HideAsync", 'A', "Đánh giá đã bị ẩn", "Ẩn lần 2", "409", "Đánh giá này đã bị ẩn trước đó.")]
    public async Task HideAsync_03() { var (_, _, _, r) = await Review(); var a = await User("Admin"); await S.HideAsync(a.Id, r, new() { Reason = "x" }); Is(await S.HideAsync(a.Id, r, new() { Reason = "x" }), 409); }

    [Fact, UT("HideAsync", 'A', "", "reviewId không tồn tại", "404", "Không tìm thấy đánh giá.")]
    public async Task HideAsync_04() => Is(await S.HideAsync((await User("Admin")).Id, Guid.NewGuid(), new() { Reason = "x" }), 404);

    [Fact, UT("UnhideAsync", 'N', "Đánh giá đang bị ẩn", "reviewId", "200; hiển thị lại")]
    public async Task UnhideAsync_01() { var (_, _, _, r) = await Review(); await S.HideAsync((await User("Admin")).Id, r, new() { Reason = "x" }); Is(await S.UnhideAsync(r), 200); }

    [Fact, UT("UnhideAsync", 'A', "Đánh giá đang hiển thị", "reviewId", "409", "Đánh giá này đang hiển thị.")]
    public async Task UnhideAsync_02() { var (_, _, _, r) = await Review(); Is(await S.UnhideAsync(r), 409); }

    [Fact, UT("UnhideAsync", 'A', "", "reviewId không tồn tại", "404", "Không tìm thấy đánh giá.")]
    public async Task UnhideAsync_03() => Is(await S.UnhideAsync(Guid.NewGuid()), 404);
}

public class ReportServiceTests(DbFixture fx) : ReviewBase(fx)
{
    IReportService S => Svc<IReportService>();

    /// <summary>Người chơi đặt ca sau 48h (100.000đ) rồi khiếu nại đơn đó.</summary>
    async Task<(Account owner, Facility fac, Account player, Guid booking, Guid report)> BookingReport()
    {
        var (o, f, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        var r = await S.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "Sân hỏng", Description = "Đèn không sáng", RequestedRefundPercentage = 50 });
        Is(r, 201);
        return (o, f, p, b, r.Data!.Id);
    }

    [Fact, UT("GetReportReasons", 'N', "", "targetType = null", "200 + lý do của mọi loại", "Report reasons retrieved successfully.")]
    public void GetReportReasons_01() { var r = S.GetReportReasons(null); Assert.Equal(200, r.StatusCode); Assert.NotEmpty(r.Data!); }

    [Fact, UT("GetReportReasons", 'N', "", "targetType = BOOKING", "200 + lý do khiếu nại đơn đặt sân")]
    public void GetReportReasons_02() { var r = S.GetReportReasons("BOOKING"); Assert.Equal(200, r.StatusCode); Assert.NotEmpty(r.Data!); }

    // ---------------- CreateReportAsync
    [Fact, UT("CreateReportAsync", 'N', "Người chơi có đơn đặt sân", "TargetType = BOOKING, BookingId, RequestedRefundPercentage = 50", "201; trạng thái PENDING, thông báo chủ sân", "Gửi đơn báo cáo / khiếu nại thành công.")]
    public async Task CreateReportAsync_01() { var (_, _, _, _, r) = await BookingReport(); Assert.NotEqual(Guid.Empty, r); }

    [Fact, UT("CreateReportAsync", 'N', "Cơ sở tồn tại", "TargetType = FACILITY, FacilityId", "201")]
    public async Task CreateReportAsync_02() { var (_, f, _, _) = await Venue(); Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "FACILITY", FacilityId = f.Id, Reason = "Lừa đảo", Description = "Thu thêm tiền" }), 201); }

    [Fact, UT("CreateReportAsync", 'N', "Người chơi T tồn tại", "TargetType = USER, TargetUserId = T", "201")]
    public async Task CreateReportAsync_03() { var t = await User(); Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "USER", TargetUserId = t.Id, Reason = "Bùng kèo", Description = "Không tới" }), 201); }

    [Fact, UT("CreateReportAsync", 'N', "Bình luận của người khác trong bài viết của tôi", "TargetType = POST_COMMENT, TargetObjectId = commentId", "201; báo cáo gắn người viết bình luận; Admin xử lý ẩn bình luận")]
    public async Task CreateReportAsync_comment()
    {
        var community = Svc<ICommunityService>();
        var author = await User(); var post = (await community.CreatePostAsync(author.Id, new() { Content = "Bài" })).Data!.Id;
        var writer = await User(); var comment = (await community.CreateCommentAsync(writer.Id, post, new() { Content = "Xúc phạm" })).Data!.Id;
        var r = await S.CreateReportAsync(author.Id, new() { TargetType = "POST_COMMENT", TargetObjectId = comment, Reason = "INAPPROPRIATE_COMMENT", Description = "Lời lẽ xúc phạm" });
        Is(r, 201); Assert.Equal(writer.Id, r.Data!.TargetUserId);
        Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r.Data.Id, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Ẩn bình luận", DeleteCommunityPost = true }), 200);
        Assert.DoesNotContain((await community.GetCommentsAsync(post, null, 1, 10)).Data!.Items, x => x.Id == comment);
    }

    [Fact, UT("CreateReportAsync", 'A', "Bình luận của chính mình", "TargetType = POST_COMMENT", "400", "Bạn không thể báo cáo bình luận của chính mình.")]
    public async Task CreateReportAsync_ownComment()
    {
        var community = Svc<ICommunityService>();
        var u = await User(); var post = (await community.CreatePostAsync(u.Id, new() { Content = "Bài" })).Data!.Id;
        var comment = (await community.CreateCommentAsync(u.Id, post, new() { Content = "x" })).Data!.Id;
        Is(await S.CreateReportAsync(u.Id, new() { TargetType = "POST_COMMENT", TargetObjectId = comment, Reason = "x", Description = "x" }), 400, "chính mình");
        Is(await S.CreateReportAsync(u.Id, new() { TargetType = "POST_COMMENT", TargetObjectId = Guid.NewGuid(), Reason = "x", Description = "x" }), 404);
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Báo cáo bài viết spam của A (Fair Play 100)", "RESOLVE_NO_REFUND, DeleteCommunityPost = true, trừ 10 Fair Play", "200; bài bị ẩn (HIDDEN, lý do = ghi chú Admin), A bị trừ 10 điểm và nhận thông báo")]
    public async Task AdminResolveReportAsync_hidePost()
    {
        var community = Svc<ICommunityService>();
        var a = await User(); var post = (await community.CreatePostAsync(a.Id, new() { Content = "Spam" })).Data!.Id;
        var r = await S.CreateReportAsync((await User()).Id, new() { TargetType = "COMMUNITY_POST", TargetObjectId = post, Reason = "SPAM_OR_INAPPROPRIATE_POST", Description = "x" });
        Is(r, 201); Assert.Equal(a.Id, r.Data!.TargetUserId);
        Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r.Data.Id, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Quảng cáo trái phép", DeleteCommunityPost = true, DeductTargetUserFairPlayPoints = 10 }), 200);
        var mine = (await community.GetFeedAsync(new() { AuthorId = a.Id, IncludeRemoved = true }, a.Id)).Data!.Items.Single(x => x.Id == post);
        Assert.Equal("HIDDEN", mine.Status); Assert.Equal("Quảng cáo trái phép", mine.HiddenReason);
        await using var db = Db();
        Assert.Equal(90m, (await db.Accounts.FindAsync(a.Id))!.FairPlayScore);
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == a.Id && n.Title.Contains("bị ẩn")));
    }

    [Fact, UT("CreateReportAsync", 'A', "Bài viết của chính mình", "TargetType = COMMUNITY_POST", "400", "Bạn không thể báo cáo bài viết của chính mình.")]
    public async Task CreateReportAsync_ownPost()
    {
        var a = await User(); var post = (await Svc<ICommunityService>().CreatePostAsync(a.Id, new() { Content = "x" })).Data!.Id;
        Is(await S.CreateReportAsync(a.Id, new() { TargetType = "COMMUNITY_POST", TargetObjectId = post, Reason = "x", Description = "x" }), 400, "chính mình");
    }

    [Fact, UT("CreateReportAsync", 'N', "Có bài viết cộng đồng", "TargetType = COMMUNITY_POST, TargetObjectId = postId", "201")]
    public async Task CreateReportAsync_04() { var a = await User(); var post = (await Svc<ICommunityService>().CreatePostAsync(a.Id, new() { Content = "Spam" })).Data!.Id; Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "COMMUNITY_POST", TargetObjectId = post, Reason = "Spam", Description = "Quảng cáo" }), 201); }

    [Fact, UT("CreateReportAsync", 'A', "", "Reason rỗng", "400", "Vui lòng chọn hoặc nhập lý do báo cáo (Reason).")]
    public async Task CreateReportAsync_05() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "USER", Reason = "", Description = "x" }), 400, "Reason");

    [Fact, UT("CreateReportAsync", 'A', "", "Description rỗng", "400", "Vui lòng nhập mô tả chi tiết sự việc (Description).")]
    public async Task CreateReportAsync_06() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "USER", Reason = "x", Description = "" }), 400, "Description");

    [Fact, UT("CreateReportAsync", 'A', "", "TargetType = \"COURT\"", "400", "TargetType không hợp lệ. Các giá trị hỗ trợ: ...")]
    public async Task CreateReportAsync_07() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "COURT", Reason = "x", Description = "x" }), 400, "TargetType");

    [Fact, UT("CreateReportAsync", 'A', "", "TargetType = BOOKING, không có BookingId", "400", "BookingId là bắt buộc khi khiếu nại đơn đặt sân (TargetType = BOOKING).")]
    public async Task CreateReportAsync_08() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "BOOKING", Reason = "x", Description = "x" }), 400, "BookingId");

    [Fact, UT("CreateReportAsync", 'A', "", "BookingId không tồn tại", "404", "Không tìm thấy đơn đặt sân (Booking not found).")]
    public async Task CreateReportAsync_09() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "BOOKING", BookingId = Guid.NewGuid(), Reason = "x", Description = "x" }), 404);

    [Fact, UT("CreateReportAsync", 'A', "Đơn đặt sân của người khác", "BookingId đó", "403", "Bạn chỉ có thể khiếu nại đơn đặt sân mà bạn là người đặt (Host) hoặc thành viên tham gia (Participant).")]
    public async Task CreateReportAsync_10() { var (_, _, _, b, _) = await BookingReport(); Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "x", Description = "x" }), 403); }

    [Fact, UT("CreateReportAsync", 'A', "Đơn đặt sân đã có khiếu nại đang chờ", "Khiếu nại lần 2", "400", "Bạn đã có một đơn khiếu nại đang chờ xử lý cho đơn đặt sân này.")]
    public async Task CreateReportAsync_11() { var (_, _, p, b, _) = await BookingReport(); Is(await S.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "x", Description = "x" }), 400, "đang chờ xử lý"); }

    [Fact, UT("CreateReportAsync", 'B', "Người chơi có đơn đặt sân", "RequestedRefundPercentage = 101", "400", "RequestedRefundPercentage phải nằm trong khoảng từ 0 đến 100.")]
    public async Task CreateReportAsync_12()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }); Guid b; await using (var db = Db()) b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync();
        Is(await S.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "x", Description = "x", RequestedRefundPercentage = 101 }), 400, "0 đến 100");
    }

    [Fact, UT("CreateReportAsync", 'A', "", "TargetType = FACILITY, không có FacilityId", "400", "FacilityId là bắt buộc khi báo cáo cụm sân (TargetType = FACILITY).")]
    public async Task CreateReportAsync_13() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "FACILITY", Reason = "x", Description = "x" }), 400, "FacilityId");

    [Fact, UT("CreateReportAsync", 'A', "", "FacilityId không tồn tại", "404", "Không tìm thấy cụm sân (Facility not found).")]
    public async Task CreateReportAsync_14() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "FACILITY", FacilityId = Guid.NewGuid(), Reason = "x", Description = "x" }), 404);

    [Fact, UT("CreateReportAsync", 'A', "", "TargetType = USER, TargetUserId = chính mình", "400", "Bạn không thể tự báo cáo chính mình.")]
    public async Task CreateReportAsync_15() { var u = await User(); Is(await S.CreateReportAsync(u.Id, new() { TargetType = "USER", TargetUserId = u.Id, Reason = "x", Description = "x" }), 400, "chính mình"); }

    [Fact, UT("CreateReportAsync", 'A', "", "TargetType = USER, không có TargetUserId", "400", "TargetUserId là bắt buộc khi báo cáo người chơi (TargetType = USER).")]
    public async Task CreateReportAsync_16() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "USER", Reason = "x", Description = "x" }), 400, "TargetUserId");

    [Fact, UT("CreateReportAsync", 'A', "", "TargetUserId không tồn tại", "404", "Không tìm thấy người dùng bị báo cáo (Target user not found).")]
    public async Task CreateReportAsync_17() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "USER", TargetUserId = Guid.NewGuid(), Reason = "x", Description = "x" }), 404);

    [Fact, UT("CreateReportAsync", 'A', "", "TargetType = COMMUNITY_POST, không có TargetObjectId", "400", "TargetObjectId (CommunityPostId) là bắt buộc khi báo cáo bài viết cộng đồng.")]
    public async Task CreateReportAsync_18() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "COMMUNITY_POST", Reason = "x", Description = "x" }), 400, "TargetObjectId");

    [Fact, UT("CreateReportAsync", 'A', "", "TargetObjectId không tồn tại", "404", "Không tìm thấy bài viết cộng đồng (Community post not found).")]
    public async Task CreateReportAsync_19() => Is(await S.CreateReportAsync((await User()).Id, new() { TargetType = "COMMUNITY_POST", TargetObjectId = Guid.NewGuid(), Reason = "x", Description = "x" }), 404);

    [Fact, UT("CreateReportAsync", 'B', "Đơn đã chơi, hết ca 25 giờ trước (hạn khiếu nại 24 giờ)", "TargetType = BOOKING", "400", "Đã quá hạn khiếu nại đơn đặt sân (24 giờ sau khi hết giờ chơi).")]
    public async Task CreateReportAsync_20()
    {
        var (_, _, c, _) = await Venue(); var p = await User(balance: 500_000); var sl = await Slot(c, Hour(48));
        Is(await Svc<IBookingService>().CreateBookingAsync(p.Id, new() { CourtSlotId = sl.Id }), 201);
        Guid b;
        await using (var db = Db()) { var s = await db.CourtSlots.FindAsync(sl.Id); s!.StartTime = Now.AddHours(-26); s.EndTime = Now.AddHours(-25); await db.SaveChangesAsync(); b = await db.Bookings.Where(x => x.CourtSlotId == sl.Id).Select(x => x.Id).FirstAsync(); }
        Is(await S.CreateReportAsync(p.Id, new() { TargetType = "BOOKING", BookingId = b, Reason = "Sân hỏng", Description = "x" }), 400, "quá hạn khiếu nại");
    }

    // ---------------- GetMyReportsAsync / GetReportDetailAsync / UpdateReportAsync / WithdrawReportAsync
    [Fact, UT("GetMyReportsAsync", 'N', "Người chơi có 1 khiếu nại PENDING", "status = PENDING, targetType = BOOKING", "200 + 1 đơn")]
    public async Task GetMyReportsAsync_01() { var (_, _, p, _, _) = await BookingReport(); Assert.Single((await S.GetMyReportsAsync(p.Id, "PENDING", "BOOKING")).Data!); }

    [Fact, UT("GetMyReportsAsync", 'B', "Chưa gửi khiếu nại nào", "status = null", "200 + rỗng")]
    public async Task GetMyReportsAsync_02() => Assert.Empty((await S.GetMyReportsAsync((await User()).Id, null, null)).Data!);

    [Fact, UT("GetReportDetailAsync", 'N', "Người gửi xem đơn của mình", "userRole = Player", "200", "Report detail retrieved successfully.")]
    public async Task GetReportDetailAsync_01() { var (_, _, p, _, r) = await BookingReport(); Is(await S.GetReportDetailAsync(p.Id, "Player", r), 200); }

    [Fact, UT("GetReportDetailAsync", 'N', "Chủ sân bị khiếu nại xem", "userRole = Owner", "200")]
    public async Task GetReportDetailAsync_02() { var (o, _, _, _, r) = await BookingReport(); Is(await S.GetReportDetailAsync(o.Id, "Owner", r), 200); }

    [Fact, UT("GetReportDetailAsync", 'A', "Người không liên quan", "userRole = Player", "403", "Bạn không có quyền xem chi tiết đơn khiếu nại này.")]
    public async Task GetReportDetailAsync_03() { var (_, _, _, _, r) = await BookingReport(); Is(await S.GetReportDetailAsync((await User()).Id, "Player", r), 403); }

    [Fact, UT("GetReportDetailAsync", 'A', "", "reportId không tồn tại", "404", "Không tìm thấy đơn báo cáo/khiếu nại (Report not found).")]
    public async Task GetReportDetailAsync_04() => Is(await S.GetReportDetailAsync((await User()).Id, "Admin", Guid.NewGuid()), 404);

    [Fact, UT("UpdateReportAsync", 'N', "Đơn PENDING của mình", "Description mới, RequestedRefundPercentage = 80", "200", "Cập nhật đơn báo cáo / khiếu nại thành công.")]
    public async Task UpdateReportAsync_01() { var (_, _, p, _, r) = await BookingReport(); Is(await S.UpdateReportAsync(p.Id, r, new() { Description = "Bổ sung", RequestedRefundPercentage = 80 }), 200, "Cập nhật"); }

    [Fact, UT("UpdateReportAsync", 'B', "Đơn PENDING của mình", "RequestedRefundPercentage = -1", "400", "RequestedRefundPercentage phải nằm trong khoảng từ 0 đến 100.")]
    public async Task UpdateReportAsync_02() { var (_, _, p, _, r) = await BookingReport(); Is(await S.UpdateReportAsync(p.Id, r, new() { RequestedRefundPercentage = -1 }), 400); }

    [Fact, UT("UpdateReportAsync", 'A', "Đơn của người khác", "Description mới", "403", "Bạn chỉ có thể chỉnh sửa đơn báo cáo do chính mình tạo.")]
    public async Task UpdateReportAsync_03() { var (_, _, _, _, r) = await BookingReport(); Is(await S.UpdateReportAsync((await User()).Id, r, new() { Description = "x" }), 403); }

    [Fact, UT("UpdateReportAsync", 'A', "Đơn đã rút (WITHDRAWN)", "Description mới", "400", "Chỉ có thể chỉnh sửa đơn báo cáo khi đang ở trạng thái PENDING ...")]
    public async Task UpdateReportAsync_04() { var (_, _, p, _, r) = await BookingReport(); await S.WithdrawReportAsync(p.Id, r, null); Is(await S.UpdateReportAsync(p.Id, r, new() { Description = "x" }), 400, "PENDING"); }

    [Fact, UT("UpdateReportAsync", 'A', "", "reportId không tồn tại", "404", "Không tìm thấy đơn báo cáo/khiếu nại.")]
    public async Task UpdateReportAsync_05() => Is(await S.UpdateReportAsync((await User()).Id, Guid.NewGuid(), new() { Description = "x" }), 404);

    [Fact, UT("WithdrawReportAsync", 'N', "Đơn PENDING của mình", "Note = \"Đã thỏa thuận\"", "200; WITHDRAWN", "Đã rút đơn khiếu nại thành công (WITHDRAWN).")]
    public async Task WithdrawReportAsync_01() { var (_, _, p, _, r) = await BookingReport(); Is(await S.WithdrawReportAsync(p.Id, r, new() { Note = "Đã thỏa thuận" }), 200, "WITHDRAWN"); }

    [Fact, UT("WithdrawReportAsync", 'A', "Đơn đã rút", "Rút lần 2", "400", "Không thể rút đơn khiếu nại ở trạng thái WITHDRAWN.")]
    public async Task WithdrawReportAsync_02() { var (_, _, p, _, r) = await BookingReport(); await S.WithdrawReportAsync(p.Id, r, null); Is(await S.WithdrawReportAsync(p.Id, r, null), 400); }

    [Fact, UT("WithdrawReportAsync", 'A', "Đơn của người khác", "Rút đơn", "403", "Bạn chỉ có thể rút đơn báo cáo do chính mình tạo.")]
    public async Task WithdrawReportAsync_03() { var (_, _, _, _, r) = await BookingReport(); Is(await S.WithdrawReportAsync((await User()).Id, r, null), 403); }

    [Fact, UT("WithdrawReportAsync", 'A', "", "reportId không tồn tại", "404", "Không tìm thấy đơn báo cáo/khiếu nại.")]
    public async Task WithdrawReportAsync_04() => Is(await S.WithdrawReportAsync((await User()).Id, Guid.NewGuid(), null), 404);

    // ---------------- Chủ sân
    [Fact, UT("GetOwnerReportsAsync", 'N', "Cơ sở có 1 khiếu nại", "FacilityId, Status = PENDING", "200 + 1 đơn")]
    public async Task GetOwnerReportsAsync_01() { var (o, f, _, _, _) = await BookingReport(); Is(await S.GetOwnerReportsAsync(o.Id, new() { FacilityId = f.Id, Status = "PENDING" }), 200); }

    [Fact, UT("GetOwnerReportsAsync", 'A', "", "Status = \"OPEN\"", "400", "Trạng thái lọc không hợp lệ. Hỗ trợ: ...")]
    public async Task GetOwnerReportsAsync_02() => Is(await S.GetOwnerReportsAsync((await Owner()).Id, new() { Status = "OPEN" }), 400);

    [Fact, UT("GetOwnerReportsAsync", 'A', "", "TargetType = \"COURT\"", "400", "TargetType không hợp lệ. Hỗ trợ: ...")]
    public async Task GetOwnerReportsAsync_03() => Is(await S.GetOwnerReportsAsync((await Owner()).Id, new() { TargetType = "COURT" }), 400);

    [Fact, UT("GetOwnerReportDetailAsync", 'N', "Khiếu nại thuộc cơ sở của mình", "reportId", "200", "Chi tiết đơn khiếu nại đã được tải thành công.")]
    public async Task GetOwnerReportDetailAsync_01() { var (o, _, _, _, r) = await BookingReport(); Is(await S.GetOwnerReportDetailAsync(o.Id, r), 200); }

    [Fact, UT("GetOwnerReportDetailAsync", 'A', "Khiếu nại thuộc cơ sở khác", "reportId", "403", "Đơn khiếu nại này không thuộc cụm sân do bạn quản lý.")]
    public async Task GetOwnerReportDetailAsync_02() { var (_, _, _, _, r) = await BookingReport(); Is(await S.GetOwnerReportDetailAsync((await Owner()).Id, r), 403); }

    [Fact, UT("GetOwnerReportDetailAsync", 'A', "", "reportId không tồn tại", "404", "Không tìm thấy đơn báo cáo/khiếu nại.")]
    public async Task GetOwnerReportDetailAsync_03() => Is(await S.GetOwnerReportDetailAsync((await Owner()).Id, Guid.NewGuid()), 404);

    [Fact, UT("RespondToReportAsync", 'N', "Khiếu nại PENDING thuộc cơ sở mình", "OwnerResponse = \"Đã sửa đèn\"", "200; OWNER_RESPONDED", "Gửi phản hồi giải trình khiếu nại thành công (OWNER_RESPONDED).")]
    public async Task RespondToReportAsync_01() { var (o, _, _, _, r) = await BookingReport(); Is(await S.RespondToReportAsync(o.Id, r, new() { OwnerResponse = "Đã sửa đèn" }), 200, "OWNER_RESPONDED"); }

    [Fact, UT("RespondToReportAsync", 'A', "", "OwnerResponse rỗng", "400", "Vui lòng nhập nội dung phản hồi / giải trình của chủ sân (OwnerResponse).")]
    public async Task RespondToReportAsync_02() { var (o, _, _, _, r) = await BookingReport(); Is(await S.RespondToReportAsync(o.Id, r, new() { OwnerResponse = "" }), 400); }

    [Fact, UT("RespondToReportAsync", 'A', "Khiếu nại thuộc cơ sở khác", "OwnerResponse", "403", "Bạn không có quyền gửi giải trình cho đơn khiếu nại không thuộc cụm sân của mình.")]
    public async Task RespondToReportAsync_03() { var (_, _, _, _, r) = await BookingReport(); Is(await S.RespondToReportAsync((await Owner()).Id, r, new() { OwnerResponse = "x" }), 403); }

    [Fact, UT("RespondToReportAsync", 'A', "Đơn đã rút", "OwnerResponse", "400", "Chỉ có thể gửi hoặc cập nhật giải trình khi đơn đang ở trạng thái PENDING hoặc OWNER_RESPONDED ...")]
    public async Task RespondToReportAsync_04() { var (o, _, p, _, r) = await BookingReport(); await S.WithdrawReportAsync(p.Id, r, null); Is(await S.RespondToReportAsync(o.Id, r, new() { OwnerResponse = "x" }), 400); }

    [Fact, UT("RespondToReportAsync", 'A', "", "reportId không tồn tại", "404", "Không tìm thấy đơn báo cáo/khiếu nại.")]
    public async Task RespondToReportAsync_05() => Is(await S.RespondToReportAsync((await Owner()).Id, Guid.NewGuid(), new() { OwnerResponse = "x" }), 404);

    [Fact, UT("OwnerAcceptRefundAsync", 'N', "Khiếu nại đơn đặt sân 100.000đ", "RefundPercentage = 50", "200; hoàn 50.000đ về ví khách, đơn RESOLVED_REFUNDED", "Đã chấp thuận khiếu nại và hoàn 50% (50,000 Điểm) về ví khách hàng thành công.")]
    public async Task OwnerAcceptRefundAsync_01() { var (o, _, _, _, r) = await BookingReport(); Is(await S.OwnerAcceptRefundAsync(o.Id, r, new() { RefundPercentage = 50 }), 200, "50%"); }

    [Fact, UT("OwnerAcceptRefundAsync", 'B', "Khiếu nại đơn đặt sân", "RefundPercentage = 0", "400", "Mức phần trăm hoàn tiền (RefundPercentage) phải nằm trong khoảng từ 1 đến 100.")]
    public async Task OwnerAcceptRefundAsync_02() { var (o, _, _, _, r) = await BookingReport(); Is(await S.OwnerAcceptRefundAsync(o.Id, r, new() { RefundPercentage = 0 }), 400, "1 đến 100"); }

    // ---------------- Đẩy realtime thông báo của module Khiếu nại
    [Fact, UT("CreateReportAsync / RespondToReportAsync", 'N', "Người chơi khiếu nại đơn đặt sân", "Tạo khiếu nại, chủ sân phản hồi", "Chủ sân rồi người chơi nhận thông báo realtime")]
    public async Task ReportNotifications_pushedOnCreateAndRespond()
    {
        var (o, _, p, _, r) = await BookingReport();
        Assert.Contains(o.Id, Fakes.Pusher.Users);
        Is(await S.RespondToReportAsync(o.Id, r, new() { OwnerResponse = "Đã sửa đèn" }), 200);
        Assert.Contains(p.Id, Fakes.Pusher.Users);
    }

    [Fact, UT("OwnerAcceptRefundAsync", 'N', "Khiếu nại đơn đặt sân", "Chủ sân đồng ý hoàn 50%", "Người chơi nhận thông báo realtime (sau khi commit)")]
    public async Task ReportNotifications_pushedOnOwnerAccept()
    {
        var (o, _, p, _, r) = await BookingReport();
        Is(await S.OwnerAcceptRefundAsync(o.Id, r, new() { RefundPercentage = 50 }), 200);
        Assert.Contains(p.Id, Fakes.Pusher.Users);
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Khiếu nại đơn đặt sân", "Admin RESOLVE_NO_REFUND", "Người chơi nhận thông báo realtime")]
    public async Task ReportNotifications_pushedOnAdminResolve()
    {
        var (_, _, p, _, r) = await BookingReport();
        int before = Fakes.Pusher.Users.Count(u => u == p.Id);
        Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Đã xác minh" }), 200);
        Assert.True(Fakes.Pusher.Users.Count(u => u == p.Id) > before);
    }

    [Fact, UT("SuspendOverdueFacilitiesAsync", 'N', "Khiếu nại quá hạn phản hồi", "Job tạm ngưng cơ sở", "Chủ sân nhận thông báo \"Cơ sở bị tạm ngưng\" realtime")]
    public async Task ReportNotifications_pushedOnSuspend()
    {
        var (o, _, _, _, r) = await BookingReport();
        await using (var db = Db()) { (await db.SystemReports.FindAsync(r))!.CreatedAt = DateTimeOffset.UtcNow.AddDays(-5); await db.SaveChangesAsync(); }
        int before = Fakes.Pusher.Users.Count(u => u == o.Id);
        Assert.True(await S.SuspendOverdueFacilitiesAsync(DateTimeOffset.UtcNow) >= 1);
        Assert.True(Fakes.Pusher.Users.Count(u => u == o.Id) > before);
    }

    [Fact, UT("OwnerAcceptRefundAsync", 'A', "Khiếu nại cơ sở (không gắn đơn đặt sân)", "RefundPercentage = 50", "400", "Chức năng đồng ý hoàn tiền chỉ áp dụng cho khiếu nại gắn với đơn đặt sân (TargetType = BOOKING).")]
    public async Task OwnerAcceptRefundAsync_03()
    {
        var (o, f, _, _) = await Venue(); var r = await S.CreateReportAsync((await User()).Id, new() { TargetType = "FACILITY", FacilityId = f.Id, Reason = "x", Description = "x" });
        Is(await S.OwnerAcceptRefundAsync(o.Id, r.Data!.Id, new() { RefundPercentage = 50 }), 400, "BOOKING");
    }

    [Fact, UT("OwnerAcceptRefundAsync", 'A', "Khiếu nại đã giải quyết", "Chấp thuận lần 2", "409", "Đơn khiếu nại này đã được giải quyết hoặc đóng ...")]
    public async Task OwnerAcceptRefundAsync_04() { var (o, _, _, _, r) = await BookingReport(); await S.OwnerAcceptRefundAsync(o.Id, r, new() { RefundPercentage = 50 }); Is(await S.OwnerAcceptRefundAsync(o.Id, r, new() { RefundPercentage = 50 }), 409, "đã được giải quyết"); }

    [Fact, UT("OwnerAcceptRefundAsync", 'A', "Khiếu nại thuộc cơ sở khác", "RefundPercentage = 50", "403", "Bạn không có quyền xử lý đơn khiếu nại không thuộc cụm sân của mình.")]
    public async Task OwnerAcceptRefundAsync_05() { var (_, _, _, _, r) = await BookingReport(); Is(await S.OwnerAcceptRefundAsync((await Owner()).Id, r, new() { RefundPercentage = 50 }), 403); }

    [Fact, UT("OwnerAcceptRefundAsync", 'A', "", "reportId không tồn tại", "404", "Không tìm thấy đơn báo cáo/khiếu nại.")]
    public async Task OwnerAcceptRefundAsync_06() => Is(await S.OwnerAcceptRefundAsync((await Owner()).Id, Guid.NewGuid(), null), 404);

    // ---------------- Admin
    [Fact, UT("GetAdminReportsAsync", 'N', "Có khiếu nại của người chơi R", "ReporterId = R, HasOwnerResponded = false", "200 + 1 đơn")]
    public async Task GetAdminReportsAsync_01() { var (_, _, p, _, _) = await BookingReport(); Is(await S.GetAdminReportsAsync(new() { ReporterId = p.Id, HasOwnerResponded = false }), 200); }

    [Fact, UT("GetAdminReportsAsync", 'A', "", "Status = \"DONE\"", "400", "Trạng thái lọc không hợp lệ. Hỗ trợ: ...")]
    public async Task GetAdminReportsAsync_02() => Is(await S.GetAdminReportsAsync(new() { Status = "DONE" }), 400);

    [Fact, UT("GetAdminReportsAsync", 'A', "", "TargetType = \"X\"", "400", "TargetType không hợp lệ. Hỗ trợ: ...")]
    public async Task GetAdminReportsAsync_03() => Is(await S.GetAdminReportsAsync(new() { TargetType = "X" }), 400);

    [Fact, UT("GetAdminReportStatisticsAsync", 'N', "Có khiếu nại ở cơ sở F", "FacilityId = F", "200 + số đơn theo trạng thái / loại")]
    public async Task GetAdminReportStatisticsAsync_01() { var (_, f, _, _, _) = await BookingReport(); Is(await S.GetAdminReportStatisticsAsync(new() { FacilityId = f.Id }), 200); }

    [Fact, UT("GetAdminReportDetailAsync", 'N', "Khiếu nại tồn tại", "reportId", "200")]
    public async Task GetAdminReportDetailAsync_01() { var (_, _, _, _, r) = await BookingReport(); Is(await S.GetAdminReportDetailAsync(r), 200); }

    [Fact, UT("GetAdminReportDetailAsync", 'A', "", "reportId không tồn tại", "404", "Không tìm thấy đơn báo cáo/khiếu nại.")]
    public async Task GetAdminReportDetailAsync_02() => Is(await S.GetAdminReportDetailAsync(Guid.NewGuid()), 404);

    [Fact, UT("AdminResolveReportAsync", 'N', "Khiếu nại đơn đặt sân PENDING", "Decision = REFUND, RefundPercentage = 100, AdminNote", "200; RESOLVED_REFUNDED", "Admin đã phân xử đơn khiếu nại thành công (Trạng thái: RESOLVED_REFUNDED).")]
    public async Task AdminResolveReportAsync_01() { var (_, _, _, _, r) = await BookingReport(); Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "REFUND", RefundPercentage = 100, AdminNote = "Lỗi do sân" }), 200, "RESOLVED_REFUNDED"); }

    [Fact, UT("AdminResolveReportAsync", 'N', "Báo cáo người chơi T (điểm 100)", "Decision = RESOLVE_NO_REFUND, DeductTargetUserFairPlayPoints = 10", "200; T bị trừ 10 điểm Fair Play")]
    public async Task AdminResolveReportAsync_02()
    {
        var t = await User(); var r = await S.CreateReportAsync((await User()).Id, new() { TargetType = "USER", TargetUserId = t.Id, Reason = "Bùng kèo", Description = "x" });
        Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r.Data!.Id, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Vi phạm", DeductTargetUserFairPlayPoints = 10 }), 200);
        await using var db = Db(); Assert.True((await db.Accounts.FindAsync(t.Id))!.FairPlayScore < 100);
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Báo cáo bài viết spam", "Decision = RESOLVE_NO_REFUND, DeleteCommunityPost = true", "200; bài viết bị xóa")]
    public async Task AdminResolveReportAsync_03()
    {
        var a = await User(); var post = (await Svc<ICommunityService>().CreatePostAsync(a.Id, new() { Content = "Spam" })).Data!.Id;
        var r = await S.CreateReportAsync((await User()).Id, new() { TargetType = "COMMUNITY_POST", TargetObjectId = post, Reason = "Spam", Description = "x" });
        Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r.Data!.Id, new() { Decision = "RESOLVE_NO_REFUND", AdminNote = "Gỡ bài", DeleteCommunityPost = true }), 200);
        Is(await Svc<ICommunityService>().GetPostAsync(post, null), 404);
    }

    [Fact, UT("AdminResolveReportAsync", 'N', "Khiếu nại PENDING", "Decision = REJECT", "200; REJECTED")]
    public async Task AdminResolveReportAsync_04() { var (_, _, _, _, r) = await BookingReport(); Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "REJECT", AdminNote = "Không đủ bằng chứng" }), 200, "REJECTED"); }

    [Fact, UT("AdminResolveReportAsync", 'A', "", "AdminNote rỗng", "400", "Vui lòng nhập kết luận / ghi chú phân xử của Admin (AdminNote).")]
    public async Task AdminResolveReportAsync_05() { var (_, _, _, _, r) = await BookingReport(); Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "REJECT", AdminNote = "" }), 400, "AdminNote"); }

    [Fact, UT("AdminResolveReportAsync", 'A', "", "Decision = \"BAN\"", "400", "Decision không hợp lệ. Chỉ hỗ trợ: REFUND, RESOLVE_NO_REFUND, REJECT, FORCE_MAJEURE.")]
    public async Task AdminResolveReportAsync_06() { var (_, _, _, _, r) = await BookingReport(); Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "BAN", AdminNote = "x" }), 400, "Decision"); }

    [Fact, UT("AdminResolveReportAsync", 'B', "Khiếu nại đơn đặt sân", "Decision = REFUND, RefundPercentage = 0", "400", "RefundPercentage phải nằm trong khoảng từ 1 đến 100 khi chọn Decision = REFUND.")]
    public async Task AdminResolveReportAsync_07() { var (_, _, _, _, r) = await BookingReport(); Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "REFUND", RefundPercentage = 0, AdminNote = "x" }), 400, "1 đến 100"); }

    [Fact, UT("AdminResolveReportAsync", 'A', "Báo cáo người chơi (không gắn đơn)", "Decision = REFUND", "400", "Phán quyết REFUND (hoàn tiền) chỉ áp dụng cho khiếu nại gắn với đơn đặt sân ...")]
    public async Task AdminResolveReportAsync_08() { var r = await S.CreateReportAsync((await User()).Id, new() { TargetType = "USER", TargetUserId = (await User()).Id, Reason = "x", Description = "x" }); Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r.Data!.Id, new() { Decision = "REFUND", RefundPercentage = 50, AdminNote = "x" }), 400, "REFUND"); }

    [Fact, UT("AdminResolveReportAsync", 'A', "Khiếu nại đã phân xử", "Phân xử lần 2", "409", "Đơn khiếu nại này đã được giải quyết hoặc đã đóng trước đó ...")]
    public async Task AdminResolveReportAsync_09() { var (_, _, _, _, r) = await BookingReport(); var a = await User("Admin"); await S.AdminResolveReportAsync(a.Id, r, new() { Decision = "REJECT", AdminNote = "x" }); Is(await S.AdminResolveReportAsync(a.Id, r, new() { Decision = "REJECT", AdminNote = "x" }), 409); }

    [Fact, UT("AdminResolveReportAsync", 'A', "", "reportId không tồn tại", "404", "Không tìm thấy đơn báo cáo/khiếu nại.")]
    public async Task AdminResolveReportAsync_10() => Is(await S.AdminResolveReportAsync((await User("Admin")).Id, Guid.NewGuid(), new() { Decision = "REJECT", AdminNote = "x" }), 404);

    [Fact, UT("AdminResolveReportAsync", 'N', "Khiếu nại đơn đặt sân PENDING (đơn PAID 100.000đ, đang giữ escrow)", "Decision = FORCE_MAJEURE, DeductTargetUserFairPlayPoints = 10", "200; RESOLVED_NO_REFUND, không hoàn tiền (đơn vẫn PAID, escrow giữ nguyên cho chủ sân); người khiếu nại nhận 1 mã giảm 5% hạn 30 ngày + thông báo; không ai bị trừ Fair Play", "Admin đã phân xử đơn khiếu nại thành công (Trạng thái: RESOLVED_NO_REFUND).")]
    public async Task AdminResolveReportAsync_forceMajeure()
    {
        var (o, _, p, b, r) = await BookingReport();
        var res = await S.AdminResolveReportAsync((await User("Admin")).Id, r, new() { Decision = "FORCE_MAJEURE", AdminNote = "Mưa bão lớn, bất khả kháng", DeductTargetUserFairPlayPoints = 10 });
        Is(res, 200, "RESOLVED_NO_REFUND");
        Assert.Equal(new[] { 400_000m, 100_000m }, await WalletOf(p.Id));
        await using var db = Db();
        var rep = await db.SystemReports.FindAsync(r);
        Assert.Equal(ReportStatus.RESOLVED_NO_REFUND, rep!.Status); Assert.Equal(0m, rep.RefundedAmount);
        Assert.Equal(BookingStatus.PAID, (await db.Bookings.FindAsync(b))!.Status);
        Assert.False(await db.Transactions.AnyAsync(t => t.ReferenceId == b && t.Type == TransactionType.REFUND));
        var v = await db.Vouchers.SingleAsync(x => x.UserId == p.Id);
        Assert.Equal(5, v.DiscountPercent); Assert.Equal(VoucherStatuses.Active, v.Status); Assert.Equal(b, v.SourceBookingId); Assert.Equal(VoucherSources.ForceMajeure, v.Source);
        Assert.InRange(v.ExpiredDate, DateTimeOffset.UtcNow.AddDays(29), DateTimeOffset.UtcNow.AddDays(31));
        Assert.Equal(100m, (await db.Accounts.FindAsync(o.Id))!.FairPlayScore);
        Assert.Equal(100m, (await db.Accounts.FindAsync(p.Id))!.FairPlayScore);
        Assert.False(await db.FairPlayAdjustments.AnyAsync(h => h.UserId == o.Id || h.UserId == p.Id));
        Assert.True(await db.NotificationLogs.AnyAsync(n => n.UserId == p.Id && n.ReferenceId == r && n.Body.Contains("mã giảm 5%")));
    }

    [Fact, UT("AdminResolveReportAsync", 'A', "Báo cáo người chơi (không gắn đơn)", "Decision = FORCE_MAJEURE", "400; không cấp mã giảm giá", "Phán quyết FORCE_MAJEURE (bất khả kháng do thời tiết) chỉ áp dụng cho khiếu nại gắn với đơn đặt sân (TargetType = BOOKING).")]
    public async Task AdminResolveReportAsync_forceMajeureNotBooking()
    {
        var reporter = await User();
        var r = await S.CreateReportAsync(reporter.Id, new() { TargetType = "USER", TargetUserId = (await User()).Id, Reason = "x", Description = "x" });
        Is(await S.AdminResolveReportAsync((await User("Admin")).Id, r.Data!.Id, new() { Decision = "FORCE_MAJEURE", AdminNote = "x" }), 400, "FORCE_MAJEURE");
        await using var db = Db();
        Assert.False(await db.Vouchers.AnyAsync(x => x.UserId == reporter.Id));
    }
}

public class PromotionServiceTests(DbFixture fx) : TestBase(fx)
{
    IPromotionService S => Svc<IPromotionService>();

    async Task<Guid> Package(string type = "FACILITY", decimal price = 200_000, int days = 7) =>
        (await S.CreatePackageAsync(new() { Name = Uniq("Gói "), TargetType = type, DurationDays = days, Price = price })).Data!.Id;

    [Fact, UT("CreatePackageAsync", 'N', "", "Name, TargetType = FACILITY, 7 ngày, 200.000đ", "201", "Đã tạo gói đẩy tin")]
    public async Task CreatePackageAsync_01() => Is(await S.CreatePackageAsync(new() { Name = "Gói tuần", TargetType = "FACILITY", DurationDays = 7, Price = 200_000 }), 201, "Đã tạo");

    [Fact, UT("CreatePackageAsync", 'A', "", "Name rỗng", "400", "Vui lòng nhập tên gói (tối đa 100 ký tự)")]
    public async Task CreatePackageAsync_02() => Is(await S.CreatePackageAsync(new() { Name = "", TargetType = "FACILITY", DurationDays = 7, Price = 1 }), 400, "tên gói");

    [Fact, UT("CreatePackageAsync", 'A', "", "TargetType = \"USER\"", "400", "targetType chỉ nhận: FACILITY, TOURNAMENT")]
    public async Task CreatePackageAsync_03() => Is(await S.CreatePackageAsync(new() { Name = "G", TargetType = "USER", DurationDays = 7, Price = 1 }), 400, "targetType");

    [Fact, UT("CreatePackageAsync", 'B', "", "DurationDays = 0", "400", "Thời hạn gói phải từ 1 đến 365 ngày")]
    public async Task CreatePackageAsync_04() => Is(await S.CreatePackageAsync(new() { Name = "G", TargetType = "FACILITY", DurationDays = 0, Price = 1 }), 400, "365");

    [Fact, UT("CreatePackageAsync", 'B', "", "DurationDays = 366", "400", "Thời hạn gói phải từ 1 đến 365 ngày")]
    public async Task CreatePackageAsync_05() => Is(await S.CreatePackageAsync(new() { Name = "G", TargetType = "FACILITY", DurationDays = 366, Price = 1 }), 400, "365");

    [Fact, UT("CreatePackageAsync", 'B', "", "Price = 0", "400", "Giá gói phải lớn hơn 0 và không vượt quá 100.000.000 Điểm")]
    public async Task CreatePackageAsync_06() => Is(await S.CreatePackageAsync(new() { Name = "G", TargetType = "FACILITY", DurationDays = 7, Price = 0 }), 400, "Giá gói");

    [Fact, UT("CreatePackageAsync", 'B', "", "Price = 100.000.001", "400", "Giá gói phải lớn hơn 0 và không vượt quá 100.000.000 Điểm")]
    public async Task CreatePackageAsync_07() => Is(await S.CreatePackageAsync(new() { Name = "G", TargetType = "FACILITY", DurationDays = 7, Price = 100_000_001 }), 400, "Giá gói");

    [Fact, UT("CreatePackageAsync", 'B', "", "Description 501 ký tự", "400", "Mô tả tối đa 500 ký tự")]
    public async Task CreatePackageAsync_08() => Is(await S.CreatePackageAsync(new() { Name = "G", TargetType = "FACILITY", DurationDays = 7, Price = 1, Description = new string('d', 501) }), 400, "500");

    [Fact, UT("GetPackagesAsync", 'N', "Có gói FACILITY đang bán", "targetType = FACILITY, includeInactive = false", "200 + danh sách gói", "Success")]
    public async Task GetPackagesAsync_01() { await Package(); Is(await S.GetPackagesAsync("FACILITY", false), 200, "Success"); }

    [Fact, UT("GetPackagesAsync", 'A', "", "targetType = \"USER\"", "400", "targetType chỉ nhận: FACILITY, TOURNAMENT")]
    public async Task GetPackagesAsync_02() => Is(await S.GetPackagesAsync("USER", false), 400);

    [Fact, UT("UpdatePackageAsync", 'N', "Gói tồn tại", "Giá mới 300.000đ, IsActive = false", "200", "Đã cập nhật gói (lượt đã mua giữ nguyên giá và thời hạn cũ)")]
    public async Task UpdatePackageAsync_01() { var id = await Package(); Is(await S.UpdatePackageAsync(id, new() { Name = "Gói mới", TargetType = "FACILITY", DurationDays = 7, Price = 300_000, IsActive = false }), 200, "Đã cập nhật"); }

    [Fact, UT("UpdatePackageAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy gói đẩy tin")]
    public async Task UpdatePackageAsync_02() => Is(await S.UpdatePackageAsync(Guid.NewGuid(), new() { Name = "G", TargetType = "FACILITY", DurationDays = 7, Price = 1 }), 404);

    [Fact, UT("UpdatePackageAsync", 'B', "Gói tồn tại", "Price = -1", "400", "Giá gói phải lớn hơn 0 và không vượt quá 100.000.000 Điểm")]
    public async Task UpdatePackageAsync_03() { var id = await Package(); Is(await S.UpdatePackageAsync(id, new() { Name = "G", TargetType = "FACILITY", DurationDays = 7, Price = -1 }), 400); }

    [Fact, UT("DeletePackageAsync", 'N', "Gói tồn tại", "id", "200", "Đã xóa gói đẩy tin (lượt đang chạy vẫn hiệu lực tới khi hết hạn)")]
    public async Task DeletePackageAsync_01() => Is(await S.DeletePackageAsync(await Package()), 200, "Đã xóa");

    [Fact, UT("DeletePackageAsync", 'A', "", "id không tồn tại", "404", "Không tìm thấy gói đẩy tin")]
    public async Task DeletePackageAsync_02() => Is(await S.DeletePackageAsync(Guid.NewGuid()), 404);

    [Fact, UT("PurchaseAsync", 'N', "Chủ sân ví 1.000.000đ, cơ sở đã duyệt, gói 200.000đ / 7 ngày", "PackageId, TargetId = cơ sở", "201; trừ 200.000đ, đẩy tin 7 ngày", "Đã mua gói \"...\" cho ..., hiệu lực tới ...")]
    public async Task PurchaseAsync_01() { var o = await Owner(balance: 1_000_000); var f = await Facility(o); Is(await S.PurchaseAsync(o.Id, new() { PackageId = await Package(), TargetId = f.Id }), 201, "Đã mua gói"); Assert.Equal(800_000, (await WalletOf(o.Id))[0]); }

    [Fact, UT("PurchaseAsync", 'N', "Cơ sở đang được đẩy tin", "Mua thêm 1 gói 7 ngày", "201; thời hạn nối tiếp lượt hiện tại (14 ngày)")]
    public async Task PurchaseAsync_02()
    {
        var o = await Owner(balance: 1_000_000); var f = await Facility(o); var pk = await Package();
        await S.PurchaseAsync(o.Id, new() { PackageId = pk, TargetId = f.Id }); var r = await S.PurchaseAsync(o.Id, new() { PackageId = pk, TargetId = f.Id });
        Is(r, 201); Assert.True(r.Data!.EndAt > Now.AddDays(13));
    }

    [Fact, UT("PurchaseAsync", 'B', "Chủ sân ví 199.999đ", "Gói 200.000đ", "400", "Số dư ví không đủ (cần 200,000 Điểm, hiện có 199,999 Điểm)")]
    public async Task PurchaseAsync_03() { var o = await Owner(balance: 199_999); var f = await Facility(o); Is(await S.PurchaseAsync(o.Id, new() { PackageId = await Package(), TargetId = f.Id }), 400, "Số dư"); }

    [Fact, UT("PurchaseAsync", 'A', "", "PackageId = Guid.Empty", "400", "Vui lòng chọn gói và cơ sở / giải đấu cần đẩy tin")]
    public async Task PurchaseAsync_04() => Is(await S.PurchaseAsync((await Owner()).Id, new() { TargetId = Guid.NewGuid() }), 400);

    [Fact, UT("PurchaseAsync", 'A', "Gói đã ngừng bán", "PackageId đó", "404", "Gói đẩy tin không tồn tại hoặc đã ngừng bán")]
    public async Task PurchaseAsync_05() { var id = await Package(); await S.DeletePackageAsync(id); Is(await S.PurchaseAsync((await Owner()).Id, new() { PackageId = id, TargetId = Guid.NewGuid() }), 404, "ngừng bán"); }

    [Fact, UT("PurchaseAsync", 'A', "Cơ sở của chủ sân khác", "TargetId đó", "403", "Bạn chỉ đẩy tin được cơ sở của mình")]
    public async Task PurchaseAsync_06() { var f = await Facility(await Owner()); Is(await S.PurchaseAsync((await Owner(balance: 1_000_000)).Id, new() { PackageId = await Package(), TargetId = f.Id }), 403); }

    [Fact, UT("PurchaseAsync", 'A', "Cơ sở chưa duyệt", "TargetId đó", "400", "Cơ sở chưa được duyệt hoặc đang bị khóa, không thể đẩy tin")]
    public async Task PurchaseAsync_07() { var o = await Owner(balance: 1_000_000); var f = await Facility(o, approved: false); Is(await S.PurchaseAsync(o.Id, new() { PackageId = await Package(), TargetId = f.Id }), 400, "chưa được duyệt"); }

    [Fact, UT("PurchaseAsync", 'A', "", "TargetId (cơ sở) không tồn tại", "404", "Không tìm thấy cơ sở")]
    public async Task PurchaseAsync_08() => Is(await S.PurchaseAsync((await Owner()).Id, new() { PackageId = await Package(), TargetId = Guid.NewGuid() }), 404, "cơ sở");

    [Fact, UT("PurchaseAsync", 'A', "", "Gói TOURNAMENT, TargetId không tồn tại", "404", "Không tìm thấy giải đấu")]
    public async Task PurchaseAsync_09() => Is(await S.PurchaseAsync((await Owner()).Id, new() { PackageId = await Package("TOURNAMENT"), TargetId = Guid.NewGuid() }), 404, "giải đấu");

    [Fact, UT("GetPromotionsAsync", 'N', "Chủ sân đã mua 1 lượt", "ownerId, activeOnly = true", "200 + 1 lượt", "Success")]
    public async Task GetPromotionsAsync_01() { var o = await Owner(balance: 1_000_000); var f = await Facility(o); await S.PurchaseAsync(o.Id, new() { PackageId = await Package(), TargetId = f.Id }); Assert.Single((await S.GetPromotionsAsync(o.Id, "FACILITY", true, 1, 10)).Data!.Items); }

    [Fact, UT("GetPromotionsAsync", 'B', "Chủ sân chưa mua", "ownerId", "200 + rỗng", "Chưa có lượt đẩy tin nào")]
    public async Task GetPromotionsAsync_02() => Is(await S.GetPromotionsAsync((await Owner()).Id, null, false, 1, 10), 200, "Chưa có");
}

public class AdminDashboardServiceTests(DbFixture fx) : TestBase(fx)
{
    IAdminDashboardService S => Svc<IAdminDashboardService>();

    [Fact, UT("GetOverviewAsync", 'N', "", "fromDate/toDate = null (mặc định)", "200 + số liệu tổng quan người dùng, cơ sở, đơn, doanh thu", "Success")]
    public async Task GetOverviewAsync_01() => Is(await S.GetOverviewAsync(null, null), 200);

    [Fact, UT("GetOverviewAsync", 'N', "", "30 ngày gần nhất", "200", "Success")]
    public async Task GetOverviewAsync_02() => Is(await S.GetOverviewAsync(DateTime.Today.AddDays(-29), DateTime.Today), 200);

    [Fact, UT("GetOverviewAsync", 'A', "", "fromDate sau toDate", "400", "Ngày bắt đầu không được sau ngày kết thúc")]
    public async Task GetOverviewAsync_03() => Is(await S.GetOverviewAsync(DateTime.Today, DateTime.Today.AddDays(-1)), 400);

    [Fact, UT("GetOverviewAsync", 'B', "", "Khoảng 367 ngày", "400", "Chỉ xem được tối đa 366 ngày mỗi lần")]
    public async Task GetOverviewAsync_04() => Is(await S.GetOverviewAsync(DateTime.Today.AddDays(-366), DateTime.Today), 400, "366");
}
