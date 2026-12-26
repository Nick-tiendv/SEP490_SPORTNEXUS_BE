using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using Xunit;

namespace SportNexus.ServiceTests;

/// <summary>
/// Các lớp đổi giá trị RuntimeSettings (static dùng chung cả tiến trình) chạy riêng, không song song với lớp khác,
/// và trả lại mặc định sau mỗi test
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class RuntimeSettingsCollection
{
    public const string Name = "RuntimeSettings";
}

[Collection(RuntimeSettingsCollection.Name)]
public class RuntimeSettingsTests
{
    static SettingDefinition Def(string key) => RuntimeSettings.ByKey[key];

    [Fact, UT("RuntimeSettings", 'N', "Chưa nạp cấu hình", "", "Mặc định trùng các hằng số cũ: hoàn 100/80/50/0%, chốt kèo 48 giờ, phạt chủ sân 20/10%")]
    public void Defaults_matchPreviousConstants()
    {
        Assert.Equal((true, 100m, BookingCancelPolicy.TierFull), BookingCancelPolicy.Evaluate(TimeSpan.FromDays(7), false, false));
        Assert.Equal((true, 80m, BookingCancelPolicy.TierRefund80), BookingCancelPolicy.Evaluate(TimeSpan.FromDays(3), false, false));
        Assert.Equal((true, 50m, BookingCancelPolicy.TierRefund50), BookingCancelPolicy.Evaluate(TimeSpan.FromHours(48), false, false));
        Assert.Equal((true, 0m, BookingCancelPolicy.TierNoRefund), BookingCancelPolicy.Evaluate(TimeSpan.FromHours(47), false, false));
        Assert.Equal((false, 0m, BookingCancelPolicy.TierPackageLocked), BookingCancelPolicy.Evaluate(TimeSpan.FromHours(47), true, false));
        Assert.Equal(-15m, BookingCancelPolicy.BanPenalty);
        Assert.Equal(TimeSpan.FromHours(48), LfgRules.LockBefore);
        Assert.Equal(20m, RuntimeSettings.Get(SettingKeys.OwnerLateCancelFinePercent));
        Assert.Equal(10_000m, InsufficientBalance.MinDeposit);
        Assert.Equal(200_000m, WithdrawalService.PlayerMinWithdrawal);
        Assert.Equal("từ 7 ngày 100%, từ 3 ngày 80%, từ 48 giờ 50%, dưới 48 giờ 0%", BookingCancelPolicy.TiersLabel);
    }

    [Theory, UT("TryParse", 'N', "Key nguyên 0-180 / key thập phân 0-50", "\"15\" / \"0\" / \"7.5\"", "Nhận giá trị")]
    [InlineData(SettingKeys.CheckInOpenBeforeMinutes, "15", 15)]
    [InlineData(SettingKeys.CheckInOpenBeforeMinutes, "0", 0)]
    [InlineData(SettingKeys.BookingFeePercent, "7.5", 7.5)]
    public void TryParse_valid(string key, string raw, decimal expected)
    {
        Assert.True(RuntimeSettings.TryParse(Def(key), raw, out var v));
        Assert.Equal(expected, v);
    }

    [Theory, UT("TryParse", 'A', "Key nguyên 0-180 / key thập phân 0-50", "null / \"\" / \"abc\" / \"-1\" / \"181\" / \"1.5\" (key nguyên) / \"51\"", "Không nhận")]
    [InlineData(SettingKeys.CheckInOpenBeforeMinutes, null)]
    [InlineData(SettingKeys.CheckInOpenBeforeMinutes, "")]
    [InlineData(SettingKeys.CheckInOpenBeforeMinutes, "abc")]
    [InlineData(SettingKeys.CheckInOpenBeforeMinutes, "-1")]
    [InlineData(SettingKeys.CheckInOpenBeforeMinutes, "181")]
    [InlineData(SettingKeys.CheckInOpenBeforeMinutes, "1.5")]
    [InlineData(SettingKeys.BookingFeePercent, "51")]
    public void TryParse_invalid(string key, string? raw) => Assert.False(RuntimeSettings.TryParse(Def(key), raw, out _));

