// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Governance;
using EquiLedger.Storage;

namespace EquiLedger.Engine;

/// <summary>1.6.0 人员档案体系：全员建档（账号持有人+员工）、本人自维护联系方式、
/// 实名/相片二次认证、雇佣敏感字段须线上决议、离职档案保留2年；事件表格模板须决议通过方可启用。</summary>
public static partial class Projection
{
    private static string RoleCn(string r) => r switch
    {
        "Operator" => "授权操作员", "Chairman" => "董事长", "Director" => "董事",
        "Shareholder" => "股东", "Supervisor" => "监事", "Admin" => "IT管理员",
        "FormerOperator" => "原操作员", _ => "员工"
    };

    /// <summary>自动建档（设立/入职/紧急接管就任时调用；幂等）。</summary>
    internal static async Task EnsureArchive(ApplyCtx c, string subjectType, string? userId, string? employeeId,
        string name, string position, string department, string hireDate, string? idNumber = null, JsonObject? photos = null)
    {
        var aid = "AR" + c.Evt.EventId.ToString("N")[..10] + (userId ?? employeeId ?? "");
        await c.Exec(@"INSERT INTO proj.archives(archive_id,subject_type,user_id,employee_id,name,emp_no,position,position_desc,department,hire_date,id_number,photo_hash,id_front_hash,id_back_hash,created_at,source_event_id)
            VALUES(@a,@st,@u,@emp,@n,@no,@pos,@pd,@dep,@h,@id,@ph,@idf,@idb,@at,@e) ON CONFLICT DO NOTHING",
            ("a", aid), ("st", subjectType), ("u", (object?)userId ?? DBNull.Value), ("emp", (object?)employeeId ?? DBNull.Value),
            ("n", name), ("no", "E" + c.Evt.EventId.ToString("N")[..8]), ("pos", position), ("pd", RoleCn(position) + "（岗位职责见组织权限配置）"),
            ("dep", department), ("h", DateOnly.Parse(hireDate)), ("id", (object?)idNumber ?? DBNull.Value),
            ("ph", (object?)photos?["photoHash"]?.GetValue<string>() ?? DBNull.Value),
            ("idf", (object?)photos?["idFrontHash"]?.GetValue<string>() ?? DBNull.Value),
            ("idb", (object?)photos?["idBackHash"]?.GetValue<string>() ?? DBNull.Value),
            ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
    }

    private static async Task ArchiveCreated(ApplyCtx c)
    {
        var sub = (JsonObject)(c.P["subject"] ?? new JsonObject());
        var st = sub["type"]?.GetValue<string>() ?? "Employee";
        var uid = sub["userId"]?.GetValue<string>();
        var eid = sub["employeeId"]?.GetValue<string>();
        var aid = "AR" + c.Evt.EventId.ToString("N")[..10];
        var hire = c.Ps("hireDate");
        await c.Exec(@"INSERT INTO proj.archives(archive_id,subject_type,user_id,employee_id,name,emp_no,gender,photo_hash,id_front_hash,id_back_hash,id_number,
            home_address,phone,email,dingtalk,wechat,alipay,strengths,department,position,position_desc,hire_date,social_account,bank_account,extra,created_at,source_event_id)
            VALUES(@a,@st,@u,@emp,@n,@no,@g,@ph,@idf,@idb,@id,@ha,@p,@em,@dt,@wx,@ali,@str,@dep,@pos,@pd,@h,@sa,@ba,@ex::jsonb,@at,@e) ON CONFLICT DO NOTHING",
            ("a", aid), ("st", st), ("u", (object?)uid ?? DBNull.Value), ("emp", (object?)eid ?? DBNull.Value),
            ("n", c.Ps("name")), ("no", c.Ps("empNo")), ("g", c.Ps("gender")),
            ("ph", c.Ps("photoHash")), ("idf", c.Ps("idFrontHash")), ("idb", c.Ps("idBackHash")), ("id", c.Ps("idNumber")),
            ("ha", c.Ps("homeAddress")), ("p", c.Ps("phone")), ("em", c.Ps("email")), ("dt", c.Ps("dingtalk")),
            ("wx", c.Ps("wechat")), ("ali", c.Ps("alipay")), ("str", c.Ps("strengths")),
            ("dep", c.Ps("department")), ("pos", c.Ps("position")), ("pd", c.Ps("positionDesc")),
            ("h", (object)(string.IsNullOrEmpty(hire) ? DBNull.Value : DateOnly.Parse(hire))),
            ("sa", c.Ps("socialAccount")), ("ba", c.Ps("bankAccount")),
            ("ex", (c.P["extra"] ?? new JsonObject()).ToJsonString()),
            ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        await c.Todo("Archive", $"人员档案建档 {aid}：{c.Ps("name")}（表格照片+证件哈希入链，OCR 引擎预留、当前对照录入）", new JsonObject { ["archiveId"] = aid });
        c.Impact($"人员档案建档 {aid}：{c.Ps("name")}（{st}）；相片/身份证前后照哈希入链；雇佣敏感字段后续变更须线上决议");
    }

    private static async Task<string> ArchiveTarget(ApplyCtx c)
    {
        var aid = c.Ps("archiveId");
        if (aid != "") return aid;
        var uid = c.Ps("userId");
        var rows = await c.Rows("SELECT archive_id FROM proj.archives WHERE user_id=@u", ("u", uid));
        if (rows.Count == 0) throw new GuardException("NotFound", "本人档案不存在：请先由操作员建档");
        return Pg.S(rows[0]["archive_id"]);
    }

    private static async Task ArchiveContactUpdated(ApplyCtx c)
    {
        var aid = await ArchiveTarget(c);
        var f = (JsonObject)(c.P["fields"] ?? new JsonObject());
        string? V(string k) => f[k]?.GetValue<string>();
        await c.Exec(@"UPDATE proj.archives SET home_address=COALESCE(@ha,home_address), phone=COALESCE(@p,phone), email=COALESCE(@em,email),
            dingtalk=COALESCE(@dt,dingtalk), wechat=COALESCE(@wx,wechat), alipay=COALESCE(@ali,alipay), strengths=COALESCE(@str,strengths) WHERE archive_id=@a",
            ("ha", (object?)V("homeAddress") ?? DBNull.Value), ("p", (object?)V("phone") ?? DBNull.Value), ("em", (object?)V("email") ?? DBNull.Value),
            ("dt", (object?)V("dingtalk") ?? DBNull.Value), ("wx", (object?)V("wechat") ?? DBNull.Value), ("ali", (object?)V("alipay") ?? DBNull.Value),
            ("str", (object?)V("strengths") ?? DBNull.Value), ("a", aid));
        c.Impact($"档案联系方式/特长自维护 {aid}（本人或操作员；不含雇佣与股权敏感字段）");
    }

    private static async Task ArchiveIdentityUpdated(ApplyCtx c)
    {
        var aid = await ArchiveTarget(c);
        await c.Exec(@"UPDATE proj.archives SET photo_hash=COALESCE(@ph,photo_hash), id_front_hash=COALESCE(@idf,id_front_hash),
            id_back_hash=COALESCE(@idb,id_back_hash), gender=COALESCE(@g,gender) WHERE archive_id=@a",
            ("ph", (object?)c.P["photoHash"]?.GetValue<string>() ?? DBNull.Value),
            ("idf", (object?)c.P["idFrontHash"]?.GetValue<string>() ?? DBNull.Value),
            ("idb", (object?)c.P["idBackHash"]?.GetValue<string>() ?? DBNull.Value),
            ("g", (object?)c.P["gender"]?.GetValue<string>() ?? DBNull.Value), ("a", aid));
        c.Impact($"档案实名相片更新 {aid}：工作证式本人相片+身份证前后照（禁止AI/美颜处理照；本人二次认证或操作员凭决议）");
    }

    private static async Task ArchiveEmploymentUpdated(ApplyCtx c)
    {
        var aid = c.Ps("archiveId");
        var leave = c.Ps("leaveDate");
        var hire = c.Ps("hireDate");
        await c.Exec(@"UPDATE proj.archives SET department=COALESCE(@dep,department), position=COALESCE(@pos,position), position_desc=COALESCE(@pd,position_desc),
            emp_no=COALESCE(@no,emp_no), hire_date=COALESCE(@h,hire_date), leave_date=COALESCE(@l,leave_date),
            social_account=COALESCE(@sa,social_account), bank_account=COALESCE(@ba,bank_account) WHERE archive_id=@a",
            ("dep", (object?)c.P["department"]?.GetValue<string>() ?? DBNull.Value),
            ("pos", (object?)c.P["position"]?.GetValue<string>() ?? DBNull.Value),
            ("pd", (object?)c.P["positionDesc"]?.GetValue<string>() ?? DBNull.Value),
            ("no", (object?)c.P["empNo"]?.GetValue<string>() ?? DBNull.Value),
            ("sa", (object?)c.P["socialAccount"]?.GetValue<string>() ?? DBNull.Value),
            ("ba", (object?)c.P["bankAccount"]?.GetValue<string>() ?? DBNull.Value),
            ("h", (object)(string.IsNullOrEmpty(hire) ? DBNull.Value : DateOnly.Parse(hire))),
            ("l", (object)(string.IsNullOrEmpty(leave) ? DBNull.Value : DateOnly.Parse(leave))), ("a", aid));
        if (!string.IsNullOrEmpty(leave))
        {
            // 离职档案保留2年（劳动合同法第50条：已解除/终止合同文本至少保存二年备查）
            await c.Exec("UPDATE proj.archives SET status='Archived', retained_until=@r WHERE archive_id=@a",
                ("r", DateOnly.Parse(leave).AddYears(2)), ("a", aid));
            c.Impact($"档案离职登记 {aid}：离职 {leave}，档案保留至 {DateOnly.Parse(leave).AddYears(2)}（历史记录永久归属本人，不删除）");
        }
        else c.Impact($"档案雇佣信息变更 {aid}（部门/职位/编号/入职时间）：凭线上通过决议执行");
    }

    private static async Task FormTemplateSubmitted(ApplyCtx c)
    {
        var tid = "FT" + c.Evt.EventId.ToString("N")[..10];
        var rno = "RES-FT-" + c.Evt.EventId.ToString("N")[..10];
        await c.ExecJ(@"INSERT INTO proj.form_templates(template_id,name,event_type,fields,status,resolution_no,created_at,source_event_id)
            VALUES(@t,@n,@et,@f,'Pending',@r,@at,@e) ON CONFLICT (template_id) DO NOTHING",
            new[] { ("f", c.P["fields"] ?? new JsonArray()) },
            ("t", tid), ("n", c.Ps("name")), ("et", c.Ps("eventType")), ("r", rno), ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        // 模板启用须线上决议：自动发起股东会议案，表决通过后由操作员启用
        await c.ExecJ(@"INSERT INTO proj.resolutions(resolution_no,title,kind,params,votes,passed,evidence,created_at,body,source_event_id)
            VALUES(@no,@t,'FormTemplate',@p,'[]',FALSE,@ev,@at,'Shareholders',@e)",
            new[] { ("p", new JsonObject { ["templateId"] = tid, ["name"] = c.Ps("name"), ["eventType"] = c.Ps("eventType") }), ("ev", c.Evt.Evidence) },
            ("no", rno), ("t", $"事件表格模板启用：{c.Ps("name")}（{c.Ps("eventType")}）"), ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        await c.Todo("Resolution", $"模板议案公示与表决：{c.Ps("name")}", new JsonObject { ["resolutionNo"] = rno });
        c.Impact($"事件表格模板 {tid} 由操作员设计提交，议案 {rno} 进入线上表决；通过前不得用于事件录入");
    }

    private static async Task FormTemplateReviewed(ApplyCtx c)
    {
        var tid = c.Ps("templateId");
        var approve = c.Pb("approve");
        await c.Exec("UPDATE proj.form_templates SET status=@s WHERE template_id=@t", ("s", approve ? "Active" : "Rejected"), ("t", tid));
        await c.Exec("UPDATE proj.resolutions SET consumed=TRUE WHERE resolution_no=@r", ("r", c.Evt.ResolutionNo ?? ""));
        c.Impact(approve
            ? $"事件表格模板 {tid} 经线上决议通过启用：此后相关事件录入按模板字段采集并随决议入链"
            : $"事件表格模板 {tid} 决议未通过：驳回留痕，不得启用");
    }
}