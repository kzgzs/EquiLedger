// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>2.1.0 首批：合同全生命周期（履约里程碑/续签/归档）硬闸与留痕。</summary>
public class ContractLifecycleTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    [Fact]
    public async Task 履约里程碑_续签_归档_全链路()
    {
        await _f.Found();
        await _f.SignContract("CT-L1", "经营类", "销售合同", new JsonArray("alice"));
        await _f.Submit("ContractMilestonePerformed", "op", null, new JsonObject
        {
            ["contractId"] = "CT-L1", ["milestone"] = "首批交付验收合格", ["performedOn"] = "2026-12-01", ["amount"] = 50000
        }, Fixture.Ev("验收单"));
        Assert.Equal(1, await _f.ScalarD("SELECT COUNT(*) FROM proj.contract_milestones WHERE contract_id='CT-L1'"));
        // 生效且未到期不可归档
        var early = await _f.SubmitFails("ContractArchived", "op", null, new JsonObject { ["contractId"] = "CT-L1" }, Fixture.Ev("归档申请"));
        Assert.Equal("BadStatus", early.Kind);
        // 续签：新合同挂 renewalOf，旧合同自动 Renewed
        await _f.RecordResolution("RES-C-CT-L2", "ContractSign", new JsonObject { ["contractId"] = "CT-L2" });
        await _f.Submit("ContractSigned", "op", "RES-C-CT-L2", new JsonObject
        {
            ["contractId"] = "CT-L2", ["category"] = "经营类", ["contractType"] = "销售合同",
            ["parties"] = new JsonArray("alice"), ["secrecy"] = "Internal", ["docHash"] = "hash-l2", ["clauses"] = new JsonArray(),
            ["renewalOf"] = "CT-L1"
        }, Fixture.Ev("续签合同件"));
        Assert.Equal("Renewed", (await _f.Rows("SELECT status FROM proj.contracts WHERE contract_id='CT-L1'"))[0]["status"]);
        // 已续签合同可归档；归档后不可再登记履约
        await _f.Submit("ContractArchived", "op", null, new JsonObject { ["contractId"] = "CT-L1" }, Fixture.Ev("归档清单"));
        Assert.Equal("Archived", (await _f.Rows("SELECT status FROM proj.contracts WHERE contract_id='CT-L1'"))[0]["status"]);
        var late = await _f.SubmitFails("ContractMilestonePerformed", "op", null, new JsonObject
        {
            ["contractId"] = "CT-L1", ["milestone"] = "补记", ["performedOn"] = "2026-12-02", ["amount"] = 0
        }, Fixture.Ev("验收单"));
        Assert.Equal("BadStatus", late.Kind);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 续签与履约_对象闸()
    {
        await _f.Found();
        await _f.RecordResolution("RES-C-CT-X", "ContractSign", new JsonObject { ["contractId"] = "CT-X" });
        var noOld = await _f.SubmitFails("ContractSigned", "op", "RES-C-CT-X", new JsonObject
        {
            ["contractId"] = "CT-X", ["category"] = "经营类", ["contractType"] = "销售合同",
            ["parties"] = new JsonArray("alice"), ["secrecy"] = "Internal", ["docHash"] = "h", ["clauses"] = new JsonArray(),
            ["renewalOf"] = "CT-NONE"
        }, Fixture.Ev("续签合同件"));
        Assert.Equal("NoContract", noOld.Kind);
        var noCt = await _f.SubmitFails("ContractMilestonePerformed", "op", null, new JsonObject
        {
            ["contractId"] = "CT-NONE", ["milestone"] = "x", ["performedOn"] = "2026-12-01", ["amount"] = 0
        }, Fixture.Ev("验收单"));
        Assert.Equal("NoContract", noCt.Kind);
        await _f.SignContract("CT-L3", "经营类", "销售合同", new JsonArray("alice"));
        var badDate = await _f.SubmitFails("ContractMilestonePerformed", "op", null, new JsonObject
        {
            ["contractId"] = "CT-L3", ["milestone"] = "x", ["performedOn"] = "", ["amount"] = 0
        }, Fixture.Ev("验收单"));
        Assert.Equal("BadParams", badDate.Kind);
    }
}