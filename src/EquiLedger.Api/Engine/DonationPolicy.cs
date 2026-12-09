// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
namespace EquiLedger.Engine;

/// <summary>
/// 公益性捐赠企业所得税前扣除口径（企业所得税法第九条＋实施条例第五十一至五十三条＋财税〔2018〕15号）：
/// 经由公益性社会组织或县级以上人民政府及其部门的公益性捐赠，取得合规票据的，
/// 在年度利润总额 12% 以内准予扣除；超过部分准予结转以后三年内扣除。
/// 扣除顺序：先当年捐赠、再以前年度结转（按发生年份先后）。直接捐赠/无合规票据不得扣除。
/// </summary>
public static class DonationPolicy
{
    public record Result(decimal YtdProfit, decimal Cap, decimal EligibleThisYear, decimal Deducted, decimal Carryforward, (int Year, decimal Amount)[] Pool);

    public static bool IsDeductible(string channel, string receiptNo) => channel != "Direct" && receiptNo != "";

    /// <param name="eligible">各年度符合扣除条件的捐赠额（按捐赠发生年归集）</param>
    /// <param name="profit">各年度利润总额（当年为截至申报期间的累计会计利润）</param>
    /// <param name="year">申报所属年度</param>
    public static Result Compute(IReadOnlyDictionary<int, decimal> eligible, Func<int, decimal> profit, int year)
    {
        var pool = new List<(int year, decimal amt)>();
        decimal deduct = 0, cap = 0, elig = 0, ytd = 0;
        for (var y = year - 3; y <= year; y++)
        {
            pool.RemoveAll(e => e.year < y - 3); // 结转有效期三年
            var py = profit(y);
            var cp = Math.Round(Math.Max(0, py) * 0.12m, 2);
            var cur = eligible.TryGetValue(y, out var cv) ? cv : 0;
            var useCur = Math.Min(cur, cp);          // 先扣当年
            var rem = cp - useCur;
            var useCarry = 0m;
            for (var i = 0; i < pool.Count && rem > 0; i++) // 再扣以前年度结转（先发生先扣）
            {
                var take = Math.Min(pool[i].amt, rem);
                pool[i] = (pool[i].year, pool[i].amt - take);
                rem -= take; useCarry += take;
            }
            pool.RemoveAll(e => e.amt <= 0);
            if (cur - useCur > 0) pool.Add((y, cur - useCur)); // 当年超限额结转
            if (y == year) { deduct = useCur + useCarry; cap = cp; elig = cur; ytd = py; }
        }
        return new Result(ytd, cap, elig, deduct, pool.Sum(e => e.amt), pool.ToArray());
    }
}