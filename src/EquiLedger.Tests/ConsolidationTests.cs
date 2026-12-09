// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Engine;
using EquiLedger.Storage;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>2.2.3 集团合并工作底稿：抵消纯函数口径＋内部往来候选提取（快照）＋重放验真。</summary>
public class ConsolidationTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    [Fact]
    public void 抵消口径_七类分录对合并数的影响()
    {
        var r = ConsolidationPolicy.Apply(1000m, 400m, 600m, 50m, new[]
        {
            ("InternalReceivable", 100m), ("InternalPayable", 100m),
            ("InternalRevenue", 50m), ("InternalCost", 30m),
            ("UnrealizedProfit", 10m), ("InternalInvestment", 200m), ("InternalEquity", 200m)
        });
        Assert.Equal(690m, r["assets"]!.GetValue<decimal>());   // 1000-100-10-200
        Assert.Equal(300m, r["liabilities"]!.GetValue<decimal>()); // 400-100
        Assert.Equal(400m, r["equity"]!.GetValue<decimal>());   // 600-200
        Assert.Equal(20m, r["netProfit"]!.GetValue<decimal>()); // 50-50+30-10
        Assert.Equal(100m, r["eliminated"]!["InternalReceivable"]!.GetValue<decimal>());
        Assert.True(ConsolidationPolicy.ValidKind("InternalCost"));
        Assert.False(ConsolidationPolicy.ValidKind("Magic"));
        var empty = ConsolidationPolicy.Apply(1000m, 400m, 600m, 50m, Array.Empty<(string, decimal)>());
        Assert.Equal(1000m, empty["assets"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task 内部往来候选_按名录提取未收余额_快照携带()
    {
        await _f.Found();
        await _f.Submit("MaterialDefined", "op", null, new JsonObject { ["materialId"] = "p1", ["name"] = "产品甲", ["unit"] = "件", ["category"] = "goods" }, Fixture.Ev("物料档案"));
        await _f.Submit("WarehouseDefined", "op", null, new JsonObject { ["warehouseId"] = "w1", ["name"] = "一号仓" }, Fixture.Ev("仓库档案"));
        await _f.Submit("StockReceived", "op", null, new JsonObject { ["materialId"] = "p1", ["warehouse"] = "w1", ["qty"] = 100, ["unitCost"] = 10, ["paid"] = true, ["supplier"] = "供应商A", ["memo"] = "期初入库" }, Fixture.Ev("入库单+回单"));
        await _f.RecordResolution("RES-CS1", "SalesOrder");
        await _f.Submit("SalesOrderConfirmed", "op", "RES-CS1", new JsonObject
        {
            ["orderId"] = "SO-IN", ["customer"] = "孙公司C", ["amount"] = 2000, ["employeeId"] = "e1",
            ["materialId"] = "p1", ["warehouse"] = "w1", ["qty"] = 10
        }, Fixture.Ev("销售合同"));
        await _f.RecordResolution("RES-CS2", "SalesOrder");
        await _f.Submit("SalesOrderConfirmed", "op", "RES-CS2", new JsonObject
        {
            ["orderId"] = "SO-OUT", ["customer"] = "外部客户", ["amount"] = 900, ["employeeId"] = "e1",
            ["materialId"] = "p1", ["warehouse"] = "w1", ["qty"] = 5
        }, Fixture.Ev("销售合同"));
        // 名录未登记：候选为0
        var s0 = await EquiLedger.Api.Endpoints.GroupSnapshot(_f.Db, 0);
        Assert.Equal(0m, s0["internalReceivable"]!.GetValue<decimal>());
        await using (var c = _f.Db.App())
            await c.Exec("INSERT INTO proj.group_internal_parties(name,note) VALUES('孙公司C','集团内')");
        var s1 = await EquiLedger.Api.Endpoints.GroupSnapshot(_f.Db, 0);
        Assert.Equal(2000m, s1["internalReceivable"]!.GetValue<decimal>()); // 仅内部客户未收余额
        Assert.Equal(0m, s1["internalPayable"]!.GetValue<decimal>());
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}