// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Engine;
using EquiLedger.Storage;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>2.3.0 税务身份双引擎＋地区附加＋合规日历＋登记变更接线验收。</summary>
public class TaxProfileTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    private async Task Buy(string poNo, decimal unitPrice, decimal qty)
    {
        await _f.Submit("MaterialDefined", "op", null, new JsonObject { ["materialId"] = "M-" + poNo, ["name"] = "物料", ["unit"] = "件", ["category"] = "raw", ["safetyStock"] = 0 });
        await _f.Submit("WarehouseDefined", "op", null, new JsonObject { ["warehouseId"] = "WH-" + poNo, ["name"] = "仓", ["location"] = "库" });
        await _f.Submit("PurchaseRequested", "op", null, new JsonObject
        {
            ["reqNo"] = "PR-" + poNo, ["department"] = "生产部",
            ["items"] = new JsonArray(new JsonObject { ["materialId"] = "M-" + poNo, ["qty"] = qty }), ["reason"] = "备料"
        });
        var amt = unitPrice * qty * 1.13m;
        await _f.RecordResolution("R-PA-" + poNo, "PurchasePlan", new JsonObject { ["reqNo"] = "PR-" + poNo, ["approvedAmount"] = amt });
        await _f.Submit("PurchaseApproved", "op", "R-PA-" + poNo, new JsonObject { ["reqNo"] = "PR-" + poNo, ["approvedAmount"] = amt });
        await _f.Submit("PurchaseOrderCreated", "op", null, new JsonObject
        {
            ["poNo"] = poNo, ["reqNo"] = "PR-" + poNo, ["supplier"] = "供应商A",
            ["items"] = new JsonArray(new JsonObject { ["materialId"] = "M-" + poNo, ["qty"] = qty, ["unitPrice"] = unitPrice, ["taxRate"] = 0.13 }),
            ["expectedDate"] = "2026-12-10"
        });
        await _f.Submit("PurchaseDelivered", "op", null, new JsonObject
        {
            ["deliveryNo"] = "DL-" + poNo, ["poNo"] = poNo,
            ["items"] = new JsonArray(new JsonObject { ["materialId"] = "M-" + poNo, ["qty"] = qty }), ["deliveredDate"] = "2026-12-08"
        });
        await _f.Submit("PurchaseInspected", "op", null, new JsonObject
        {
            ["inspectionNo"] = "IN-" + poNo, ["deliveryNo"] = "DL-" + poNo, ["poNo"] = poNo, ["warehouse"] = "WH-" + poNo, ["inspector"] = "操建国",
            ["accepted"] = new JsonArray(new JsonObject { ["materialId"] = "M-" + poNo, ["qty"] = qty, ["unitPrice"] = unitPrice, ["taxRate"] = 0.13 }),
            ["rejected"] = new JsonArray()
        });
    }

    [Fact]
    public async Task 一般纳税人价税分离与期间结算()
    {
        await _f.Found(companyExtra: new JsonObject
        {
            ["vatTaxpayerType"] = "General", ["regionZone"] = "CountyTown", ["regionProvince"] = "河南省", ["regionCity"] = "南阳",
            ["establishedDate"] = "2026-01-01", ["contributionDeadline"] = "2030-12-31"
        });
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 113000, ["customer"] = "客户X", ["taxRate"] = 0.13 });
        Assert.Equal(13000m, await _f.ScalarD("SELECT COALESCE(SUM(credit),0) FROM proj.ledger WHERE account='TaxPayable'"));
        Assert.Equal(100000m, await _f.ScalarD("SELECT COALESCE(SUM(credit-debit),0) FROM proj.ledger WHERE account='Revenue'"));
        await Buy("PO-G1", 10m, 100m); // 进项 130
        await _f.Submit("VatGeneralDeclared", "op", null, new JsonObject { ["period"] = "2026-12", ["transferOut"] = 0 });
        var cf = await _f.Rows("SELECT amount FROM proj.vat_credit_carryforward WHERE period='2026-12'");
        Assert.Equal(0m, Pg.D(cf[0]["amount"]));
        Assert.Equal(12870m, await _f.ScalarD("SELECT amount FROM proj.calc_results WHERE kind='VAT-general' AND subject='2026-12'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 一般纳税人留抵结转上期()
    {
        await _f.Found(companyExtra: new JsonObject { ["vatTaxpayerType"] = "General" });
        // 上期留抵为运营态台账种子（模拟上期已结算结果），本期结算应抵减
        await _f.Exec("INSERT INTO proj.vat_credit_carryforward(period,amount,source_event_id) VALUES('2026-11',5000,'00000000-0000-0000-0000-000000000001')");
        await Buy("PO-G2", 100m, 100m); // 进项 1300
        await _f.Submit("VatGeneralDeclared", "op", null, new JsonObject { ["period"] = "2026-12" });
        Assert.Equal(6300m, await _f.ScalarD("SELECT amount FROM proj.vat_credit_carryforward WHERE period='2026-12'"));
        Assert.Equal(0m, await _f.ScalarD("SELECT amount FROM proj.calc_results WHERE kind='VAT-general' AND subject='2026-12'"));
    }

    [Fact]
    public async Task 小规模起征点差额与地区附加引擎()
    {
        await _f.Found(companyExtra: new JsonObject { ["regionZone"] = "CountyTown" });
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 100000, ["customer"] = "客户X" });
        Assert.Equal(0m, await _f.ScalarD("SELECT COALESCE(SUM(credit),0) FROM proj.ledger WHERE account='TaxPayable'"));
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 3000, ["customer"] = "客户Y" });
        Assert.Equal(1019.80m, await _f.ScalarD("SELECT COALESCE(SUM(credit),0) FROM proj.ledger WHERE account='TaxPayable'"));
        var sur = TaxCalc.Surcharges(1019.80m, "CountyTown", true, new DateOnly(2026, 12, 15));
        Assert.Equal(51.00m, sur.Amount); // (5%+3%+2%)×50%
        Assert.Equal("CountyTown", (await _f.Rows("SELECT region_zone FROM proj.company WHERE id=1"))[0]["region_zone"]);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 小规模按季起征点三十万()
    {
        await _f.Found(companyExtra: new JsonObject { ["vatPeriod"] = "Quarter" });
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 200000, ["customer"] = "X", ["period"] = "2026-10" });
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 100000, ["customer"] = "Y", ["period"] = "2026-12" });
        Assert.Equal(0m, await _f.ScalarD("SELECT COALESCE(SUM(credit),0) FROM proj.ledger WHERE account='TaxPayable'")); // 季累计30万≤30万免征
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 3000, ["customer"] = "Z", ["period"] = "2026-12" });
        Assert.Equal(3000m, await _f.ScalarD("SELECT COALESCE(SUM(credit),0) FROM proj.ledger WHERE account='TaxPayable'")); // 303000/1.01*0.01
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public void 按次日起征点与留抵退税纯函数()
    {
        Assert.Equal(0m, TaxCalc.VatSmallScaleDaily(1000m, new DateOnly(2026, 12, 15)).Amount);
        Assert.Equal(19.80m, TaxCalc.VatSmallScaleDaily(2000m, new DateOnly(2026, 12, 15)).Amount); // 2000/1.01*0.01
        Assert.Equal(600000m, TaxCalc.RetainedCreditEstimate("Manufacturing", 600000m, false, "A").Amount);
        Assert.Equal(360000m, TaxCalc.RetainedCreditEstimate("RealEstate", 600000m, false, "B").Amount);
        Assert.Equal(0m, TaxCalc.RetainedCreditEstimate("Other", 600000m, false, "B").Amount);
        Assert.Equal(0m, TaxCalc.RetainedCreditEstimate("Manufacturing", 600000m, true, "C").Amount);
    }

    [Fact]
    public async Task 守卫_身份税率与五年出资硬闸()
    {
        await _f.Found(companyExtra: new JsonObject { ["vatTaxpayerType"] = "General" });
        var e1 = await _f.SubmitFails("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 1000, ["customer"] = "X" });
        Assert.Equal("BadParams", e1.Kind);
        var e2 = await _f.SubmitFails("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 1000, ["customer"] = "X", ["taxRate"] = 0.05 });
        Assert.Equal("BadParams", e2.Kind);
        await _f.Submit("CompanyTaxProfileSet", "op", null, new JsonObject { ["vatTaxpayerType"] = "SmallScale" });
        var e3 = await _f.SubmitFails("VatGeneralDeclared", "op", null, new JsonObject { ["period"] = "2026-12" });
        Assert.Equal("BadParams", e3.Kind);
    }

    [Fact]
    public async Task 守卫_设立出资超五年拒绝()
    {
        var ex = await _f.SubmitFails("CompanyFounded", "founder", null, new JsonObject
        {
            ["company"] = new JsonObject
            {
                ["name"] = "超期公司", ["type"] = "有限责任公司", ["registeredCapital"] = 100000,
                ["establishedDate"] = "2026-01-01", ["contributionDeadline"] = "2032-01-01"
            },
            ["accounts"] = new JsonArray(new JsonObject { ["username"] = "op", ["displayName"] = "老板", ["role"] = "Operator", ["partyId"] = "op", ["password"] = "Op#12345", ["subscribed"] = 100000, ["realName"] = "操建国", ["idNumber"] = "110101198001011234" }),
            ["charterRules"] = new JsonArray(new JsonObject { ["kind"] = "Charter.Voting", ["params"] = new JsonObject { ["basis"] = "Subscribed", ["threshold"] = 0.5 } }),
            ["whitelist"] = new JsonArray()
        });
        Assert.Equal("BadParams", ex.Kind);
    }

    [Fact]
    public async Task 合规日历生成带截止日待办且幂等()
    {
        await _f.Found(companyExtra: new JsonObject { ["establishedDate"] = "2020-01-01", ["contributionDeadline"] = "2035-01-01" });
        await _f.Submit("ComplianceCalendarRun", "op", null, new JsonObject());
        var n1 = await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE due_at IS NOT NULL");
        Assert.True(n1 >= 3);
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='ContributionTransition'") >= 1);
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='MonthlyFiling'") >= 1);
        await _f.Submit("ComplianceCalendarRun", "op", null, new JsonObject());
        Assert.Equal(n1, await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE due_at IS NOT NULL"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 登记变更入链并切换引擎()
    {
        await _f.Found();
        await _f.Submit("CompanyTaxProfileSet", "op", null, new JsonObject
        {
            ["vatTaxpayerType"] = "General", ["regionZone"] = "Other", ["invoiceQuota"] = 500000, ["registrationLiaison"] = "操建国"
        });
        var r = (await _f.Rows("SELECT vat_taxpayer_type,region_zone,invoice_quota,registration_liaison FROM proj.company WHERE id=1"))[0];
        Assert.Equal("General", r["vat_taxpayer_type"]);
        Assert.Equal("Other", r["region_zone"]);
        Assert.Equal(500000m, Pg.D(r["invoice_quota"]));
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 10600, ["customer"] = "X", ["taxRate"] = 0.06 });
        Assert.Equal(600m, await _f.ScalarD("SELECT COALESCE(SUM(credit),0) FROM proj.ledger WHERE account='TaxPayable'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}