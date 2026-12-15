// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
namespace EquiLedger.Engine;

/// <summary>
/// 合规日历引擎（2.3.5）：时间驱动的法定申报/备案/期限事项，纯函数生成（确定性，可重放）。
/// 运行事件 ComplianceCalendarRun 将到期事项写入待办（幂等 idSuffix）并推送工作群。
/// </summary>
public static class ComplianceCalendar
{
    public record CompanySnapshot(string Type, string VatType, DateOnly? Established, DateOnly? ContributionDeadline, string BeneficialOwnerStatus, DateOnly? DormantUntil);
    public record Item(string Kind, string Title, DateOnly Due, string Basis, string Level);

    public static readonly DateOnly ContributionTransitionDeadline = new(2027, 6, 30);
    public static readonly DateOnly PolicyCliff = new(2027, 12, 31);

    public static List<Item> Items(DateOnly at, CompanySnapshot co)
    {
        var items = new List<Item>();
        var y = at.Year;
        var prev = y - 1;
        bool isCompany = co.Type is "有限责任公司" or "一人有限责任公司" or "股份有限公司" or "外商投资企业";
        bool isBizIncome = co.Type is "个人独资企业" or "合伙企业" or "个体工商户";

        // 每月申报期：上月增值税/附加/个税扣缴，本月15日前（节假日顺延以税务机关公告为准）
        var filingDue = new DateOnly(y, at.Month, 15);
        var prevPeriod = at.AddMonths(-1).ToString("yyyy-MM");
        items.Add(new("MonthlyFiling", $"{prevPeriod} 期增值税/附加税费/个税扣缴申报（{filingDue:MM-dd} 前，节假日顺延）", filingDue, "税收征管法第二十五条", at.Day > 15 ? "Overdue" : "Normal"));

        // 1月：上年无法划分进项全年汇总清算（一般纳税人）
        if (at.Month == 1 && co.VatType == "General")
            items.Add(new("InputApportionSettle", $"{prev} 年度无法划分进项税额全年汇总清算（1月申报期办理）", new DateOnly(y, 1, 15), "增值税法实施条例第二十三条", "Normal"));

        // 工商年报：每年1月1日–6月30日（歇业期间也须报送）
        if (at.Month <= 6)
            items.Add(new("AnnualReport", $"{prev} 年度工商年报（国家企业信用信息公示系统，6月30日前；歇业期间也须报送）", new DateOnly(y, 6, 30), "企业信息公示暂行条例第八条", at.Month >= 5 ? "Soon" : "Normal"));

        // 经营所得汇算：次年3月31日前
        if (isBizIncome && at.Month <= 3)
            items.Add(new("BizIncomeSettle", $"{prev} 年度经营所得个税汇算清缴（3月31日前）", new DateOnly(y, 3, 31), "个人所得税法第十二条", "Normal"));

        // 综合所得汇算：3月1日–6月30日（单位可集中代办）
        if (at.Month is >= 3 and <= 6)
            items.Add(new("IitAnnualSettle", $"{prev} 年度综合所得个税汇算（3月1日–6月30日，可单位集中代办提醒员工）", new DateOnly(y, 6, 30), "个人所得税法第十一条", "Normal"));

        // 企业所得税汇算：5月31日前
        if (isCompany && at.Month <= 5)
            items.Add(new("CitAnnualSettle", $"{prev} 年度企业所得税汇算清缴（5月31日前，纳税调整见推导单）", new DateOnly(y, 5, 31), "企业所得税法第五十四条", at.Month >= 4 ? "Soon" : "Normal"));

        // 社保基数年度申报（多地7月，以当地人社公告为准）
        if (at.Month == 7)
            items.Add(new("SiBaseAdjust", "社保缴费基数年度申报（多地7月调整，以当地人社/税务公告为准；基数上下限=社平工资60%–300%）", new DateOnly(y, 7, 31), "国办发〔2019〕13号及各地规定", "Normal"));

        // 残保金：按比例就业年审3–10月，申报缴纳多地9月
        if (at.Month is >= 3 and <= 10)
            items.Add(new("DisabilityFund", "残疾人按比例就业年审（3月1日–10月31日，当地残联）；残保金申报缴纳以当地公告为准（≤30人企业免征至2027底）", new DateOnly(y, 10, 31), "财政部公告2023年第8号；残疾人就业条例", "Normal"));

        // 出资期限（新公司法5年＋存量过渡期2027-06-30）
        if (co.ContributionDeadline is DateOnly dl)
        {
            var days = dl.DayNumber - at.DayNumber;
            if (days <= 90)
                items.Add(new("ContributionDeadline", $"认缴出资期限 {dl:yyyy-MM-dd} 临近（剩 {Math.Max(0, days)} 天）：督促股东实缴或依法减资/修改章程", dl, "公司法第四十七条、第二百二十八条", days <= 30 ? "Urgent" : "Soon"));
        }
        if (co.Established is DateOnly est && est < new DateOnly(2024, 7, 1) && isCompany && at <= ContributionTransitionDeadline)
        {
            var days = ContributionTransitionDeadline.DayNumber - at.DayNumber;
            if (days <= 365)
                items.Add(new("ContributionTransition", $"存量公司出资期限调整过渡期 {ContributionTransitionDeadline:yyyy-MM-dd}（剩 {days} 天）：剩余期限超5年的须调整至5年内并记载章程；股份公司发起人须全额缴纳", ContributionTransitionDeadline, "国务院令第784号第二条；市场监管总局令第95号", days <= 90 ? "Urgent" : "Soon"));
        }

        // 受益所有人备案（存量截止2025-11-01已过；新设30日内）
        if (co.BeneficialOwnerStatus is "Unknown" or "" && co.Type is not "个体工商户")
            items.Add(new("BeneficialOwner", "受益所有人信息备案核查：存量主体备案截止2025-11-01已过，未备案请立即补办；注册资本≤1000万且股东全为自然人且无外部实际控制可承诺免报", at.AddDays(30), "人民银行 市场监管总局令〔2024〕第3号", "Urgent"));

        // 政策悬崖与立法观察
        var cliffDays = PolicyCliff.DayNumber - at.DayNumber;
        if (cliffDays is > 0 and <= 365)
            items.Add(new("PolicyCliff", $"2027-12-31 政策悬崖（剩 {cliffDays} 天）：小规模1%/起征点、小微5%、六税两费减半、个体户减半、奖金单独计税、≤500万一次性扣除等到期，关注延续公告", PolicyCliff, "财政部 税务总局公告2026年第10号、2023年第12/30/37号", "Soon"));
        items.Add(new("LocalSurchargeWatch", "立法观察：地方附加税法（征求意见稿2026-08）拟将城建税+教育附加+地方教育附加合并为地方附加税（11%–13%幅度税率），通过后本系统政策管道更新", new DateOnly(y, 12, 31), "地方附加税法征求意见稿（2026-08-28）", "Watch"));

        // 歇业到期
        if (co.DormantUntil is DateOnly du && du.DayNumber - at.DayNumber <= 60)
            items.Add(new("DormancyExpiry", $"歇业期限 {du:yyyy-MM-dd} 临近：歇业最长3年，届满前恢复经营或办理注销；歇业期间仍须年报", du, "市场主体登记管理条例第三十条", "Soon"));

        return items;
    }
}