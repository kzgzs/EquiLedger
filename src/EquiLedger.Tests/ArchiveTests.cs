// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Engine;
using EquiLedger.Governance;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>1.6.0 人员档案：全员自动建档、本人自维护、雇佣敏感字段线上决议、离职保留、模板决议启用、接管继任者相片档案。</summary>
public class ArchiveTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    private async Task<string> PassRes(string no, string kind = "General")
    {
        await _f.Submit("ResolutionProposed", "op", null, new JsonObject
        {
            ["resolutionNo"] = no, ["title"] = "档案/模板事项", ["kind"] = kind, ["body"] = "Shareholders", ["params"] = new JsonObject()
        }, Fixture.Ev("议案材料"));
        await _f.Submit("ResolutionVoted", "alice", null, new JsonObject { ["resolutionNo"] = no, ["partyId"] = "alice", ["approve"] = true, ["signatureHash"] = "sig-alice" });
        await _f.Submit("ResolutionVoted", "bob", null, new JsonObject { ["resolutionNo"] = no, ["partyId"] = "bob", ["approve"] = true });
        Assert.Equal(1m, await _f.ScalarD("SELECT CASE WHEN passed THEN 1 ELSE 0 END FROM proj.resolutions WHERE resolution_no='" + no + "'"));
        return no;
    }

    [Fact]
    public async Task 设立自动全员建档()
    {
        await _f.Found();
        Assert.Equal(5m, await _f.ScalarD("SELECT COUNT(*) FROM proj.archives"));
        Assert.Equal("管理层", (string)(await _f.Rows("SELECT department FROM proj.archives WHERE user_id='op'"))[0]["department"]!);
        Assert.Equal("Operator", (string)(await _f.Rows("SELECT position FROM proj.archives WHERE user_id='op'"))[0]["position"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 联系方式本人自维护_他人拒绝()
    {
        await _f.Found();
        await _f.Submit("ArchiveContactUpdated", "alice", null, new JsonObject
        {
            ["userId"] = "alice", ["fields"] = new JsonObject { ["phone"] = "13800000001", ["strengths"] = "股权设计" }
        });
        Assert.Equal("13800000001", (string)(await _f.Rows("SELECT phone FROM proj.archives WHERE user_id='alice'"))[0]["phone"]!);
        var ex = await _f.SubmitFails("ArchiveContactUpdated", "alice", null, new JsonObject
        {
            ["userId"] = "bob", ["fields"] = new JsonObject { ["phone"] = "13900000002" }
        });
        Assert.Equal("RoleDenied", ex.Kind);
        await _f.Submit("ArchiveContactUpdated", "op", null, new JsonObject
        {
            ["archiveId"] = (string)(await _f.Rows("SELECT archive_id FROM proj.archives WHERE user_id='bob'"))[0]["archive_id"]!,
            ["fields"] = new JsonObject { ["phone"] = "13900000002" }
        });
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 实名相片本人须操作密码二次认证()
    {
        await _f.Found();
        var ex = await _f.SubmitFails("ArchiveIdentityUpdated", "alice", null, new JsonObject
        {
            ["userId"] = "alice", ["photoHash"] = "photo-h"
        }, Fixture.Ev("本人近照"), opVerified: false);
        Assert.Equal("OpSecretRequired", ex.Kind);
        await _f.Submit("ArchiveIdentityUpdated", "alice", null, new JsonObject
        {
            ["userId"] = "alice", ["photoHash"] = "photo-h", ["idFrontHash"] = "idf-h", ["idBackHash"] = "idb-h"
        }, Fixture.Ev("本人近照+身份证前后照"));
        Assert.Equal("photo-h", (string)(await _f.Rows("SELECT photo_hash FROM proj.archives WHERE user_id='alice'"))[0]["photo_hash"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 雇佣敏感字段须线上决议_离职保留两年()
    {
        await _f.Found();
        var aid = (string)(await _f.Rows("SELECT archive_id FROM proj.archives WHERE user_id='alice'"))[0]["archive_id"]!;
        var ex = await _f.SubmitFails("ArchiveEmploymentUpdated", "op", null, new JsonObject
        {
            ["archiveId"] = aid, ["department"] = "销售部", ["position"] = "销售总监"
        }, Fixture.Ev("岗位调整材料"));
        Assert.Equal("NoResolution", ex.Kind);
        var no = await PassRes("RES-AR-1", "HR");
        await _f.Submit("ArchiveEmploymentUpdated", "op", no, new JsonObject
        {
            ["archiveId"] = aid, ["department"] = "销售部", ["position"] = "销售总监", ["positionDesc"] = "负责销售团队与绩效"
        }, Fixture.Ev("岗位调整决议执行材料"));
        Assert.Equal("销售部", (string)(await _f.Rows("SELECT department FROM proj.archives WHERE archive_id='" + aid + "'"))[0]["department"]!);
        var no2 = await PassRes("RES-AR-2", "HR");
        await _f.Submit("ArchiveEmploymentUpdated", "op", no2, new JsonObject
        {
            ["archiveId"] = aid, ["leaveDate"] = "2026-12-01"
        }, Fixture.Ev("离职决议"));
        var row = (await _f.Rows("SELECT status,retained_until FROM proj.archives WHERE archive_id='" + aid + "'"))[0];
        Assert.Equal("Archived", (string)row["status"]!);
        Assert.Equal("2028-12-01", ((DateTime)row["retained_until"]!).ToString("yyyy-MM-dd"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 事件表格模板_决议通过方可启用()
    {
        await _f.Found();
        var e = await _f.Submit("FormTemplateSubmitted", "op", null, new JsonObject
        {
            ["name"] = "采购验收单", ["eventType"] = "PurchaseInspected",
            ["fields"] = new JsonArray(new JsonObject { ["key"] = "batchNo", ["label"] = "批次号", ["type"] = "str" })
        }, Fixture.Ev("模板设计稿"));
        var tid = "FT" + e.EventId.ToString("N")[..10];
        var rno = "RES-FT-" + e.EventId.ToString("N")[..10];
        Assert.Equal("Pending", (string)(await _f.Rows("SELECT status FROM proj.form_templates WHERE template_id='" + tid + "'"))[0]["status"]!);
        var ex = await _f.SubmitFails("FormTemplateReviewed", "op", rno, new JsonObject { ["templateId"] = tid, ["name"] = "采购验收单", ["eventType"] = "PurchaseInspected", ["approve"] = true }, Fixture.Ev("执行依据"));
        Assert.Equal("ResolutionNotPassed", ex.Kind);
        await _f.Submit("ResolutionVoted", "alice", null, new JsonObject { ["resolutionNo"] = rno, ["partyId"] = "alice", ["approve"] = true, ["signatureHash"] = "sig-a" });
        await _f.Submit("ResolutionVoted", "bob", null, new JsonObject { ["resolutionNo"] = rno, ["partyId"] = "bob", ["approve"] = true });
        await _f.Submit("FormTemplateReviewed", "op", rno, new JsonObject { ["templateId"] = tid, ["name"] = "采购验收单", ["eventType"] = "PurchaseInspected", ["approve"] = true }, Fixture.Ev("决议执行依据"));
        Assert.Equal("Active", (string)(await _f.Rows("SELECT status FROM proj.form_templates WHERE template_id='" + tid + "'"))[0]["status"]!);
        // 手写签名哈希入链留痕
        var votes = (string)(await _f.Rows("SELECT votes::text FROM proj.resolutions WHERE resolution_no='" + rno + "'"))[0]["votes"]!;
        Assert.Contains("sig-a", votes);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 紧急接管继任者自动建档含相片哈希()
    {
        await _f.FoundSolo("一人有限责任公司", new JsonObject { ["name"] = "操紧急", ["phone"] = "13800000000", ["canInitiate"] = true });
        var e = await _f.Submit("EmergencyRequested", "system", null, new JsonObject
        {
            ["contactName"] = "操紧急", ["contactPhone"] = "13800000000", ["applicantName"] = "操紧急",
            ["reason"] = "操作员去世",
            ["successor"] = new JsonObject
            {
                ["username"] = "heir9", ["realName"] = "继任者", ["idNumber"] = "110101199001011234",
                ["photoHash"] = "ph9", ["idFrontHash"] = "idf9", ["idBackHash"] = "idb9"
            }
        }, Fixture.Ev("死亡证明+继承公证"));
        var cid = "EM" + e.EventId.ToString("N")[..10];
        await _f.Submit("EmergencyReviewed", "sup", null, new JsonObject
        {
            ["caseId"] = cid, ["approve"] = true,
            ["legalRefs"] = new JsonArray(new JsonObject { ["name"] = "继承公证书", ["hash"] = "lg9" })
        }, Fixture.Ev("法律核验材料"));
        await _f.ActivatePending();
        await _f.Submit("EmergencyCompleted", "heir9", null, new JsonObject { ["caseId"] = cid });
        var ar = (await _f.Rows("SELECT photo_hash,id_front_hash,position FROM proj.archives WHERE user_id='heir9'"))[0];
        Assert.Equal("ph9", (string)ar["photo_hash"]!);
        Assert.Equal("idf9", (string)ar["id_front_hash"]!);
        Assert.Equal("Operator", (string)ar["position"]!);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}