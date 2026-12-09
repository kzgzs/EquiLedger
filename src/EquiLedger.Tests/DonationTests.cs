// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Engine;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>2.1.1 对外捐赠：营业外支出入账＋企业所得税 12% 限额扣除与三年结转口径。</summary>
public class DonationTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    [Fact]
    public void 扣除限额_结转三年_先当年后结转_过期清零()
    {
        // 当年利润 80 万、公益捐赠 20 万：限额 9.6 万，结转 10.4 万
        var r1 = DonationPolicy.Compute(new Dictionary<int, decimal> { [2026] = 200000m }, y => y == 2026 ? 800000m : 0m, 2026);
        Assert.Equal(96000m, r1.Cap);
        Assert.Equal(96000m, r1.Deducted);
        Assert.Equal(104000m, r1.Carryforward);
        // 次年利润 100 万、无新捐赠：结转 10.4 万全额扣完
        var r2 = DonationPolicy.Compute(new Dictionary<int, decimal> { [2026] = 200000m }, y => y == 2026 ? 800000m : y == 2027 ? 1000000m : 0m, 2027);
        Assert.Equal(104000m, r2.Deducted);
        Assert.Equal(0m, r2.Carryforward);
        // 2023 年结转至 2027 已超三年：清零不得扣
        var r3 = DonationPolicy.Compute(new Dictionary<int, decimal> { [2023] = 50000m }, y => y == 2027 ? 1000000m : 0m, 2027);
        Assert.Equal(0m, r3.Deducted);
        Assert.Equal(0m, r3.Carryforward);
        // 直接捐赠/无票据不符合口径
        Assert.False(DonationPolicy.IsDeductible("Direct", "PI-1"));
        Assert.False(DonationPolicy.IsDeductible("PublicWelfareOrg", ""));
        Assert.True(DonationPolicy.IsDeductible("Government", "PI-1"));
    }

    [Fact]
    public async Task 捐赠决议_入账_渠道闸()
    {
        await _f.Found();
        await _f.RecordResolution("RES-DN1", "Donation", new JsonObject { ["donationId"] = "DN-1", ["amount"] = 200000 });
        await _f.Submit("DonationMade", "op", "RES-DN1", new JsonObject
        {
            ["donationId"] = "DN-1", ["recipient"] = "××慈善基金会", ["channel"] = "PublicWelfareOrg",
            ["amount"] = 200000, ["donatedOn"] = "2026-12-01", ["receiptNo"] = "PI-001", ["purpose"] = "救灾"
        }, Fixture.Ev("捐赠决议+公益票据+银行回单"));
        Assert.Equal(200000m, await _f.ScalarD("SELECT COALESCE(SUM(debit),0) FROM proj.ledger WHERE account='DonationExpense'"));
        Assert.Equal(200000m, await _f.ScalarD("SELECT COALESCE(SUM(credit),0) FROM proj.ledger WHERE account='Bank' AND memo LIKE '%DN-1%'"));
        await _f.RecordResolution("RES-DN2", "Donation", new JsonObject { ["donationId"] = "DN-2", ["amount"] = 5000 });
        await _f.Submit("DonationMade", "op", "RES-DN2", new JsonObject
        {
            ["donationId"] = "DN-2", ["recipient"] = "受助人个人", ["channel"] = "Direct",
            ["amount"] = 5000, ["donatedOn"] = "2026-12-02", ["receiptNo"] = "", ["purpose"] = "直接救助"
        }, Fixture.Ev("捐赠决议+银行回单"));
        Assert.Equal("Direct", (await _f.Rows("SELECT channel FROM proj.donations WHERE donation_id='DN-2'"))[0]["channel"]);
        await _f.RecordResolution("RES-DN3", "Donation", new JsonObject { ["donationId"] = "DN-3", ["amount"] = 1 });
        var bad = await _f.SubmitFails("DonationMade", "op", "RES-DN3", new JsonObject
        {
            ["donationId"] = "DN-3", ["recipient"] = "x", ["channel"] = "Whatever",
            ["amount"] = 1, ["donatedOn"] = "2026-12-03", ["receiptNo"] = "", ["purpose"] = ""
        }, Fixture.Ev("依据"));
        Assert.Equal("BadParams", bad.Kind);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}