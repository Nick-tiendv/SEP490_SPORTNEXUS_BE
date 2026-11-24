using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Mốc giải đấu cấu hình được (Tournament:RegistrationLeadMinutes, Tournament:DecisionWindowMinutes). Không gọi Configure trong test
/// vì giá trị là static dùng chung với các lớp test giải đấu chạy song song (chúng dựa vào mặc định 48 giờ / 24 giờ)
/// </summary>
public class TournamentRulesTests
{
    [Fact, UT("TournamentRules", 'N', "Chưa cấu hình", "", "Hạn đăng ký mặc định 48 giờ, hạn quyết định 24 giờ; TournamentService dùng đúng giá trị này")]
    public void Defaults()
    {
        Assert.Equal(TimeSpan.FromHours(48), TournamentRules.RegistrationLead);
        Assert.Equal(TimeSpan.FromHours(24), TournamentRules.DecisionWindow);
        Assert.Equal(TournamentRules.RegistrationLead, TournamentService.DefaultRegistrationLead);
        Assert.Equal(TournamentRules.DecisionWindow, TournamentService.RegistrationDecisionWindow);
        Assert.Equal("24 giờ", TournamentRules.DecisionWindowLabel);
    }

    [Theory, UT("Parse", 'N', "", "\"15\" / \"0\" (min 0)", "15 / 0")]
    [InlineData("15", 0, 15)]
    [InlineData("0", 0, 0)]
    [InlineData("1", 1, 1)]
    public void Parse_valid(string value, int min, int expected) => Assert.Equal(expected, TournamentRules.Parse(value, 999, min));

    [Theory, UT("Parse", 'A', "", "null / \"\" / \"abc\" / \"-5\" / \"0\" khi min = 1", "Giữ mặc định")]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("abc", 0)]
    [InlineData("-5", 0)]
    [InlineData("0", 1)]
    public void Parse_invalid_keepsFallback(string? value, int min) => Assert.Equal(999, TournamentRules.Parse(value, 999, min));

    [Theory, UT("Label", 'N', "", "15 / 90 / 1440 phút", "\"15 phút\" / \"90 phút\" / \"24 giờ\"")]
    [InlineData(15, "15 phút")]
    [InlineData(90, "90 phút")]
    [InlineData(1440, "24 giờ")]
    [InlineData(2880, "48 giờ")]
    public void Label(int minutes, string expected) => Assert.Equal(expected, TournamentRules.Label(minutes));
}
