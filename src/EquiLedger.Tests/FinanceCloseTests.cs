// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Storage;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>1.9.0 财务深度：结账前置（试算平衡+流水异常清零）与银行流水自动匹配。</summary>
public class FinanceCloseTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    [Fact]
    public async Task PeriodClose_Ok_WhenBalancedAndClean()
    {
        await _f.Found();
        await _f.Submit("CapitalPaidIn", "op", null, new JsonObject { ["partyId"] = "alice", ["amount"] = 600000 }, Fixture.Ev("银行回单"));
        await _f.RecordResolution("RES-C1", "PeriodClose");
        await _f.Submit("PeriodClosed", "op", "RES-C1", new JsonObject { ["period"] = "2026-12" });
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.period_locks WHERE period='2026-12'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task PeriodClose_Blocked_ByUnmatchedBankFlow_AndAutoMatchWorks()
    {
        await _f.Found();
        await _f.Submit("CapitalPaidIn", "op", null, new JsonObject { ["partyId"] = "alice", ["amount"] = 600000 }, Fixture.Ev("银行回单"));
        // 无 refEventId 的流入流水：应自动匹配到资本实缴的 Bank 借方分录
        await _f.Submit("BankFlowImported", "op", null, new JsonObject
        {
            ["flows"] = new JsonArray { new JsonObject { ["flowId"] = "F1", ["direction"] = "In", ["counterparty"] = "alice", ["amount"] = 600000, ["flowDate"] = "2026-12-01" } }
        }, Fixture.Ev("银行对账单"));
        Assert.Equal("Matched", (string)(await _f.Rows("SELECT status FROM proj.bank_flows WHERE flow_id='F1'"))[0]["status"]!);
        // 金额不符的流水：挂异常并阻止结账
        await _f.Submit("BankFlowImported", "op", null, new JsonObject
        {
            ["flows"] = new JsonArray { new JsonObject { ["flowId"] = "F2", ["direction"] = "In", ["counterparty"] = "不明", ["amount"] = 12345, ["flowDate"] = "2026-12-02" } }
        }, Fixture.Ev("银行对账单"));
        await _f.RecordResolution("RES-C2", "PeriodClose");
        var ex = await _f.SubmitFails("PeriodClosed", "op", "RES-C2", new JsonObject { ["period"] = "2026-12" });
        Assert.Equal("CloseBankException", ex.Kind);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}