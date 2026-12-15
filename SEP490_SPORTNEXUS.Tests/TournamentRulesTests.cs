using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Mốc giải đấu cấu hình được (Admin chỉnh trong SystemSettings, xem RuntimeSettingsTests). Không đổi giá trị trong lớp này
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

    [Theory, UT("Label", 'N', "", "15 / 90 / 1440 phút", "\"15 phút\" / \"90 phút\" / \"24 giờ\"")]
    [InlineData(15, "15 phút")]
    [InlineData(90, "90 phút")]
    [InlineData(1440, "24 giờ")]
    [InlineData(2880, "48 giờ")]
    public void Label(int minutes, string expected) => Assert.Equal(expected, TournamentRules.Label(minutes));
}
