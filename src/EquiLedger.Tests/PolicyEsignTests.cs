// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Engine;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>2.1.2 税务政策版本管道：抓取草稿→决议审核→生效版本自增/旧版替代。</summary>
public class TaxPolicyTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    [Fact]
    public async Task 抓取_审核_生效_版本替代()
    {
        await _f.Found();
        await _f.Submit("TaxPolicyFetched", "op", null, new JsonObject
        {
            ["policyId"] = "TP-1", ["kind"] = "CIT", ["title"] = "小微企业所得税优惠", ["sourceUrl"] = "https://example.gov/p1", ["params"] = new JsonObject { ["rate"] = 0.20 }
        }, Fixture.Ev("政策原文抓取件"));
        var noRes = await _f.SubmitFails("TaxPolicyActivated", "op", null, new JsonObject { ["policyId"] = "TP-1" }, Fixture.Ev("审核依据"));
        Assert.Equal("NoResolution", noRes.Kind);
        await _f.RecordResolution("RES-TP1", "TaxPolicy", new JsonObject { ["policyId"] = "TP-1" });
        await _f.Submit("TaxPolicyActivated", "op", "RES-TP1", new JsonObject { ["policyId"] = "TP-1" }, Fixture.Ev("决议执行依据"));
        var r1 = (await _f.Rows("SELECT status,version FROM proj.tax_policies WHERE policy_id='TP-1'"))[0];
        Assert.Equal("Active", r1["status"]);
        Assert.Equal(1, Convert.ToInt32(r1["version"]));
        await _f.Submit("TaxPolicyFetched", "op", null, new JsonObject
        {
            ["policyId"] = "TP-2", ["kind"] = "CIT", ["title"] = "延续优化", ["sourceUrl"] = "https://example.gov/p2", ["params"] = new JsonObject { ["rate"] = 0.15 }
        }, Fixture.Ev("政策原文抓取件"));
        await _f.RecordResolution("RES-TP2", "TaxPolicy", new JsonObject { ["policyId"] = "TP-2" });
        await _f.Submit("TaxPolicyActivated", "op", "RES-TP2", new JsonObject { ["policyId"] = "TP-2" }, Fixture.Ev("决议执行依据"));
        Assert.Equal("Superseded", (await _f.Rows("SELECT status FROM proj.tax_policies WHERE policy_id='TP-1'"))[0]["status"]);
        Assert.Equal(2, Convert.ToInt32((await _f.Rows("SELECT version FROM proj.tax_policies WHERE policy_id='TP-2'"))[0]["version"]));
        await _f.RecordResolution("RES-TP1B", "TaxPolicy", new JsonObject { ["policyId"] = "TP-1" });
        var again = await _f.SubmitFails("TaxPolicyActivated", "op", "RES-TP1B", new JsonObject { ["policyId"] = "TP-1" }, Fixture.Ev("依据"));
        Assert.Equal("BadStatus", again.Kind);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}

/// <summary>2.1.3 外部签章配置化接入：环境变量齐备才启用正式调用路径（纯配置闸，不外呼）。
/// 与 EsignTests 同集合串行，避免进程级环境变量互扰。</summary>
[CollectionDefinition("EsignEnv")]
public class EsignEnvCollection { }

[Collection("EsignEnv")]
public class EsignConfigTests
{
    [Fact]
    public void 配置齐备才启用_缺项拒绝()
    {
        var keys = new[] { "EQUI_ESIGN_PROVIDER", "EQUI_ESIGN_API_BASE", "EQUI_ESIGN_APP_ID", "EQUI_ESIGN_APP_SECRET" };
        var old = keys.ToDictionary(k => k, k => Environment.GetEnvironmentVariable(k));
        try
        {
            Environment.SetEnvironmentVariable("EQUI_ESIGN_PROVIDER", "esignbao");
            Environment.SetEnvironmentVariable("EQUI_ESIGN_API_BASE", "http://127.0.0.1:9/");
            Environment.SetEnvironmentVariable("EQUI_ESIGN_APP_ID", "a");
            Environment.SetEnvironmentVariable("EQUI_ESIGN_APP_SECRET", "b");
            Assert.True(SignProvider.Configured);
            Assert.NotNull(SignProvider.Resolve());
            Assert.True(SignProvider.Status()["configured"]!.GetValue<bool>());
            Environment.SetEnvironmentVariable("EQUI_ESIGN_APP_SECRET", "");
            Assert.False(SignProvider.Configured);
            Assert.Null(SignProvider.Resolve());
            Environment.SetEnvironmentVariable("EQUI_ESIGN_APP_SECRET", "b");
            Environment.SetEnvironmentVariable("EQUI_ESIGN_PROVIDER", "none");
            Assert.False(SignProvider.Configured);
        }
        finally
        {
            foreach (var k in keys) Environment.SetEnvironmentVariable(k, old[k]);
        }
    }
}