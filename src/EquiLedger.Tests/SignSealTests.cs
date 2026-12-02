// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Engine;
using EquiLedger.Governance;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>1.7.0 统一签署体系：印章登记→决议启用→使用审批→盖章留痕；停用/撤销；签署方式闸（单独同意/二次认证/验签/证书）；表决签名入签署档案；Passkey 仅本人。</summary>
public class SignSealTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    private async Task<string> VotePass(string no)
    {
        await _f.Submit("ResolutionVoted", "alice", null, new JsonObject { ["resolutionNo"] = no, ["partyId"] = "alice", ["approve"] = true, ["role"] = "Shareholder", ["signatureHash"] = "sig-" + no });
        await _f.Submit("ResolutionVoted", "bob", null, new JsonObject { ["resolutionNo"] = no, ["partyId"] = "bob", ["approve"] = true, ["role"] = "Shareholder" });
        Assert.Equal(1m, await _f.ScalarD("SELECT CASE WHEN passed THEN 1 ELSE 0 END FROM proj.resolutions WHERE resolution_no='" + no + "'"));
        return no;
    }

    private async Task<(string Sid, string Rno)> RegisterSeal()
    {
        var e = await _f.Submit("SealRegistered", "op", null, new JsonObject
        {
            ["name"] = "合同专用章", ["kind"] = "Contract", ["imageHash"] = "ih1", ["certIssuer"] = "某CA", ["certSerial"] = "SN1",
            ["certValidFrom"] = "2026-01-01", ["certValidTo"] = "2029-01-01", ["certHash"] = "ch1",
            ["scope"] = "本公司合同", ["restrictions"] = "禁止对外担保", ["authorizedUsers"] = new JsonArray("op", "alice")
        }, Fixture.Ev("印章申请及制作资料+证书"));
        return ("SL" + e.EventId.ToString("N")[..10], "RES-SEAL-" + e.EventId.ToString("N")[..10]);
    }

    [Fact]
    public async Task 印章登记决议启用与使用审批盖章留痕()
    {
        await _f.Found();
        var (sid, rno) = await RegisterSeal();
        Assert.Equal("Pending", (string)(await _f.Rows("SELECT status FROM proj.seals WHERE seal_id='" + sid + "'"))[0]["status"]!);
        var ex0 = await _f.SubmitFails("SealStamped", "alice", null, new JsonObject { ["sealId"] = sid, ["docRef"] = "CT-1", ["docHash"] = "dh1" }, Fixture.Ev("文件"));
        Assert.Equal("SealNotActive", ex0.Kind);
        await VotePass(rno);
        await _f.Submit("SealActivated", "op", rno, new JsonObject { ["sealId"] = sid, ["name"] = "合同专用章", ["kind"] = "Contract" }, Fixture.Ev("启用执行依据"));
        var ex = await _f.SubmitFails("SealStamped", "alice", null, new JsonObject { ["sealId"] = sid, ["docRef"] = "CT-1", ["docHash"] = "dh1" }, Fixture.Ev("文件"));
        Assert.Equal("NoResolution", ex.Kind);
        var useNo = "RES-SU-1";
        await _f.Submit("ResolutionProposed", "op", null, new JsonObject
        {
            ["resolutionNo"] = useNo, ["title"] = "印章使用审批", ["kind"] = "SealUse", ["body"] = "Shareholders",
            ["params"] = new JsonObject { ["sealId"] = sid, ["docHash"] = "dh1", ["docRef"] = "CT-1" }
        }, Fixture.Ev("待盖章文件"));
        await VotePass(useNo);
        await _f.Submit("SealStamped", "alice", useNo, new JsonObject
        {
            ["sealId"] = sid, ["docRef"] = "CT-1", ["docHash"] = "dh1", ["docVersion"] = "v1", ["purpose"] = "销售合同"
        }, Fixture.Ev("待盖章文件"));
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.seal_usages WHERE seal_id='" + sid + "'"));
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.sign_records WHERE method='CompanySeal' AND user_id='alice'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 印章停用即时生效_撤销须决议()
    {
        await _f.Found();
        var (sid, rno) = await RegisterSeal();
        await VotePass(rno);
        await _f.Submit("SealActivated", "op", rno, new JsonObject { ["sealId"] = sid, ["name"] = "合同专用章", ["kind"] = "Contract" }, Fixture.Ev("启用执行依据"));
        await _f.Submit("SealSuspended", "op", null, new JsonObject { ["sealId"] = sid, ["reason"] = "印模泄露风控" }, Fixture.Ev("风控依据"));
        Assert.Equal("Suspended", (string)(await _f.Rows("SELECT status FROM proj.seals WHERE seal_id='" + sid + "'"))[0]["status"]!);
        var rvNo = "RES-SLRV-1";
        await _f.Submit("ResolutionProposed", "op", null, new JsonObject
        {
            ["resolutionNo"] = rvNo, ["title"] = "印章撤销", ["kind"] = "Seal", ["body"] = "Shareholders",
            ["params"] = new JsonObject { ["sealId"] = sid, ["name"] = "合同专用章", ["kind"] = "Contract" }
        }, Fixture.Ev("撤销议案"));
        var ex = await _f.SubmitFails("SealRevoked", "op", null, new JsonObject { ["sealId"] = sid, ["name"] = "合同专用章", ["kind"] = "Contract", ["reason"] = "泄露" }, Fixture.Ev("依据"));
        Assert.Equal("NoResolution", ex.Kind);
        await VotePass(rvNo);
        await _f.Submit("SealRevoked", "op", rvNo, new JsonObject { ["sealId"] = sid, ["name"] = "合同专用章", ["kind"] = "Contract", ["reason"] = "印模泄露" }, Fixture.Ev("撤销执行依据"));
        Assert.Equal("Revoked", (string)(await _f.Rows("SELECT status FROM proj.seals WHERE seal_id='" + sid + "'"))[0]["status"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 签署方式闸_指印单独同意与二次认证()
    {
        await _f.Found();
        await _f.Submit("SignatureRecorded", "alice", null, new JsonObject
        {
            ["docType"] = "Contract", ["docRef"] = "CT-9", ["docVersion"] = "v1", ["docHash"] = "dh9",
            ["method"] = "Handwrite", ["opinion"] = "Approve", ["signatureHash"] = "sh9", ["role"] = "Shareholder"
        }, Fixture.Ev("手写签名图"));
        var ex = await _f.SubmitFails("SignatureRecorded", "alice", null, new JsonObject
        {
            ["docType"] = "Contract", ["docRef"] = "CT-9", ["method"] = "PrintImage", ["signatureHash"] = "fp9", ["consent"] = false
        }, Fixture.Ev("指印图像"));
        Assert.Equal("ConsentRequired", ex.Kind);
        await _f.Submit("SignatureRecorded", "alice", null, new JsonObject
        {
            ["docType"] = "Contract", ["docRef"] = "CT-9", ["method"] = "PrintImage", ["signatureHash"] = "fp9", ["consent"] = true, ["role"] = "Shareholder"
        }, Fixture.Ev("指印图像"));
        Assert.Equal("BioVerifyRequired", (await _f.SubmitFails("SignatureRecorded", "alice", null, new JsonObject { ["method"] = "LocalBio" }, Fixture.Ev("断言"))).Kind);
        Assert.Equal("RoleDenied", (await _f.SubmitFails("SignatureRecorded", "alice", null, new JsonObject { ["method"] = "CompanySeal" }, Fixture.Ev("印模"))).Kind);
        Assert.Equal("CertRequired", (await _f.SubmitFails("SignatureRecorded", "alice", null, new JsonObject { ["method"] = "ReliableESign" }, Fixture.Ev("证书"))).Kind);
        Assert.Equal("OpSecretRequired", (await _f.SubmitFails("SignatureRecorded", "op", null, new JsonObject { ["method"] = "InternalConfirm" }, Fixture.Ev("确认"), opVerified: false)).Kind);
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.sign_records WHERE method='PrintImage' AND consent=TRUE"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 表决手写签名自动入签署档案()
    {
        await _f.Found();
        var e = await _f.Submit("ResolutionProposed", "op", null, new JsonObject
        {
            ["resolutionNo"] = "RES-SG-1", ["title"] = "签署测试议案", ["kind"] = "General", ["body"] = "Shareholders", ["params"] = new JsonObject()
        }, Fixture.Ev("议案材料"));
        await _f.Submit("ResolutionVoted", "alice", null, new JsonObject
        {
            ["resolutionNo"] = "RES-SG-1", ["partyId"] = "alice", ["approve"] = true, ["role"] = "Shareholder", ["signatureHash"] = "sig-sg"
        });
        var r = (await _f.Rows("SELECT * FROM proj.sign_records WHERE user_id='alice' AND method='Handwrite'"))[0];
        Assert.Equal("Resolution", (string)r["doc_type"]!);
        Assert.Equal("RES-SG-1", (string)r["doc_ref"]!);
        Assert.Equal("Shareholder", (string)r["role_at_sign"]!);
        Assert.Equal(e.EventId.ToString(), (string)r["doc_version"]!);
        Assert.Equal("sig-sg", (string)r["signature_hash"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 数字指印标记单独同意()
    {
        await _f.Found();
        var ex = await _f.SubmitFails("SignatureRecorded", "alice", null, new JsonObject
        {
            ["docType"] = "Other", ["docRef"] = "N-1", ["method"] = "PrintMark", ["signatureHash"] = "mk1", ["consent"] = false, ["route"] = "Internal"
        }, Fixture.Ev("指印标记图"));
        Assert.Equal("ConsentRequired", ex.Kind);
        await _f.Submit("SignatureRecorded", "alice", null, new JsonObject
        {
            ["docType"] = "Other", ["docRef"] = "N-1", ["method"] = "PrintMark", ["signatureHash"] = "mk1", ["consent"] = true, ["route"] = "Internal", ["role"] = "Shareholder"
        }, Fixture.Ev("指印标记图"));
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.sign_records WHERE method='PrintMark' AND consent=TRUE"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 正式路线文件锁定与多人同哈希签署()
    {
        await _f.Found();
        var ex0 = await _f.SubmitFails("SignatureRecorded", "alice", null, new JsonObject
        {
            ["docType"] = "Contract", ["docRef"] = "CT-L", ["docVersion"] = "v1", ["method"] = "Handwrite", ["signatureHash"] = "s1", ["route"] = "Formal"
        }, Fixture.Ev("签名图"));
        Assert.Equal("BadParams", ex0.Kind);
        await _f.Submit("SignatureRecorded", "alice", null, new JsonObject
        {
            ["docType"] = "Contract", ["docRef"] = "CT-L", ["docVersion"] = "v1", ["docHash"] = "dhL",
            ["method"] = "Handwrite", ["signatureHash"] = "s1", ["route"] = "Formal", ["role"] = "Shareholder"
        }, Fixture.Ev("签名图+文件"));
        await _f.Submit("SignatureRecorded", "bob", null, new JsonObject
        {
            ["docType"] = "Contract", ["docRef"] = "CT-L", ["docVersion"] = "v1", ["docHash"] = "dhL",
            ["method"] = "Handwrite", ["signatureHash"] = "s2", ["route"] = "Formal", ["role"] = "Shareholder"
        }, Fixture.Ev("签名图+文件"));
        var ex = await _f.SubmitFails("SignatureRecorded", "alice", null, new JsonObject
        {
            ["docType"] = "Contract", ["docRef"] = "CT-L", ["docVersion"] = "v1", ["docHash"] = "dhX",
            ["method"] = "Handwrite", ["signatureHash"] = "s3", ["route"] = "Formal"
        }, Fixture.Ev("签名图"));
        Assert.Equal("DocLocked", ex.Kind);
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.signed_docs WHERE doc_ref='CT-L' AND locked=TRUE"));
        Assert.Equal(2m, await _f.ScalarD("SELECT COUNT(*) FROM proj.sign_records WHERE doc_ref='CT-L'"));
        // 路线默认推导：决议类文件无 route 时归正式路线
        await _f.Submit("SignatureRecorded", "alice", null, new JsonObject
        {
            ["docType"] = "Resolution", ["docRef"] = "RES-X", ["docVersion"] = "v1", ["docHash"] = "dhR",
            ["method"] = "Handwrite", ["signatureHash"] = "s4"
        }, Fixture.Ev("签名图"));
        Assert.Equal("Formal", (string)(await _f.Rows("SELECT route FROM proj.sign_records WHERE doc_ref='RES-X'"))[0]["route"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task Passkey凭据仅本人管理且只存公钥()
    {
        await _f.Found();
        await _f.Submit("PasskeyRegistered", "alice", null, new JsonObject { ["credentialId"] = "cid1", ["publicKey"] = "pubkey-base64", ["userId"] = "alice" });
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.passkey_credentials WHERE user_id='alice'"));
        Assert.Equal("RoleDenied", (await _f.SubmitFails("PasskeyRegistered", "alice", null, new JsonObject { ["credentialId"] = "cid2", ["publicKey"] = "pk", ["userId"] = "bob" })).Kind);
        await _f.Submit("PasskeyRemoved", "alice", null, new JsonObject { ["credentialId"] = "cid1", ["userId"] = "alice" });
        Assert.Equal(0m, await _f.ScalarD("SELECT COUNT(*) FROM proj.passkey_credentials"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}