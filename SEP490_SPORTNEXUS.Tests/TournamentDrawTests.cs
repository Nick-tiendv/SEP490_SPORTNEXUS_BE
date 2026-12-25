using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>Đợt 4: hạt giống, bốc thăm kiểm chứng được, tránh cùng câu lạc bộ gặp nhau sớm</summary>
public class TournamentDrawTests(DbFixture fx) : OpsBase(fx)
{
    static string Sha(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
    async Task<(Account o, Guid tour)> Registered(params Account[] players)
    {
        var (o, _, _, t) = await Tour(max: Math.Max(4, players.Length));
        foreach (var p in players) Is(await Tours.RegisterTournamentAsync(p.Id, t, null), 200);
        return (o, t);
    }
    async Task<TournamentDrawResult> Result(Guid tour) => Prop<TournamentDrawResult>((await Tours.GetDrawAsync(tour)).Data, "result");
    /// <summary>Các cặp vòng 1 (tài khoản) của sơ đồ loại trực tiếp</summary>
    async Task<List<(Guid, Guid)>> Round1(Guid tour, int size) => (await Matches(tour)).Where(m => m.MatchIndex >= size / 2 && m.Participant1 != null && m.Participant2 != null).Select(m => (m.Participant1!.UserId!.Value, m.Participant2!.UserId!.Value)).ToList();

    [Fact, UT("GetDrawAsync", 'N', "Giải ao làng 8 người đang mở đăng ký", "Xem bốc thăm khi chưa đăng nhập, sinh sơ đồ, xem lại", "Trước: có mã cam kết, không có chuỗi bí mật. Sau: SHA256(chuỗi) đúng mã cam kết, tính lại được đúng thứ tự và đúng các cặp vòng 1")]
    public async Task Random_isVerifiable()
    {
        var (o, t) = await Registered(await Players(8));
        var before = (await Tours.GetDrawAsync(t)).Data;
        var commitment = Prop<string>(before, "commitment");
        Assert.False(Prop<bool>(before, "drawn")); Assert.Null(Prop<string?>(before, "secret"));
        Is(await Tours.GenerateBracketAsync(t, o.Id), 200);
        var after = (await Tours.GetDrawAsync(t)).Data; var secret = Prop<string>(after, "secret");
        Assert.Equal(commitment, Sha(secret));
        var r = Prop<TournamentDrawResult>(after, "result");
        Assert.Equal("RANDOM", r.Seeding);
        await using var db = Db();
        var ids = await db.TournamentParticipants.Where(p => p.TournamentId == t).Select(p => p.Id).ToListAsync();
        Assert.Equal(ids.Select(i => i.ToString("D")).OrderBy(k => Sha($"{secret}:{k}"), StringComparer.Ordinal), r.Order.Select(x => x.CompetitorKey));
        // Vị trí i gặp vị trí 9 - i ở vòng 1
        var pairs = (await Matches(t)).Where(m => m.MatchIndex >= 4).Select(m => new HashSet<Guid> { m.Participant1Id!.Value, m.Participant2Id!.Value }).ToList();
        for (int i = 0; i < 4; i++) Assert.Contains(pairs, p => p.SetEquals(new[] { r.Order[i].ParticipantId, r.Order[7 - i].ParticipantId }));
        // Chuỗi bí mật không nằm trong nhật ký hệ thống
        var logs = await db.AuditLogs.Where(a => a.TableName.Contains("Tournament") && a.NewValues != null).Select(a => a.NewValues).ToListAsync();
        Assert.Contains(logs, v => v!.Contains(t.ToString()) || v.Contains("DrawResultJson")); Assert.DoesNotContain(logs, v => v!.Contains(secret));
    }

    [Fact, UT("GenerateBracketAsync", 'N', "8 người, 4 người cùng 1 câu lạc bộ", "Sinh sơ đồ loại trực tiếp", "Không cặp vòng 1 nào cùng câu lạc bộ")]
    public async Task SameClub_separatedInRound1()
    {
        var p = await Players(7); var (cap, _) = await Team(p[0], p[1], p[2]);
        var club = new HashSet<Guid> { cap.Id, p[0].Id, p[1].Id, p[2].Id };
        var (o, t) = await Registered(p.Append(cap).ToArray());
        Is(await Tours.GenerateBracketAsync(t, o.Id), 200);
        var pairs = await Round1(t, 8);
        Assert.Equal(4, pairs.Count); Assert.All(pairs, x => Assert.True(club.Contains(x.Item1) != club.Contains(x.Item2)));
        Assert.Empty((await Result(t)).Unavoidable);
    }

    [Fact, UT("GenerateBracketAsync", 'B', "4 người, 3 người cùng câu lạc bộ", "Sinh sơ đồ", "200, báo còn 1 cặp không tránh được")]
    public async Task SameClub_unavoidable_reported()
    {
        var p = await Players(3); var (cap, _) = await Team(p[0], p[1]);
        var (o, t) = await Registered(p.Append(cap).ToArray());
        Is(await Tours.GenerateBracketAsync(t, o.Id), 200, "Không tránh được 1 cặp");
        Assert.Single((await Result(t)).Unavoidable);
    }

    [Fact, UT("GenerateBracketAsync", 'N', "8 người, 2 người cùng câu lạc bộ", "Sinh sơ đồ chia bảng", "2 người ở 2 bảng khác nhau")]
    public async Task SameClub_differentGroups()
    {
        var p = await Players(7); var (cap, _) = await Team(p[0]);
        var (o, t) = await Registered(p.Append(cap).ToArray());
        Is(await Tours.GenerateBracketAsync(t, o.Id, format: "GROUP_KNOCKOUT"), 200);
        var ms = (await Matches(t)).Where(m => m.Participant1 != null && m.Participant2 != null).ToList();
        Assert.NotEmpty(ms);
        Assert.DoesNotContain(ms, m => new HashSet<Guid?> { m.Participant1!.UserId, m.Participant2!.UserId }.SetEquals(new Guid?[] { cap.Id, p[0].Id }));
    }

    [Fact, UT("SetSeedsAsync", 'N', "8 người đang mở đăng ký", "Ban tổ chức xếp 2 hạt giống; người khác xếp; xếp 5 hạt giống; xếp trùng; sinh sơ đồ rồi xếp lại", "200; 403; 400; 400; hạt giống 1 và 2 ở 2 nửa sơ đồ; 400")]
    public async Task ManualSeeds()
    {
        var p = await Players(8); var (o, t) = await Registered(p);
        var ids = new List<Guid>(); foreach (var x in p) ids.Add(await Pid(t, x.Id));
        Is(await Tours.GenerateBracketAsync(t, o.Id, seeding: "MANUAL"), 400, "Chưa có hạt giống");
        Is(await Tours.GenerateBracketAsync(t, o.Id, seeding: "ABC"), 400, "RANDOM, ELO, MANUAL");
        Is(await Tours.SetSeedsAsync(p[0].Id, t, new() { ids[0] }), 403);
        Is(await Tours.SetSeedsAsync(o.Id, t, ids.Take(5).ToList()), 400, "tối đa 4");
        Is(await Tours.SetSeedsAsync(o.Id, t, new() { ids[1], ids[1] }), 400, "chỉ được xếp 1");
        Is(await Tours.SetSeedsAsync(o.Id, t, new() { Guid.NewGuid() }), 400, "không nằm trong danh sách");
        Is(await Tours.SetSeedsAsync(o.Id, t, new() { ids[3], ids[5] }), 200, "2 hạt giống");
        var list = Prop<List<TournamentSeedItem>>((await Tours.GetSeedsAsync(o.Id, t)).Data, "competitors");
        Assert.Equal(new[] { ids[3], ids[5] }, list.Take(2).Select(x => x.ParticipantId)); Assert.Equal(8, list.Count);
        Is(await Tours.GenerateBracketAsync(t, o.Id), 200);
        var r = await Result(t);
        Assert.Equal(("MANUAL", 2), (r.Seeding, r.SeededCount)); Assert.Equal(new[] { ids[3], ids[5] }, r.Order.Take(2).Select(x => x.ParticipantId));
        // Nửa trên của sơ đồ: 2 trận tứ kết đổ về cùng 1 bán kết
        var ms = await Matches(t); int Semi(Guid pid) => ms.Single(m => m.MatchIndex >= 4 && (m.Participant1Id == pid || m.Participant2Id == pid)).MatchIndex / 2;
        Assert.NotEqual(Semi(ids[3]), Semi(ids[5]));
        Is(await Tours.SetSeedsAsync(o.Id, t, new()), 400, "đã sinh sơ đồ");
    }

    [Fact, UT("GenerateBracketAsync", 'N', "4 người Elo 1800, 1600, 1400, 1200", "seeding = ELO", "Vòng 1: 1800 gặp 1200, 1600 gặp 1400")]
    public async Task EloSeeding()
    {
        var p = await Players(4); var (o, t) = await Registered(p); var sport = (await TeamSport()).Id;
        await using (var db = Db())
        {
            for (int i = 0; i < 4; i++) { var id = p[i].Id; (await db.SportRatings.FirstAsync(r => r.OwnerId == id && r.SportCategoryId == sport)).Rating = 1800 - 200 * i; }
            await db.SaveChangesAsync();
        }
        Is(await Tours.GenerateBracketAsync(t, o.Id, seeding: "elo"), 200);
        var pairs = (await Round1(t, 4)).Select(x => new HashSet<Guid> { x.Item1, x.Item2 }).ToList();
        Assert.Contains(pairs, x => x.SetEquals(new[] { p[0].Id, p[3].Id })); Assert.Contains(pairs, x => x.SetEquals(new[] { p[1].Id, p[2].Id }));
        Assert.Equal(new int?[] { 1800, 1600, 1400, 1200 }, (await Result(t)).Order.Select(x => x.Elo));
    }

    [Fact, UT("GetDrawAsync", 'A', "Giải nội bộ", "Khách chưa đăng nhập xem; người đăng nhập xem", "404; 200")]
    public async Task InternalTournament_hiddenFromGuest()
    {
        var (o, _, _, t) = await Tour(purpose: "INTERNAL");
        Is(await Tours.GetDrawAsync(t), 404); Is(await Tours.GetDrawAsync(t, o.Id), 200);
    }
}
