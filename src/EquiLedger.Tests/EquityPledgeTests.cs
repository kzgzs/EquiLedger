// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>1.9.4 股份制度：质押/冻结/限制未解除前，转让与退股一律被闸拦截；解除办结后恢复。</summary>
public class EquityPledgeTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    [Fact]
    public async Task Pledged_Share_Blocks_Transfer_And_Exit_Until_Released()
    {
        await _f.Found();
        // 股权台账登记质押（经营业务通用台账，事件链驱动）
        await _f.Submit("BizRecorded", "op", null, new JsonObject
        {
            ["kind"] = "equity_pledge", ["bizId"] = "PL-1", ["title"] = "bob股权质押",
            ["data"] = new JsonObject { ["shareholder"] = "bob", ["type"] = "质押", ["qty"] = 100000, ["detail"] = "银行贷款质押" }
        }, Fixture.Ev("质押合同+登记通知书"));

        await _f.SignContract("CT-P1", "股权类", "股权转让协议", new JsonArray("bob", "carol"));
        var tp = new JsonObject { ["fromParty"] = "bob", ["toParty"] = "carol", ["capitalAmount"] = 100000, ["price"] = 150000, ["contractId"] = "CT-P1" };
        await _f.RecordResolution("RES-P1", "ShareTransfer", new JsonObject
        {
            ["fromParty"] = "bob", ["toParty"] = "carol", ["capitalAmount"] = 100000, ["price"] = 150000,
            ["contractId"] = "CT-P1", ["preemptionWaived"] = true
        });
        var ex = await _f.SubmitFails("ShareTransfer", "op", "RES-P1", tp);
        Assert.Equal("SharePledged", ex.Kind);

        await _f.RecordResolution("RES-P2", "ShareExit", new JsonObject { ["partyId"] = "bob", ["capitalAmount"] = 100000 });
        var ex2 = await _f.SubmitFails("ShareExit", "op", "RES-P2", new JsonObject { ["partyId"] = "bob", ["capitalAmount"] = 100000 }, Fixture.Ev("退股申请+本人签署"));
        Assert.Equal("SharePledged", ex2.Kind);

        // 解除质押：台账记录办结后转让放行，税计算与 Cap Table 正常联动
        await _f.Submit("BizStatusChanged", "op", null, new JsonObject { ["recordId"] = "PL-1", ["status"] = "已完成", ["note"] = "质押解除登记" }, Fixture.Ev("解除质押登记证明"));
        await _f.Submit("ShareTransfer", "op", "RES-P1", tp);
        Assert.Equal(10000m, await _f.ScalarD("SELECT amount FROM proj.calc_results WHERE kind='TransferIIT'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}