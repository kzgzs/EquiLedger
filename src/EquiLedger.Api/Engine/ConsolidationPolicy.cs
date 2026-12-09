// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;

namespace EquiLedger.Engine;

/// <summary>2.2.3 集团合并报表工作底稿：简单加总 − 操作员确认的抵消分录。纯函数、可重算、不自动猜测抵消金额。</summary>
public static class ConsolidationPolicy
{
    /// <summary>抵消分录种类与对合并数的影响（界面明示口径）。</summary>
    public static readonly (string kind, string cn, string effect)[] Kinds =
    {
        ("InternalReceivable", "内部应收", "资产−"),
        ("InternalPayable", "内部应付", "负债−"),
        ("InternalRevenue", "内部收入", "利润−"),
        ("InternalCost", "内部成本", "利润＋"),
        ("UnrealizedProfit", "存货未实现利润", "资产−、利润−"),
        ("InternalInvestment", "内部长期投资", "资产−"),
        ("InternalEquity", "内部权益", "权益−")
    };

    public static bool ValidKind(string kind) => Kinds.Any(k => k.kind == kind);

    public static JsonObject Apply(decimal assets, decimal liabilities, decimal equity, decimal profit, IEnumerable<(string kind, decimal amount)> entries)
    {
        var byKind = new Dictionary<string, decimal>();
        foreach (var (k, a) in entries)
        {
            byKind[k] = byKind.GetValueOrDefault(k) + a;
            switch (k)
            {
                case "InternalReceivable": assets -= a; break;
                case "InternalPayable": liabilities -= a; break;
                case "InternalRevenue": profit -= a; break;
                case "InternalCost": profit += a; break;
                case "UnrealizedProfit": assets -= a; profit -= a; break;
                case "InternalInvestment": assets -= a; break;
                case "InternalEquity": equity -= a; break;
            }
        }
        var elim = new JsonObject();
        foreach (var kv in byKind) elim[kv.Key] = kv.Value;
        return new JsonObject
        {
            ["assets"] = assets, ["liabilities"] = liabilities, ["equity"] = equity, ["netProfit"] = profit,
            ["eliminated"] = elim
        };
    }
}