    [Fact, UT("Load", 'N', "appsettings Lfg:LockMinutes = 600, Tournament:DecisionWindowMinutes = 90; DB LfgLockMinutes = 1440, DB key lạ, DB giá trị sai",
        "", "Ưu tiên DB > appsettings > mặc định; giá trị sai trong DB thì dùng appsettings")]
    public void Load_priority()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Lfg:LockMinutes"] = "600",
            ["Tournament:DecisionWindowMinutes"] = "90",
            ["Booking:ReminderLeadMinutes"] = "-5"
        }).Build();
        try
        {
            RuntimeSettings.Load(cfg, new Dictionary<string, string>
            {
                [SettingKeys.LfgLockMinutes] = "1440",
                [SettingKeys.TournamentDecisionWindowMinutes] = "abc",
                ["NotAKey"] = "1"
            });
            Assert.Equal(1440, LfgRules.LockMinutes);
            Assert.Equal(600m, RuntimeSettings.DefaultOf(SettingKeys.LfgLockMinutes));
            Assert.Equal(90, TournamentRules.DecisionWindowMinutes);
            Assert.Equal(120, RuntimeSettings.Int(SettingKeys.BookingReminderLeadMinutes));
            Assert.Equal(48 * 60, TournamentRules.RegistrationLeadMinutes);
        }
        finally
        {
            RuntimeSettings.Load(null, new Dictionary<string, string>());
        }
        Assert.Equal(48 * 60, LfgRules.LockMinutes);
    }

    [Fact, UT("Apply", 'N', "Mặc định", "Apply % hoàn mốc một phần = 70, sau đó key lạ / giá trị ngoài khoảng", "Áp dụng ngay 70%; key lạ và giá trị sai bị bỏ qua")]
    public void Apply_changesImmediately()
    {
        try
        {
            RuntimeSettings.Apply(SettingKeys.BookingCancelPartialRefundPercent, "70");
            RuntimeSettings.Apply(SettingKeys.BookingCancelPartialRefundPercent, "170");
            RuntimeSettings.Apply("NotAKey", "1");
            Assert.Equal(70m, BookingCancelPolicy.Evaluate(TimeSpan.FromDays(4), false, false).RefundPercent);
        }
        finally
        {
            RuntimeSettings.Load(null, new Dictionary<string, string>());
        }
    }

    [Theory, UT("ValidateCombination", 'A', "Mặc định", "Mốc hoàn không giảm dần / % mốc một phần < % hủy muộn / nạp min > max / phí rút >= rút tối thiểu / nhắc BTC >= báo Admin",
        "Trả thông báo lỗi")]
    [InlineData(SettingKeys.BookingCancelPartialRefundDays, 7, "Mốc hủy phải giảm dần")]
    [InlineData(SettingKeys.BookingCancelLateRefundHours, 72, "Mốc hủy phải giảm dần")]
    [InlineData(SettingKeys.BookingCancelPartialRefundPercent, 40, "không được nhỏ hơn")]
    [InlineData(SettingKeys.WalletMinDeposit, 60_000_000, "Nạp ví tối thiểu")]
    [InlineData(SettingKeys.WithdrawalPlayerFee, 200_000, "Phí rút tiền")]
    [InlineData(SettingKeys.TournamentRentalOverdueRemindHours, 48, "Mốc nhắc")]
    public void ValidateCombination_invalid(string key, decimal value, string message)
    {
        var error = RuntimeSettings.ValidateCombination(k => k == key ? value : RuntimeSettings.DefaultOf(k));
        Assert.NotNull(error);
        Assert.Contains(message, error);
    }

    [Fact, UT("ValidateCombination", 'N', "Mặc định", "", "null (hợp lệ)")]
    public void ValidateCombination_defaults_ok() => Assert.Null(RuntimeSettings.ValidateCombination(RuntimeSettings.DefaultOf));

    [Fact, UT("Definitions", 'N', "", "", "Key không trùng, mọi nhóm có nhãn, mặc định nằm trong [min, max]")]
    public void Definitions_consistent()
    {
        Assert.Equal(RuntimeSettings.Definitions.Count, RuntimeSettings.Definitions.Select(d => d.Key).Distinct().Count());
        foreach (var d in RuntimeSettings.Definitions)
        {
            Assert.True(RuntimeSettings.GroupLabels.ContainsKey(d.Group), d.Key);
            Assert.True(RuntimeSettings.IsValid(d, d.Default), d.Key);
        }
    }
}

