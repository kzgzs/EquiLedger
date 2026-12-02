// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Governance;
using EquiLedger.Storage;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>1.5.0：独资类向导身份限制 / 个人资料自维护 / 操作员交接 / 紧急接管（历史保留、不清库）。</summary>
public class HandoverTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    private static JsonObject Successor(string un = "newop", string rn = "接任者") => new()
    {
        ["username"] = un, ["realName"] = rn, ["idNumber"] = "110101199202023456"
    };

    [Fact]
    public async Task 独资类向导_仅操作员与监事()
    {
        var ex = await _f.SubmitFails("CompanyFounded", "founder", null, new JsonObject
        {
            ["company"] = new JsonObject { ["name"] = "独资测试", ["type"] = "个人独资企业", ["registeredCapital"] = 100000, ["industryTags"] = new JsonArray() },
            ["accounts"] = new JsonArray(
                new JsonObject { ["username"] = "op", ["displayName"] = "老板", ["role"] = "Operator", ["password"] = "Op#12345", ["realName"] = "操建国", ["idNumber"] = "110101198001011234" },
                new JsonObject { ["username"] = "alice", ["displayName"] = "股东", ["role"] = "Shareholder", ["realName"] = "爱丽丝", ["idNumber"] = "110101198501012345" })
        });
        Assert.Equal("SoloRoles", ex.Kind);
        await _f.FoundSolo("个体工商户");
        Assert.Equal(2m, await _f.ScalarD("SELECT COUNT(*) FROM proj.accounts"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 个人资料_本人自维护_实名类须二次认证()
    {
        await _f.Found();
        await _f.Submit("OpSecretChanged", "op", null, new JsonObject { ["userId"] = "op", ["opHash"] = EquiLedger.Core.Crypto.HashPassword("OP#12345") });
        var ex0 = await _f.SubmitFails("ProfileIdentityUpdated", "op", null, new JsonObject { ["userId"] = "op", ["bankAccount"] = "6222000011112222" }, opVerified: false);
        Assert.Equal("OpSecretRequired", ex0.Kind);
        await _f.Submit("ProfileIdentityUpdated", "op", null, new JsonObject { ["userId"] = "op", ["realName"] = "操建国", ["bankAccount"] = "6222000011112222", ["socialAccount"] = "SB410001" });
        await _f.Submit("ProfileContactUpdated", "op", null, new JsonObject { ["userId"] = "op", ["wechat"] = "wx_op", ["email"] = "op@djkz.top" });
        Assert.Equal("6222000011112222", (string)(await _f.Rows("SELECT bank_account FROM proj.accounts WHERE user_id='op'"))[0]["bank_account"]!);
        var ex1 = await _f.SubmitFails("ProfileContactUpdated", "alice", null, new JsonObject { ["userId"] = "op", ["wechat"] = "hack" });
        Assert.Equal("RoleDenied", ex1.Kind);
        await _f.Submit("ProfileContactUpdated", "alice", null, new JsonObject { ["userId"] = "alice", ["wechat"] = "wx_alice", ["alipay"] = "ali_alice", ["dingtalk"] = "dd_alice" });
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 操作员交接_独资_全流程_历史保留()
    {
        await _f.FoundSolo();
        await using (var conn = _f.Db.App()) await conn.Exec("INSERT INTO proj.sessions(token,user_id,created_at) VALUES('tok-op','op',now())");
        var e = await _f.Submit("HandoverStarted", "op", null, new JsonObject
        {
            ["successor"] = Successor(), ["effectiveAt"] = DateTime.UtcNow.AddSeconds(-1).ToString("O"), ["note"] = "离职交接"
        }, Fixture.Ev("交接授权书+交接清单"));
        var hid = "HO" + e.EventId.ToString("N")[..10];
        await _f.ActivatePending(); // 接任者本人经邀请链接自设凭据
        var exEarly = await _f.SubmitFails("HandoverCompleted", "newop", null, new JsonObject { ["handoverId"] = hid });
        Assert.Equal("BadState", exEarly.Kind); // 未确认接任授权
        await _f.Submit("HandoverAccepted", "newop", null, new JsonObject { ["handoverId"] = hid });
        var exWho = await _f.SubmitFails("HandoverCompleted", "sup", null, new JsonObject { ["handoverId"] = hid });
        Assert.Equal("RoleDenied", exWho.Kind);
        await _f.Submit("HandoverCompleted", "newop", null, new JsonObject { ["handoverId"] = hid });
        Assert.Equal("FormerOperator", (string)(await _f.Rows("SELECT role FROM proj.accounts WHERE user_id='op'"))[0]["role"]!);
        Assert.Equal("Operator", (string)(await _f.Rows("SELECT role FROM proj.accounts WHERE user_id='newop'"))[0]["role"]!);
        Assert.Equal(0m, await _f.ScalarD("SELECT COUNT(*) FROM proj.sessions WHERE user_id='op'"));
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.company")); // 不清库
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM events.event_log WHERE actor_id='op'") >= 1); // 历史仍归属原操作员
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 操作员交接_多元主体_须交接决议_未生效时点拒绝()
    {
        await _f.Found();
        await _f.Submit("OpSecretChanged", "op", null, new JsonObject { ["userId"] = "op", ["opHash"] = EquiLedger.Core.Crypto.HashPassword("OP#12345") });
        var exNo = await _f.SubmitFails("HandoverStarted", "op", null, new JsonObject { ["toUserId"] = "sup", ["effectiveAt"] = DateTime.UtcNow.ToString("O") }, Fixture.Ev("交接清单"));
        Assert.Equal("NoResolution", exNo.Kind);
        await _f.RecordResolution("RES-HO", "OperatorHandover");
        var e = await _f.Submit("HandoverStarted", "op", "RES-HO", new JsonObject { ["toUserId"] = "sup", ["effectiveAt"] = DateTime.UtcNow.AddHours(1).ToString("O") }, Fixture.Ev("交接决议+授权书"));
        var hid = "HO" + e.EventId.ToString("N")[..10];
        await _f.Submit("HandoverAccepted", "sup", null, new JsonObject { ["handoverId"] = hid });
        var exEarly = await _f.SubmitFails("HandoverCompleted", "sup", null, new JsonObject { ["handoverId"] = hid });
        Assert.Equal("TooEarly", exEarly.Kind);
        await _f.Submit("HandoverCancelled", "op", null, new JsonObject { ["handoverId"] = hid });
        Assert.Equal("Cancelled", (string)(await _f.Rows("SELECT status FROM proj.handovers WHERE handover_id='" + hid + "'"))[0]["status"]!);
        Assert.Equal("Operator", (string)(await _f.Rows("SELECT role FROM proj.accounts WHERE user_id='op'"))[0]["role"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 紧急接管_申请冻结_治理核验_继任者独立账号()
    {
        await _f.FoundSolo("一人有限责任公司", new JsonObject { ["name"] = "操紧急", ["phone"] = "13800000000", ["relation"] = "配偶", ["canInitiate"] = true });
        await using (var conn = _f.Db.App()) await conn.Exec("INSERT INTO proj.sessions(token,user_id,created_at) VALUES('tok-op2','op',now())");
        var exBad = await _f.SubmitFails("EmergencyRequested", "system", null, new JsonObject
        {
            ["contactName"] = "操紧急", ["contactPhone"] = "13900000000", ["applicantName"] = "操紧急", ["successor"] = Successor("heir", "继承人")
        }, Fixture.Ev("死亡证明"));
        Assert.Equal("ContactMismatch", exBad.Kind);
        var e = await _f.Submit("EmergencyRequested", "system", null, new JsonObject
        {
            ["contactName"] = "操紧急", ["contactPhone"] = "13800000000", ["applicantName"] = "操紧急", ["relation"] = "配偶",
            ["reason"] = "操作员去世", ["successor"] = Successor("heir", "继承人")
        }, Fixture.Ev("死亡证明+继承公证书"));
        var cid = "EM" + e.EventId.ToString("N")[..10];
        Assert.Equal(1m, await _f.ScalarD("SELECT CASE WHEN frozen THEN 1 ELSE 0 END FROM proj.accounts WHERE user_id='op'"));
        Assert.Equal(0m, await _f.ScalarD("SELECT COUNT(*) FROM proj.sessions WHERE user_id='op'"));
        var exOp = await _f.SubmitFails("CompanyInfoChanged", "op", "RES-X", new JsonObject { ["name"] = "x", ["industryTags"] = new JsonArray() });
        Assert.Equal("AccountDisabled", exOp.Kind); // 高风险权限暂停
        var token = (string)(await _f.Rows("SELECT review_token FROM proj.emergency_cases WHERE case_id='" + cid + "'"))[0]["review_token"]!;
        var exTok = await _f.SubmitFails("EmergencyReviewed", "system", null, new JsonObject { ["caseId"] = cid, ["approve"] = true, ["reviewToken"] = token, ["legalRefs"] = new JsonArray(new JsonObject { ["name"] = "继承公证", ["hash"] = "h" }) });
        Assert.Equal("ReviewChannel", exTok.Kind); // 有在世治理身份须由其核验
        var exNoLegal = await _f.SubmitFails("EmergencyReviewed", "sup", null, new JsonObject { ["caseId"] = cid, ["approve"] = true });
        Assert.Equal("NoEvidence", exNoLegal.Kind);
        await _f.Submit("EmergencyReviewed", "sup", null, new JsonObject
        {
            ["caseId"] = cid, ["approve"] = true,
            ["legalRefs"] = new JsonArray(new JsonObject { ["name"] = "继承公证书+登记变更材料", ["hash"] = "legal1" })
        }, Fixture.Ev("法律核验材料"));
        await _f.ActivatePending(); // 继任者本人自设登录/操作密码
        await _f.Submit("EmergencyCompleted", "heir", null, new JsonObject { ["caseId"] = cid });
        Assert.Equal("Operator", (string)(await _f.Rows("SELECT role FROM proj.accounts WHERE user_id='heir'"))[0]["role"]!);
        Assert.Equal("FormerOperator", (string)(await _f.Rows("SELECT role FROM proj.accounts WHERE user_id='op'"))[0]["role"]!);
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.company")); // 紧急接管≠数据重置
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 紧急接管_无在世治理身份_联系人令牌核验()
    {
        await _f.FoundSolo("个人独资企业", new JsonObject { ["name"] = "操紧急", ["phone"] = "13800000000", ["canInitiate"] = true }, withSupervisor: false);
        var e = await _f.Submit("EmergencyRequested", "system", null, new JsonObject
        {
            ["contactName"] = "操紧急", ["contactPhone"] = "13800000000", ["applicantName"] = "操紧急",
            ["reason"] = "操作员重病失能", ["successor"] = Successor("heir2", "继任者")
        }, Fixture.Ev("失能鉴定+授权委托"));
        var cid = "EM" + e.EventId.ToString("N")[..10];
        var token = (string)(await _f.Rows("SELECT review_token FROM proj.emergency_cases WHERE case_id='" + cid + "'"))[0]["review_token"]!;
        await _f.Submit("EmergencyReviewed", "system", null, new JsonObject
        {
            ["caseId"] = cid, ["approve"] = true, ["reviewToken"] = token,
            ["legalRefs"] = new JsonArray(new JsonObject { ["name"] = "失能鉴定+授权委托公证", ["hash"] = "legal2" })
        }, Fixture.Ev("法律核验材料"));
        await _f.ActivatePending();
        await _f.Submit("EmergencyCompleted", "heir2", null, new JsonObject { ["caseId"] = cid });
        Assert.Equal("Operator", (string)(await _f.Rows("SELECT role FROM proj.accounts WHERE user_id='heir2'"))[0]["role"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 紧急接管_多治理身份_联合核验全票通过()
    {
        await _f.Found(); // op + alice/bob 股东 + sup 监事 + adm
        await _f.Submit("EmergencyContactUpdated", "op", null, new JsonObject
        {
            ["contact"] = new JsonObject { ["name"] = "操紧急", ["phone"] = "13800000000", ["relation"] = "配偶", ["canInitiate"] = true },
            ["opVerified"] = true
        }, Fixture.Ev("联系人登记依据"));
        var e = await _f.Submit("EmergencyRequested", "system", null, new JsonObject
        {
            ["contactName"] = "操紧急", ["contactPhone"] = "13800000000", ["applicantName"] = "操紧急",
            ["reason"] = "操作员去世", ["successor"] = Successor("heir3", "继任者")
        }, Fixture.Ev("死亡证明+继承公证"));
        var cid = "EM" + e.EventId.ToString("N")[..10];
        // 登录通知事件：每位在世治理身份各收到一条待核验待办
        Assert.Equal(3m, await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='Emergency' AND status='Open' AND assignee IN ('alice','bob','sup')"));
        JsonArray Legal() => new(new JsonObject { ["name"] = "继承公证书", ["hash"] = "legal3" });
        await _f.Submit("EmergencyReviewed", "alice", null, new JsonObject { ["caseId"] = cid, ["approve"] = true, ["legalRefs"] = Legal() });
        Assert.Equal("Pending", (string)(await _f.Rows("SELECT status FROM proj.emergency_cases WHERE case_id='" + cid + "'"))[0]["status"]!); // 单票不足
        var exDup = await _f.SubmitFails("EmergencyReviewed", "alice", null, new JsonObject { ["caseId"] = cid, ["approve"] = true, ["legalRefs"] = Legal() });
        Assert.Equal("AlreadyReviewed", exDup.Kind); // 一人一票
        await _f.Submit("EmergencyReviewed", "bob", null, new JsonObject { ["caseId"] = cid, ["approve"] = true, ["legalRefs"] = Legal() });
        Assert.Equal("Pending", (string)(await _f.Rows("SELECT status FROM proj.emergency_cases WHERE case_id='" + cid + "'"))[0]["status"]!);
        await _f.Submit("EmergencyReviewed", "sup", null, new JsonObject { ["caseId"] = cid, ["approve"] = true, ["legalRefs"] = Legal() });
        Assert.Equal("Approved", (string)(await _f.Rows("SELECT status FROM proj.emergency_cases WHERE case_id='" + cid + "'"))[0]["status"]!); // 全票通过
        Assert.Equal(0m, await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='Emergency' AND status='Open' AND detail->>'caseId'='" + cid + "'"));
        await _f.ActivatePending();
        await _f.Submit("EmergencyCompleted", "heir3", null, new JsonObject { ["caseId"] = cid });
        Assert.Equal("Operator", (string)(await _f.Rows("SELECT role FROM proj.accounts WHERE user_id='heir3'"))[0]["role"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}