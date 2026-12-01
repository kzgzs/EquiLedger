// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Core;
using EquiLedger.Storage;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>身份权限与安全基础：邀请激活/凭据本人自设/操作密码二次认证/三会表决资格与计票/质询留痕。</summary>
public class SecurityTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    private async Task<string> InviteOf(string userId, string kind = "activate") =>
        Pg.S((await _f.Rows($"SELECT token FROM proj.invites WHERE user_id='{userId}' AND kind='{kind}' AND used=FALSE"))[0]["token"]);

    [Fact]
    public async Task 邀请激活_密码本人自设_一次性()
    {
        await _f.Found();
        await _f.RecordResolution("RES-S1", "AccountManage", new JsonObject { ["username"] = "carol" });
        await _f.Submit("AccountAdded", "op", "RES-S1", new JsonObject
        {
            ["username"] = "carol", ["displayName"] = "股东丙", ["role"] = "Shareholder", ["partyId"] = "carol",
            ["realName"] = "卡罗尔", ["idNumber"] = "110101199201016789"
        }, Fixture.Ev("决议+身份证明"));
        Assert.Equal("Pending", Pg.S((await _f.Rows("SELECT status FROM proj.accounts WHERE user_id='carol'"))[0]["status"]));
        var token = await InviteOf("carol");
        await _f.Submit("AccountActivated", "carol", null, new JsonObject
        {
            ["token"] = token, ["userId"] = "carol",
            ["pwdHash"] = Crypto.HashPassword("C#123456"), ["opHash"] = Crypto.HashPassword("COP#12345")
        });
        var acc = (await _f.Rows("SELECT status,pwd_hash,op_hash FROM proj.accounts WHERE user_id='carol'"))[0];
        Assert.Equal("Active", Pg.S(acc["status"]));
        Assert.True(Crypto.VerifyPassword("C#123456", Pg.S(acc["pwd_hash"])));
        Assert.True(Crypto.VerifyPassword("COP#12345", Pg.S(acc["op_hash"])));
        // 链接一次性：重复使用拒绝
        var ex = await _f.SubmitFails("AccountActivated", "carol", null, new JsonObject
        {
            ["token"] = token, ["userId"] = "carol", ["pwdHash"] = Crypto.HashPassword("X#123456"), ["opHash"] = Crypto.HashPassword("XOP#12345")
        });
        Assert.Equal("BadInvite", ex.Kind);
        // 他人不能替本人激活
        await _f.RecordResolution("RES-S2", "AccountManage", new JsonObject { ["username"] = "dave" });
        await _f.Submit("AccountAdded", "op", "RES-S2", new JsonObject
        {
            ["username"] = "dave", ["displayName"] = "董事丁", ["role"] = "Director",
            ["realName"] = "戴夫", ["idNumber"] = "110101199201016780"
        }, Fixture.Ev("决议"));
        var t2 = await InviteOf("dave");
        var ex2 = await _f.SubmitFails("AccountActivated", "op", null, new JsonObject
        {
            ["token"] = t2, ["userId"] = "dave", ["pwdHash"] = Crypto.HashPassword("D#123456"), ["opHash"] = Crypto.HashPassword("DOP#12345")
        });
        Assert.Equal("RoleDenied", ex2.Kind);
    }

    [Fact]
    public async Task 操作密码_重要操作二次认证()
    {
        await _f.Found(); // op 向导自设登录密码但未设操作密码
        await _f.RecordResolution("RES-S3", "CompanyChange");
        // 未设操作密码者提交重要操作：拒绝并提示先设置
        var ex0 = await _f.SubmitFails("CompanyInfoChanged", "op", "RES-S3", new JsonObject { ["name"] = "新名", ["industryTags"] = new JsonArray("软件") }, Fixture.Ev("决议"), opVerified: false);
        Assert.Equal("OpSecretRequired", ex0.Kind);
        // 本人设置操作密码后：未核验拒绝，核验通过放行
        await _f.Submit("OpSecretChanged", "op", null, new JsonObject { ["userId"] = "op", ["opHash"] = Crypto.HashPassword("OP#12345") });
        var ex1 = await _f.SubmitFails("CompanyInfoChanged", "op", "RES-S3", new JsonObject { ["name"] = "新名", ["industryTags"] = new JsonArray("软件") }, Fixture.Ev("决议"), opVerified: false);
        Assert.Equal("OpSecretRequired", ex1.Kind);
        await _f.Submit("CompanyInfoChanged", "op", "RES-S3", new JsonObject { ["name"] = "新名", ["industryTags"] = new JsonArray("软件") }, Fixture.Ev("决议"), opVerified: true);
        Assert.Equal("新名", Pg.S((await _f.Rows("SELECT name FROM proj.company WHERE id=1"))[0]["name"]));
        // 他人不能替操作员设置操作密码
        var ex2 = await _f.SubmitFails("OpSecretChanged", "alice", null, new JsonObject { ["userId"] = "op", ["opHash"] = Crypto.HashPassword("EVIL#123") });
        Assert.Equal("RoleDenied", ex2.Kind);
    }

    [Fact]
    public async Task 三会表决_资格与计票_监事不表决股东会()
    {
        await _f.Found();
        await _f.RecordResolution("RES-S4", "AccountManage", new JsonObject { ["username"] = "dir1" });
        await _f.Submit("AccountAdded", "op", "RES-S4", new JsonObject
        {
            ["username"] = "dir1", ["displayName"] = "董事一", ["role"] = "Director",
            ["realName"] = "董一", ["idNumber"] = "110101199201016781"
        }, Fixture.Ev("决议"));
        var t = await InviteOf("dir1");
        await _f.Submit("AccountActivated", "dir1", null, new JsonObject { ["token"] = t, ["userId"] = "dir1", ["pwdHash"] = Crypto.HashPassword("D#123456"), ["opHash"] = Crypto.HashPassword("DOP#12345") });
        await _f.RecordResolution("RES-S5", "AccountManage", new JsonObject { ["username"] = "chair" });
        await _f.Submit("AccountAdded", "op", "RES-S5", new JsonObject
        {
            ["username"] = "chair", ["displayName"] = "董事长", ["role"] = "Chairman",
            ["realName"] = "董长", ["idNumber"] = "110101199201016782"
        }, Fixture.Ev("决议"));
        var t2 = await InviteOf("chair");
        await _f.Submit("AccountActivated", "chair", null, new JsonObject { ["token"] = t2, ["userId"] = "chair", ["pwdHash"] = Crypto.HashPassword("H#123456"), ["opHash"] = Crypto.HashPassword("HOP#12345") });
        // 董事会议案：监事表决被拒；董事/董事长一人一票过半通过
        await _f.Submit("ResolutionProposed", "op", null, new JsonObject
        {
            ["resolutionNo"] = "R-B1", ["title"] = "董事会事项", ["kind"] = "General", ["body"] = "Board", ["params"] = new JsonObject()
        }, Fixture.Ev("议案"));
        var ex = await _f.SubmitFails("ResolutionVoted", "sup", null, new JsonObject { ["resolutionNo"] = "R-B1", ["approve"] = true });
        Assert.Equal("RoleDenied", ex.Kind);
        await _f.Submit("ResolutionVoted", "dir1", null, new JsonObject { ["resolutionNo"] = "R-B1", ["approve"] = true });
        Assert.Equal(0m, await _f.ScalarD("SELECT CASE WHEN passed THEN 1 ELSE 0 END FROM proj.resolutions WHERE resolution_no='R-B1'"));
        await _f.Submit("ResolutionVoted", "chair", null, new JsonObject { ["resolutionNo"] = "R-B1", ["approve"] = true });
        Assert.Equal(1m, await _f.ScalarD("SELECT CASE WHEN passed THEN 1 ELSE 0 END FROM proj.resolutions WHERE resolution_no='R-B1'"));
        // 监事列席质询留痕
        await _f.Submit("ResolutionComment", "sup", null, new JsonObject { ["resolutionNo"] = "R-B1", ["comment"] = "请补充资金用途说明", ["role"] = "Supervisor" });
        Assert.Equal(1m, await _f.ScalarD("SELECT jsonb_array_length(comments) FROM proj.resolutions WHERE resolution_no='R-B1'"));
        // 股东会议案：仅监事身份不能表决；弃权不计赞成
        await _f.Submit("ResolutionProposed", "op", null, new JsonObject
        {
            ["resolutionNo"] = "R-S1", ["title"] = "股东会事项", ["kind"] = "General", ["body"] = "Shareholders", ["params"] = new JsonObject()
        }, Fixture.Ev("议案"));
        var ex2 = await _f.SubmitFails("ResolutionVoted", "sup", null, new JsonObject { ["resolutionNo"] = "R-S1", ["approve"] = true });
        Assert.Equal("RoleDenied", ex2.Kind);
        await _f.Submit("ResolutionVoted", "alice", null, new JsonObject { ["resolutionNo"] = "R-S1", ["partyId"] = "alice", ["abstain"] = true });
        Assert.Equal(0m, await _f.ScalarD("SELECT CASE WHEN passed THEN 1 ELSE 0 END FROM proj.resolutions WHERE resolution_no='R-S1'"));
        await _f.Submit("ResolutionVoted", "bob", null, new JsonObject { ["resolutionNo"] = "R-S1", ["partyId"] = "bob", ["approve"] = true });
        Assert.Equal(0m, await _f.ScalarD("SELECT CASE WHEN passed THEN 1 ELSE 0 END FROM proj.resolutions WHERE resolution_no='R-S1'")); // 40% < 50%
        // 冒名他人股东身份拒绝
        var ex3 = await _f.SubmitFails("ResolutionVoted", "bob", null, new JsonObject { ["resolutionNo"] = "R-S1", ["partyId"] = "alice", ["approve"] = true });
        Assert.Equal("RoleDenied", ex3.Kind);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 重置邀请_本人自设_旧会话失效()
    {
        await _f.Found();
        await using (var conn = _f.Db.App())
            await conn.Exec("INSERT INTO proj.sessions(token,user_id,created_at) VALUES('tk-old','alice',@now)", ("now", DateTime.UtcNow));
        await _f.Submit("ResetInvited", "op", null, new JsonObject { ["userId"] = "alice", ["kind"] = "reset_login", ["token"] = "reset-token-1" });
        await _f.Submit("LoginPasswordReset", "alice", null, new JsonObject
        {
            ["token"] = "reset-token-1", ["userId"] = "alice", ["pwdHash"] = Crypto.HashPassword("N#123456")
        });
        Assert.True(Crypto.VerifyPassword("N#123456", Pg.S((await _f.Rows("SELECT pwd_hash FROM proj.accounts WHERE user_id='alice'"))[0]["pwd_hash"])));
        Assert.Equal(0m, await _f.ScalarD("SELECT COUNT(*) FROM proj.sessions WHERE user_id='alice'"));
        // 操作员不能发起他人凭据自服务事件
        var ex = await _f.SubmitFails("LoginPasswordReset", "op", null, new JsonObject { ["token"] = "reset-token-1", ["userId"] = "alice", ["pwdHash"] = Crypto.HashPassword("E#123456") });
        Assert.Equal("RoleDenied", ex.Kind);
    }
}