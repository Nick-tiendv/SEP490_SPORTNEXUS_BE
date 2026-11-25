using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>1 giải lưu được nhiều file điều lệ (trước đây chỉ lưu 1 link rulesFileUrl)</summary>
public class TournamentRulesFilesTests(DbFixture fx) : TeamBase(fx)
{
    ITournamentService S => Tours;
    static string Doc(string n) => $"https://res.cloudinary.com/ut/raw/upload/sportnexus/tournament-docs/{n}.pdf";

    async Task<(Guid owner, Guid id, string name, ApiResponse<object?> res)> Create(string? single, List<string>? many)
    {
        var o = await Owner(); var f = await Facility(o); var name = Uniq("Giải ");
        var res = await S.CreateTournamentAsync(o.Id, new()
        {
            FacilityId = f.Id, CategoryId = (await TeamSport()).Id, Name = name, StartDate = Now.AddDays(14),
            RulesFileUrl = single, RulesFileUrls = many, CategoryType = TournamentCategoryType.SINGLES, MaxParticipants = 4
        });
        return (o.Id, res.StatusCode == 201 ? TournamentIdOf(res) : Guid.Empty, name, res);
    }

    async Task<List<string>> Saved(Guid id) { await using var db = Db(); return (await db.Tournaments.AsNoTracking().SingleAsync(t => t.Id == id)).RulesFileUrls; }
    async Task<TournamentDetailResponse> Detail(Guid id) => (TournamentDetailResponse)(await S.GetTournamentDetailAsync(id)).Data!;

    [Fact, UT("CreateTournamentAsync", 'N', "Chủ sân tạo giải", "rulesFileUrls = 3 file điều lệ", "201; lưu đủ 3 file theo thứ tự; chi tiết trả rulesFileUrls và rulesFileUrl = file đầu")]
    public async Task Create_multipleRulesFiles_allSaved()
    {
        var files = new List<string> { Doc("dieu-le"), Doc("nhan-su"), Doc("lich") };
        var (_, id, _, res) = await Create(null, files);
        Is(res, 201);
        Assert.Equal(files, await Saved(id));
        var d = await Detail(id);
        Assert.Equal(files, d.RulesFileUrls); Assert.Equal(files[0], d.RulesFileUrl);
    }

    [Fact, UT("CreateTournamentAsync", 'N', "Chủ sân tạo giải", "rulesFileUrl (cách cũ) + rulesFileUrls có 1 link trùng và 1 link trống", "201; rulesFileUrl đứng đầu, bỏ trùng / trống")]
    public async Task Create_legacyAndList_merged()
    {
        var (_, id, _, res) = await Create(Doc("a"), new() { Doc("a"), " ", Doc("b") });
        Is(res, 201);
        Assert.Equal(new[] { Doc("a"), Doc("b") }, await Saved(id));
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Chủ sân tạo giải", "rulesFileUrls = 11 file", "400", "tối đa 10 file điều lệ")]
    public async Task Create_tooManyRulesFiles_rejected()
    {
        var (_, _, name, res) = await Create(null, Enumerable.Range(1, 11).Select(i => Doc("f" + i)).ToList());
        Is(res, 400, "tối đa 10 file điều lệ");
        await using var db = Db();
        Assert.False(await db.Tournaments.AnyAsync(t => t.Name == name));
    }

    [Fact, UT("CreateTournamentAsync", 'A', "Chủ sân tạo giải", "rulesFileUrls có 1 link không phải http/https", "400", "File điều lệ phải là link http/https")]
    public async Task Create_invalidRulesFileLink_rejected()
    {
        var (_, _, _, res) = await Create(null, new() { Doc("ok"), "ftp://x/dieu-le.pdf" });
        Is(res, 400, "File điều lệ phải là link http/https");
    }

    [Fact, UT("UpdateTournamentInfoAsync", 'N', "Giải có 1 file điều lệ", "rulesFileUrls = 2 file mới", "200; thay toàn bộ bằng 2 file mới")]
    public async Task Update_rulesFileUrls_replacesList()
    {
        var (o, id, _, res) = await Create(Doc("cu"), null); Is(res, 201);
        Is(await S.UpdateTournamentInfoAsync(o, id, new() { RulesFileUrls = new() { Doc("moi1"), Doc("moi2") } }), 200);
        Assert.Equal(new[] { Doc("moi1"), Doc("moi2") }, await Saved(id));
    }

    [Fact, UT("UpdateTournamentInfoAsync", 'B', "Giải có 2 file điều lệ", "Lần 1: chỉ sửa tên | Lần 2: rulesFileUrls = []", "200; lần 1 giữ nguyên file; lần 2 xóa hết file")]
    public async Task Update_omitKeeps_emptyClears()
    {
        var (o, id, _, res) = await Create(null, new() { Doc("a"), Doc("b") }); Is(res, 201);
        Is(await S.UpdateTournamentInfoAsync(o, id, new() { Name = Uniq("Giải mới ") }), 200);
        Assert.Equal(new[] { Doc("a"), Doc("b") }, await Saved(id));
        Is(await S.UpdateTournamentInfoAsync(o, id, new() { RulesFileUrls = new() }), 200);
        Assert.Empty(await Saved(id));
        Assert.Null((await Detail(id)).RulesFileUrl);
    }

    [Fact, UT("UpdateTournamentInfoAsync", 'B', "Giải có 2 file điều lệ", "rulesFileUrl = \"\" (cách cũ)", "200; xóa hết file điều lệ")]
    public async Task Update_legacyEmptyString_clears()
    {
        var (o, id, _, res) = await Create(null, new() { Doc("a"), Doc("b") }); Is(res, 201);
        Is(await S.UpdateTournamentInfoAsync(o, id, new() { RulesFileUrl = "" }), 200);
        Assert.Empty(await Saved(id));
    }
}
