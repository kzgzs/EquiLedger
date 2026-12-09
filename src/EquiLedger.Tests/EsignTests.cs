// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Engine;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>1.8.1 签署可信增强：外部签章适配层预留闸＋个人签署证据列入链可复验。</summary>
[Collection("EsignEnv")]
public class EsignTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    [Fact]
    public async Task ReliableESign_RequiresConfiguredProvider()
    {
        Assert.False(SignProvider.Configured);
        Assert.Null(SignProvider.Resolve());
        await _f.Found();
        var ex = await _f.SubmitFails("SignatureRecorded", "op", null, new JsonObject
        {
            ["method"] = "ReliableESign", ["certRef"] = "C1", ["docType"] = "Contract", ["docRef"] = "D1", ["docHash"] = "h1", ["consent"] = true
        });
        Assert.Equal("EsignNotConfigured", ex.Kind);
    }

    [Fact]
    public async Task LocalBio_AssertionColumns_PersistedAndVerifyOk()
    {
        await _f.Found();
        await _f.Submit("SignatureRecorded", "op", null, new JsonObject
        {
            ["method"] = "LocalBio", ["bioVerified"] = true, ["credentialId"] = "C1",
            ["docType"] = "Contract", ["docRef"] = "D2", ["docHash"] = "h2", ["consent"] = true
        });
        var r = (await _f.Rows("SELECT method,assertion_sig,pubkey_b64,rp_id FROM proj.sign_records WHERE doc_ref='D2'"))[0];
        Assert.Equal("LocalBio", (string)r["method"]!);
        Assert.Equal("", (string)r["assertion_sig"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}