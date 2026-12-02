// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
namespace EquiLedger.Storage;

/// <summary>设立状态查询。冷静期/密码重置/账号恢复/操作员更换/紧急接管一律不清库：企业数据永久保留，变更只走事件。</summary>
public static class Maintenance
{
    public static async Task<DateTimeOffset?> FoundedAt(Db db)
    {
        await using var conn = db.App();
        var v = await conn.Scalar("SELECT occurred_at FROM events.event_log WHERE event_type='CompanyFounded' ORDER BY seq LIMIT 1");
        return v is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : null;
    }

    public static bool WithinGraceWindow(DateTimeOffset? foundedAt) =>
        foundedAt != null && DateTimeOffset.UtcNow - foundedAt.Value <= TimeSpan.FromDays(30);
}

/// <summary>设立态缓存：设立后 /wizard.js 永久 404，向导代码不下发、不可被开发者工具分析。</summary>
public static class SetupState
{
    public static volatile bool Founded;
}