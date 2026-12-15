// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
namespace EquiLedger.Engine;

/// <summary>
/// 人力政策引擎（2.3.5）：渐进式延迟退休推算（2025-01-01 起实施）与养老保险最低缴费年限。
/// 男职工 60→63（每4个月延1个月）；女工人 50→55（每2个月延1个月）；女干部 55→58（每4个月延1个月）。
/// 弹性提前≤3年且不低于原法定年龄；弹性延迟≤3年须与单位协商一致。
/// 依据：全国人大常委会关于实施渐进式延迟法定退休年龄的决定（2024-09-13）及附表。
/// </summary>
public static class HrPolicy
{
    public record RetirementPlan(string Category, int OriginalAge, int DelayMonths, DateOnly RetirementDate, int MinContributionYears, string Note);

    /// <summary>gender: Male/Female；femaleCadre: 女干部（原55岁）否则女工人（原50岁）。</summary>
    public static RetirementPlan Estimate(DateOnly birth, string gender, bool femaleCadre = false)
    {
        int startYear, originalAge, stepMonths, maxDelay;
        string category;
        if (gender == "Male") { startYear = 1965; originalAge = 60; stepMonths = 4; maxDelay = 36; category = "男职工"; }
        else if (femaleCadre) { startYear = 1970; originalAge = 55; stepMonths = 4; maxDelay = 36; category = "女干部（原55岁）"; }
        else { startYear = 1975; originalAge = 50; stepMonths = 2; maxDelay = 60; category = "女工人（原50岁）"; }

        var idx = (birth.Year - startYear) * 12 + (birth.Month - 1);
        var delay = idx < 0 ? 0 : Math.Min(maxDelay, idx / stepMonths + 1);
        var retireDate = birth.AddYears(originalAge).AddMonths(delay);
        var minYears = MinContributionYears(retireDate.Year);
        var note = delay == 0
            ? $"按原法定退休年龄 {originalAge} 岁执行"
            : $"延迟 {delay} 个月，{originalAge} 岁+{delay} 个月退休（{retireDate:yyyy-MM}）；可弹性提前≤3年（不低于原年龄 {originalAge} 岁）或经协商弹性延迟≤3年";
        return new RetirementPlan(category, originalAge, delay, retireDate, minYears, note);
    }

    /// <summary>最低缴费年限：2029年底前退休15年；2030起每年提高6个月，至2039年20年。</summary>
    public static int MinContributionYears(int retirementYear)
    {
        if (retirementYear <= 2029) return 15;
        var extraMonths = Math.Min(60, (retirementYear - 2029) * 6);
        return 15 + extraMonths / 12; // 年内不足整年部分按整年口径提示（15.5年等以月数表述见下）
    }

    public static string MinContributionText(int retirementYear)
    {
        if (retirementYear <= 2029) return "15年";
        var extraMonths = Math.Min(60, (retirementYear - 2029) * 6);
        var years = 15 + extraMonths / 12;
        var months = extraMonths % 12;
        return months == 0 ? $"{years}年" : $"{years}年{months}个月";
    }

    /// <summary>社保缴费基数上下限校验：基数须在当地全口径社平工资 60%–300% 之间（国办发〔2019〕13号口径）。</summary>
    public static (decimal clamped, string flag) CheckBase(decimal declaredBase, decimal baseMin, decimal baseMax)
    {
        if (declaredBase < baseMin) return (baseMin, $"申报基数 {declaredBase} 低于下限 {baseMin}，须按下限核定");
        if (declaredBase > baseMax) return (baseMax, $"申报基数 {declaredBase} 高于上限 {baseMax}，按上限封顶");
        return (declaredBase, "");
    }
}