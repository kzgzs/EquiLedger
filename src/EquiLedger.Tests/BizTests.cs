// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>经营业务通用台账：37 菜单新增领域与补充内容统一入事件链，可状态流转、可关联、可验真。</summary>
public class BizTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    [Fact]
    public async Task BizRecorded_落台账_状态流转留痕()
    {
        await _f.Found();
        await _f.Submit("BizRecorded", "op", null, new JsonObject
        {
            ["kind"] = "sales_order", ["bizId"] = "SO-1", ["title"] = "销售订单·客户A",
            ["refId"] = "C-1", ["owner"] = "op", ["priority"] = "高", ["amount"] = 5000,
            ["data"] = new JsonObject { ["customer"] = "客户A", ["product"] = "p1" },
            ["links"] = new JsonArray { "C-1", "CT-1" },
        }, Fixture.Ev("销售订单"));
        var rows = await _f.Rows("SELECT kind,status,amount FROM proj.biz_records WHERE record_id='SO-1'");
        Assert.Single(rows);
        Assert.Equal("sales_order", rows[0]["kind"]);
        Assert.Equal("待处理", rows[0]["status"]);
        Assert.True(Convert.ToDecimal(rows[0]["amount"]) == 5000m);
        await _f.Submit("BizStatusChanged", "op", null, new JsonObject { ["recordId"] = "SO-1", ["status"] = "已完成", ["note"] = "已收款" });
        var st = await _f.Rows("SELECT status FROM proj.biz_records WHERE record_id='SO-1'");
        Assert.Equal("已完成", st[0]["status"]);
        // 事件链留痕：两条事件均入库可验真
        var evs = await _f.Rows("SELECT event_type FROM events.event_log WHERE event_type IN ('BizRecorded','BizStatusChanged')");
        Assert.Equal(2, evs.Count);
    }

    [Fact]
    public async Task BizRecorded_缺类别标题被拒()
    {
        await _f.Found();
        var e1 = await _f.SubmitFails("BizRecorded", "op", null, new JsonObject { ["title"] = "无类别" });
        Assert.Equal("BadParams", e1.Kind);
        var e2 = await _f.SubmitFails("BizRecorded", "op", null, new JsonObject { ["kind"] = "budget" });
        Assert.Equal("BadParams", e2.Kind);
    }
}