// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;

namespace EquiLedger.Engine;

/// <summary>经营业务通用台账：37 菜单中新增领域与现有菜单补充内容统一落事件链（可验真、可追溯、可关联）。</summary>
public static partial class Projection
{
    private static async Task BizRecorded(ApplyCtx c)
    {
        var id = string.IsNullOrEmpty(c.Ps("bizId")) ? $"BIZ-{c.Eid}" : c.Ps("bizId");
        object due = DBNull.Value;
        if (DateTime.TryParse(c.Ps("dueAt"), out var d)) due = d.Date;
        await c.ExecJ(@"INSERT INTO proj.biz_records(record_id,kind,ref_id,title,data,links,owner,priority,due_at,amount,note,status,source_event_id,at)
            VALUES(@i,@k,@r,@t,@d,@l,@o,@p,@du,@a,@n,@s,@e,@now)
            ON CONFLICT (record_id) DO UPDATE SET title=@t,data=@d,links=@l,owner=@o,priority=@p,due_at=@du,amount=@a,note=@n,source_event_id=@e,at=@now",
            new[] { ("d", c.P["data"] ?? new JsonObject()), ("l", c.P["links"] ?? new JsonArray()) },
            ("i", id), ("k", c.Ps("kind")), ("r", c.Ps("refId")), ("t", c.Ps("title")),
            ("o", c.Ps("owner")), ("p", string.IsNullOrEmpty(c.Ps("priority")) ? "中" : c.Ps("priority")),
            ("du", due), ("a", c.Pd("amount")), ("n", c.Ps("note")),
            ("s", string.IsNullOrEmpty(c.Ps("status")) ? "待处理" : c.Ps("status")),
            ("e", c.Evt.EventId), ("now", DateTime.UtcNow));
        c.Impacts.Add($"biz:{id}");
    }

    private static async Task BizStatusChanged(ApplyCtx c)
    {
        await c.Exec("UPDATE proj.biz_records SET status=@s, note=CASE WHEN @n='' THEN note ELSE note || ' | ' || @n END WHERE record_id=@i",
            ("s", c.Ps("status")), ("n", c.Ps("note")), ("i", c.Ps("recordId")));
        c.Impacts.Add($"biz-status:{c.Ps("recordId")}");
    }
}