[Collection(RuntimeSettingsCollection.Name)]
public class SystemSettingServiceTests(DbFixture fx) : TestBase(fx)
{
    ISystemSettingService Settings => Svc<ISystemSettingService>();

    static UpdateSystemSettingsRequest Req(params (string Key, decimal Value)[] values) =>
        new() { Values = values.ToDictionary(v => v.Key, v => v.Value) };

    [Fact, UT("GetAllAsync", 'N', "Chưa chỉnh gì", "", "200; đủ mọi nhóm, mọi key trong danh mục, giá trị = mặc định", "Lấy cấu hình hệ thống thành công")]
    public async Task GetAll_returnsCatalog()
    {
        var r = await Settings.GetAllAsync();
        Is(r, 200, "Lấy cấu hình hệ thống thành công");
        Assert.Equal(RuntimeSettings.GroupLabels.Count, r.Data!.Count);
        var items = r.Data.SelectMany(g => g.Items).ToList();
        Assert.Equal(RuntimeSettings.Definitions.Count, items.Count);
        var lock_ = items.Single(i => i.Key == SettingKeys.LfgLockMinutes);
        Assert.Equal(2880m, lock_.DefaultValue);
        Assert.Equal("phút", lock_.Unit);
    }

    [Theory, UT("UpdateAsync", 'A', "", "values rỗng / key lạ / ngoài khoảng / số lẻ cho key nguyên / mốc hủy không giảm dần", "400")]
    [InlineData(null, 0, "ít nhất một giá trị")]
    [InlineData("NotAKey", 1, "Không có cấu hình")]
    [InlineData(SettingKeys.BookingCancelPartialRefundPercent, 101, "từ 0 đến 100")]
    [InlineData(SettingKeys.LfgLockMinutes, 1.5, "số nguyên")]
    [InlineData(SettingKeys.BookingCancelLateRefundHours, 100, "Mốc hủy phải giảm dần")]
    public async Task Update_invalid(string? key, decimal value, string message)
    {
        var admin = await User("Admin");
        var r = await Settings.UpdateAsync(admin.Id, key == null ? new UpdateSystemSettingsRequest() : Req((key, value)));
        Is(r, 400, message);
        Assert.Equal(RuntimeSettings.DefaultOf(SettingKeys.BookingCancelLateRefundHours), RuntimeSettings.Get(SettingKeys.BookingCancelLateRefundHours));
    }

    [Fact, UT("UpdateAsync", 'N', "Mặc định", "BookingCancelPartialRefundPercent = 70, LfgLockMinutes = 1440",
        "200; lưu DB, ghi AuditLog, áp dụng ngay cho hủy đơn và chốt kèo", "Đã cập nhật 2 cấu hình")]
    public async Task Update_persistsAuditsAndApplies()
    {
        var admin = await User("Admin");
        try
        {
            var r = await Settings.UpdateAsync(admin.Id, Req((SettingKeys.BookingCancelPartialRefundPercent, 70), (SettingKeys.LfgLockMinutes, 1440)));
            Is(r, 200, "Đã cập nhật 2 cấu hình");

            Assert.Equal(70m, BookingCancelPolicy.Evaluate(TimeSpan.FromDays(4), false, false).RefundPercent);
            Assert.Equal(TimeSpan.FromHours(24), LfgRules.LockBefore);
            var item = r.Data!.SelectMany(g => g.Items).Single(i => i.Key == SettingKeys.BookingCancelPartialRefundPercent);
            Assert.Equal(70m, item.Value);
            Assert.Equal(admin.Id, item.UpdatedById);

            await using var db = Db();
            Assert.Equal("70", (await db.SystemSettings.SingleAsync(s => s.Key == SettingKeys.BookingCancelPartialRefundPercent)).Value);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.UserId == admin.Id && a.Action == SystemSettingService.UpdateAction));

            Is(await Settings.UpdateAsync(admin.Id, Req((SettingKeys.LfgLockMinutes, 1440))), 200, "Không có giá trị nào thay đổi");
        }
        finally
        {
            RuntimeSettings.Load(null, new Dictionary<string, string>());
        }
    }
}
