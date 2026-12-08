// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>2.0.0 首批：销售成本配比（随单出库/扫码出库均入主营业务成本）＋库存不足闸。</summary>
public class ErpCostTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    private async Task Stock()
    {
        await _f.Submit("MaterialDefined", "op", null, new JsonObject { ["materialId"] = "p1", ["name"] = "产品甲", ["unit"] = "件", ["category"] = "goods" }, Fixture.Ev("物料档案"));
        await _f.Submit("WarehouseDefined", "op", null, new JsonObject { ["warehouseId"] = "w1", ["name"] = "一号仓" }, Fixture.Ev("仓库档案"));
        await _f.Submit("StockReceived", "op", null, new JsonObject { ["materialId"] = "p1", ["warehouse"] = "w1", ["qty"] = 100, ["unitCost"] = 10, ["paid"] = true, ["supplier"] = "供应商A", ["memo"] = "期初入库" }, Fixture.Ev("入库单+回单"));
    }

    [Fact]
    public async Task SalesOrder_With_Material_Carries_CostOfSales()
    {
        await _f.Found(); await Stock();
        await _f.RecordResolution("RES-SO1", "SalesOrder");
        await _f.Submit("SalesOrderConfirmed", "op", "RES-SO1", new JsonObject
        {
            ["orderId"] = "SO-1", ["customer"] = "客户Y", ["amount"] = 2000, ["employeeId"] = "e1",
            ["materialId"] = "p1", ["warehouse"] = "w1", ["qty"] = 10
        }, Fixture.Ev("销售合同"));
        Assert.Equal(100m, await _f.ScalarD("SELECT COALESCE(SUM(debit),0) FROM proj.ledger WHERE account='CostOfSales'"));
        Assert.Equal(90m, await _f.ScalarD("SELECT qty FROM proj.stock_balances WHERE material_id='p1' AND warehouse='w1'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task SalesOrder_Without_Material_NoCost_And_ShortStock_Rejected()
    {
        await _f.Found(); await Stock();
        await _f.RecordResolution("RES-SO2", "SalesOrder");
        await _f.Submit("SalesOrderConfirmed", "op", "RES-SO2", new JsonObject { ["orderId"] = "SO-2", ["customer"] = "客户Y", ["amount"] = 2000, ["employeeId"] = "e1" }, Fixture.Ev("销售合同"));
        Assert.Equal(0m, await _f.ScalarD("SELECT COALESCE(SUM(debit),0) FROM proj.ledger WHERE account='CostOfSales'"));
        await _f.RecordResolution("RES-SO3", "SalesOrder");
        var ex = await _f.SubmitFails("SalesOrderConfirmed", "op", "RES-SO3", new JsonObject
        {
            ["orderId"] = "SO-3", ["customer"] = "客户Y", ["amount"] = 2000, ["employeeId"] = "e1",
            ["materialId"] = "p1", ["warehouse"] = "w1", ["qty"] = 999
        }, Fixture.Ev("销售合同"));
        Assert.Equal("InsufficientStock", ex.Kind);
    }

    [Fact]
    public async Task SalesScanned_Cost_Goes_To_CostOfSales_Not_Expense()
    {
        await _f.Found(); await Stock();
        await _f.Submit("SalesScanned", "op", null, new JsonObject
        {
            ["orderId"] = "SO-9", ["customer"] = "客户A", ["amount"] = 500, ["materialId"] = "p1", ["warehouse"] = "w1", ["qty"] = 2, ["employeeId"] = "e1"
        }, Fixture.Ev("销售扫码"));
        Assert.Equal(20m, await _f.ScalarD("SELECT COALESCE(SUM(debit),0) FROM proj.ledger WHERE account='CostOfSales'"));
        Assert.Equal(0m, await _f.ScalarD("SELECT COALESCE(SUM(debit),0) FROM proj.ledger WHERE account='Expense' AND memo LIKE '%销售扫码%'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task Collection_Over_Order_Rejected_And_Partial_Settles()
    {
        await _f.Found();
        await _f.RecordResolution("RES-SO4", "SalesOrder");
        await _f.Submit("SalesOrderConfirmed", "op", "RES-SO4", new JsonObject { ["orderId"] = "SO-4", ["customer"] = "客户Z", ["amount"] = 2000, ["employeeId"] = "e1" }, Fixture.Ev("销售合同"));
        await _f.Submit("CollectionReceived", "op", null, new JsonObject { ["orderId"] = "SO-4", ["amount"] = 1500 }, Fixture.Ev("回款回单"));
        var over = await _f.SubmitFails("CollectionReceived", "op", null, new JsonObject { ["orderId"] = "SO-4", ["amount"] = 600 }, Fixture.Ev("回款回单"));
        Assert.Equal("OverCollection", over.Kind);
        var noOrder = await _f.SubmitFails("CollectionReceived", "op", null, new JsonObject { ["orderId"] = "SO-NONE", ["amount"] = 100 }, Fixture.Ev("回款回单"));
        Assert.Equal("NoOrder", noOrder.Kind);
        await _f.Submit("CollectionReceived", "op", null, new JsonObject { ["orderId"] = "SO-4", ["amount"] = 500 }, Fixture.Ev("回款回单"));
        Assert.Equal(0m, await _f.ScalarD("SELECT COALESCE(SUM(debit-credit),0) FROM proj.ledger WHERE account='AR'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}