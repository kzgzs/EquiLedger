// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;

namespace EquiLedger.Engine;

/// <summary>推导单一行：每一步公式、金额、规则版本与政策文号。</summary>
public record DerivationRow(string Step, string Formula, decimal Value, string RuleRef, string Policy);

public record CalcOutcome(decimal Amount, List<DerivationRow> Rows)
{
    public JsonArray RowsJson()
    {
        var arr = new JsonArray();
        foreach (var r in Rows)
            arr.Add(new JsonObject
            {
                ["step"] = r.Step, ["formula"] = r.Formula,
                ["value"] = r.Value, ["ruleRef"] = r.RuleRef, ["policy"] = r.Policy
            });
        return arr;
    }
    public JsonArray RuleRefsJson()
    {
        var arr = new JsonArray();
        foreach (var g in Rows.Select(r => r.RuleRef).Distinct()) arr.Add(g);
        return arr;
    }
}

/// <summary>税费规则库（策划书 11.3 / 11.5 快照＋2026 增值税法基线刷新，全部版本化、附政策文号）。</summary>
public static class TaxRules
{
    public const string V = "tax-pack-v2";
    public static readonly DateOnly Cliff2027 = new(2027, 12, 31);
    /// <summary>增值税法施行日：2025年底前制发的国内环节增值税优惠文件除衔接公告列举外停止执行（2026年第10号）。</summary>
    public static readonly DateOnly VatLawStart = new(2026, 1, 1);

    /// <summary>小规模增值税政策依据按日期切换（2026-01-01 起换版为增值税法＋2026年第10号衔接公告）。</summary>
    public static string VatSmallPolicy(DateOnly at) => at >= VatLawStart
        ? "增值税法第二十三条；财政部 税务总局公告2026年第10号"
        : "财政部 税务总局公告2023年第19号";

    // 工资薪金累计预扣（年度表）
    public static readonly (decimal upper, decimal rate, decimal quick)[] WageBrackets =
    {
        (36000m, 0.03m, 0m), (144000m, 0.10m, 2520m), (300000m, 0.20m, 16920m),
        (420000m, 0.25m, 31920m), (660000m, 0.30m, 52920m), (960000m, 0.35m, 85920m),
        (decimal.MaxValue, 0.45m, 181920m)
    };

    // 经营所得 5%–35% 五级超额累进（年度表）
    public static readonly (decimal upper, decimal rate, decimal quick)[] BizBrackets =
    {
        (30000m, 0.05m, 0m), (90000m, 0.10m, 1500m), (300000m, 0.20m, 10500m),
        (500000m, 0.30m, 40500m), (decimal.MaxValue, 0.35m, 65500m)
    };

    public static bool InEffect(DateOnly at, DateOnly expiry) => at <= expiry;
}

/// <summary>确定性计算引擎：decimal 定点、同输入同版本逐分不差。</summary>
public static class TaxCalc
{
    private static decimal R2(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero);

    private static (decimal rate, decimal quick) Bracket(decimal taxable, (decimal upper, decimal rate, decimal quick)[] table)
    {
        foreach (var b in table) if (taxable <= b.upper) return (b.rate, b.quick);
        var last = table[^1];
        return (last.rate, last.quick);
    }

    /// <summary>企业所得税（有限公司/股份公司）。小型微利：所得≤300万 且 从业≤300 且 资产≤5000万。</summary>
    public static CalcOutcome CorporateIncomeTax(decimal taxableIncome, int employees, decimal totalAssets, DateOnly at)
    {
        var rows = new List<DerivationRow>();
        if (taxableIncome <= 0)
            return new CalcOutcome(0m, new List<DerivationRow> { new("应税所得", "应纳税所得额 ≤ 0，不缴纳", 0m, TaxRules.V + "/CIT", "企业所得税法") });

        bool small = taxableIncome <= 3_000_000m && employees <= 300 && totalAssets <= 50_000_000m
                     && TaxRules.InEffect(at, TaxRules.Cliff2027);
        if (small)
        {
            var reduced = R2(taxableIncome * 0.25m);
            rows.Add(new("小微判定", $"所得额{taxableIncome}≤300万 且 从业{employees}≤300 且 资产{totalAssets}≤5000万 → 适用小型微利优惠", 1m, TaxRules.V + "/CIT-small", "财政部 税务总局公告2023年第12号"));
            rows.Add(new("减计所得", $"{taxableIncome} × 25% = {reduced}", reduced, TaxRules.V + "/CIT-small", "财政部 税务总局公告2023年第12号"));
            var tax = R2(reduced * 0.20m);
            rows.Add(new("应纳税额", $"{reduced} × 20% = {tax}（实际税负5%）", tax, TaxRules.V + "/CIT-small", "财政部 税务总局公告2023年第12号"));
            return new CalcOutcome(tax, rows);
        }
        var std = R2(taxableIncome * 0.25m);
        rows.Add(new("应纳税额", $"{taxableIncome} × 25% = {std}", std, TaxRules.V + "/CIT-std", "企业所得税法第四条"));
        return new CalcOutcome(std, rows);
    }

    /// <summary>增值税（小规模纳税人，按月申报口径）。月销售额≤10万免征；3%减按1%（至2027底）。</summary>
    public static CalcOutcome VatSmallScale(decimal monthlySales, DateOnly at) => VatSmallScale(monthlySales, 1, at);

    /// <summary>增值税（小规模纳税人）。months=1 按月（起征点10万）；months=3 按季（起征点30万）。
    /// 2026-01-01 起为法定起征点（增值税法第23条＋2026年第10号），未达起征点免征、达到则全额计税。</summary>
    public static CalcOutcome VatSmallScale(decimal sales, int months, DateOnly at)
    {
        if (months is not (1 or 3)) throw new InvalidOperationException("小规模申报期仅支持按月(1)或按季(3)");
        var rows = new List<DerivationRow>();
        var policy = TaxRules.VatSmallPolicy(at);
        bool inEffect = TaxRules.InEffect(at, TaxRules.Cliff2027);
        var threshold = 100_000m * months;
        var periodName = months == 3 ? "季" : "月";
        if (inEffect && sales <= threshold)
        {
            rows.Add(new("起征点判定", $"{periodName}销售额 {sales} ≤ {threshold}（起征点）→ 免征增值税", 0m, TaxRules.V + "/VAT-small", policy));
            return new CalcOutcome(0m, rows);
        }
        var rate = inEffect ? 0.01m : 0.03m;
        var net = R2(sales / (1 + rate));
        rows.Add(new("价税分离", $"{sales} ÷ (1+{rate:P0}) = {net}", net, TaxRules.V + "/VAT-small", policy));
        var tax = R2(net * rate);
        rows.Add(new("应纳税额", $"{net} × {rate:P0} = {tax}" + (inEffect ? "（3%减按1%）" : ""), tax, TaxRules.V + "/VAT-small", policy));
        return new CalcOutcome(tax, rows);
    }

    /// <summary>增值税（小规模按次/按日口径）：一日多次交易合并计算，日销售额≤1000元免征（增值税法第23条＋2026年第10号）。</summary>
    public static CalcOutcome VatSmallScaleDaily(decimal dailySales, DateOnly at)
    {
        var rows = new List<DerivationRow>();
        var policy = TaxRules.VatSmallPolicy(at);
        bool inEffect = TaxRules.InEffect(at, TaxRules.Cliff2027);
        if (inEffect && dailySales <= 1000m)
        {
            rows.Add(new("按次(日)起征点", $"当日合并销售额 {dailySales} ≤ 1000（起征点）→ 免征", 0m, TaxRules.V + "/VAT-daily", policy));
            return new CalcOutcome(0m, rows);
        }
        var rate = inEffect ? 0.01m : 0.03m;
        var net = R2(dailySales / (1 + rate));
        var tax = R2(net * rate);
        rows.Add(new("价税分离", $"{dailySales} ÷ (1+{rate:P0}) = {net}", net, TaxRules.V + "/VAT-daily", policy));
        rows.Add(new("应纳税额", $"{net} × {rate:P0} = {tax}", tax, TaxRules.V + "/VAT-daily", policy));
        return new CalcOutcome(tax, rows);
    }

    /// <summary>一般纳税人销项：含税销售额价税分离（13%/9%/6%，增值税法第8、9条）。</summary>
    public static CalcOutcome VatOutput(decimal grossSales, decimal rate)
    {
        if (rate is not (0.13m or 0.09m or 0.06m or 0m)) throw new InvalidOperationException("一般纳税人税率仅 13%/9%/6%/0%");
        var rows = new List<DerivationRow>();
        var net = R2(grossSales / (1 + rate));
        var tax = R2(net * rate);
        rows.Add(new("价税分离", $"{grossSales} ÷ (1+{rate:P0}) = {net}", net, TaxRules.V + "/VAT-general-out", "增值税法第八条、第九条"));
        rows.Add(new("销项税额", $"{net} × {rate:P0} = {tax}", tax, TaxRules.V + "/VAT-general-out", "增值税法第八条"));
        return new CalcOutcome(tax, rows);
    }

    public record VatGeneralResult(decimal Payable, decimal EndingCredit, CalcOutcome Calc);

    /// <summary>一般纳税人应纳税额 = 销项 − 进项（已勾选确认）＋ 进项转出 − 上期留抵；负数形成期末留抵结转下期。
    /// 贷款利息及直接相关费用暂不得抵扣（实施条例21条）；餐饮/居民日常/娱乐限直接用于消费不得抵扣（法22条）——由发票中心用途确认闸前置拦截。</summary>
    public static VatGeneralResult VatGeneral(decimal outputTax, decimal inputConfirmed, decimal inputTransferOut, decimal priorCredit)
    {
        var rows = new List<DerivationRow>
        {
            new("销项税额", $"本期销项 {outputTax}", outputTax, TaxRules.V + "/VAT-general", "增值税法第八条"),
            new("进项抵扣", $"已用途确认进项 {inputConfirmed}（未确认发票不得抵扣）", inputConfirmed, TaxRules.V + "/VAT-general", "增值税法第九条；税收征管法第二十一条"),
            new("进项转出", $"异常凭证/不得抵扣用途转出 {inputTransferOut}", inputTransferOut, TaxRules.V + "/VAT-general", "增值税法第二十二条；国家税务总局公告2019年第38号"),
            new("上期留抵", $"上期期末留抵 {priorCredit}", priorCredit, TaxRules.V + "/VAT-general", "增值税法第九条")
        };
        var net = outputTax - inputConfirmed + inputTransferOut - priorCredit;
        if (net >= 0)
        {
            rows.Add(new("应纳税额", $"{outputTax} − {inputConfirmed} + {inputTransferOut} − {priorCredit} = {net}", net, TaxRules.V + "/VAT-general", "增值税法第九条"));
            return new VatGeneralResult(R2(net), 0m, new CalcOutcome(R2(net), rows));
        }
        var credit = R2(-net);
        rows.Add(new("期末留抵", $"计算结果 {net} < 0 → 本期不缴，期末留抵 {credit} 结转下期（可申请留抵退税）", credit, TaxRules.V + "/VAT-general", "增值税法第九条；财政部 税务总局公告2025年第7号"));
        return new VatGeneralResult(0m, credit, new CalcOutcome(0m, rows));
    }

    /// <summary>附加税费：城建税（市区7%/县城·镇5%/其他1%）＋教育费附加3%＋地方教育附加2%；
    /// 小规模/小微/个体六税两费减半（2023年第12号，至2027底）。计税依据为实际缴纳的增值税。</summary>
    public static CalcOutcome Surcharges(decimal vatPayable, string zone, bool halfReduction, DateOnly at)
    {
        var rows = new List<DerivationRow>();
        if (vatPayable <= 0)
            return new CalcOutcome(0m, new List<DerivationRow> { new("附加判定", "实缴增值税 ≤ 0 → 附加税费为 0", 0m, TaxRules.V + "/SUR", "城市维护建设税法第二条") });
        var urbanRate = TaxRegionSeed.ZoneRate(zone);
        bool half = halfReduction && TaxRules.InEffect(at, TaxRules.Cliff2027);
        var factor = half ? 0.5m : 1m;
        var urban = R2(vatPayable * urbanRate * factor);
        var edu = R2(vatPayable * 0.03m * factor);
        var localEdu = R2(vatPayable * 0.02m * factor);
        var halfNote = half ? "×50%（六税两费减半）" : "";
        rows.Add(new("城建税", $"{vatPayable} × {urbanRate:P0}（{TaxRegionSeed.ZoneName(zone)}）{halfNote} = {urban}", urban, TaxRules.V + "/SUR-urban", "城市维护建设税法第四条" + (half ? "；财政部 税务总局公告2023年第12号" : "")));
        rows.Add(new("教育费附加", $"{vatPayable} × 3%{halfNote} = {edu}", edu, TaxRules.V + "/SUR-edu", "征收教育费附加的暂行规定" + (half ? "；财政部 税务总局公告2023年第12号" : "")));
        rows.Add(new("地方教育附加", $"{vatPayable} × 2%{halfNote} = {localEdu}", localEdu, TaxRules.V + "/SUR-local", "国发〔2011〕22号" + (half ? "；财政部 税务总局公告2023年第12号" : "")));
        var total = urban + edu + localEdu;
        rows.Add(new("附加合计", $"{urban} + {edu} + {localEdu} = {total}", total, TaxRules.V + "/SUR", "随增值税附征"));
        return new CalcOutcome(total, rows);
    }

    /// <summary>印花税税目税率表（印花税法）；六税两费减半适用多数税目（证券交易除外）。</summary>
    public static readonly Dictionary<string, (decimal rate, string name)> StampItems = new()
    {
        ["SalesContract"] = (0.0003m, "买卖合同"),
        ["ProcessingContract"] = (0.0003m, "承揽合同"),
        ["ConstructionContract"] = (0.0003m, "建设工程合同"),
        ["TransportContract"] = (0.0003m, "运输合同"),
        ["TechContract"] = (0.0003m, "技术合同"),
        ["LoanContract"] = (0.00005m, "借款合同"),
        ["LeaseContract"] = (0.001m, "租赁合同"),
        ["CustodyContract"] = (0.001m, "保管合同"),
        ["WarehousingContract"] = (0.001m, "仓储合同"),
        ["PropertyInsurance"] = (0.001m, "财产保险合同"),
        ["PropertyTransfer"] = (0.0005m, "产权转移书据"),
        ["CapitalBook"] = (0.00025m, "营业账簿（实收资本+资本公积）"),
        ["SecuritiesTrade"] = (0.001m, "证券交易（出让方）")
    };

    public static CalcOutcome StampDuty(string item, decimal amount, bool halfReduction, DateOnly at)
    {
        if (!StampItems.TryGetValue(item, out var it)) throw new InvalidOperationException($"未知印花税税目 {item}");
        var rows = new List<DerivationRow>();
        var tax = R2(amount * it.rate);
        rows.Add(new(it.name, $"{amount} × {it.rate:0.####%} = {tax}", tax, TaxRules.V + "/STAMP-" + item, "印花税法税目税率表"));
        bool half = halfReduction && item != "SecuritiesTrade" && TaxRules.InEffect(at, TaxRules.Cliff2027);
        if (half)
        {
            var halfTax = R2(tax * 0.5m);
            rows.Add(new("六税两费减半", $"{tax} × 50% = {halfTax}", halfTax, TaxRules.V + "/STAMP-half", "财政部 税务总局公告2023年第12号"));
            return new CalcOutcome(halfTax, rows);
        }
        return new CalcOutcome(tax, rows);
    }

    /// <summary>企业所得税汇算清缴·常见纳税调增（限额扣除项）。返回调增合计与逐项推导。
    /// 招待费：发生额60% 与 营收5‰ 孰低；广告费：营收15%（超额结转以后年度）；
    /// 职工福利14%、教育经费8%（超额结转）、工会经费2%（超限调增不结转），基数均为工资薪金总额。</summary>
    public static CalcOutcome CitAnnualAdjustment(decimal revenue, decimal wages, decimal entertainment, decimal advertising, decimal welfare, decimal education, decimal unionFunds)
    {
        var rows = new List<DerivationRow>();
        decimal total = 0m;
        void Add(string step, string formula, decimal v, string policy)
        { rows.Add(new(step, formula, v, TaxRules.V + "/CIT-adj", policy)); total += v; }
        var entCap = Math.Min(R2(entertainment * 0.6m), R2(revenue * 0.005m));
        var entAdj = Math.Max(0m, entertainment - entCap);
        Add("业务招待费调增", $"发生{entertainment}：扣除限额=min(60%={R2(entertainment * 0.6m)}, 营收5‰={R2(revenue * 0.005m)})={entCap} → 调增{entAdj}", entAdj, "企业所得税法实施条例第四十三条");
        var adCap = R2(revenue * 0.15m);
        var adAdj = Math.Max(0m, advertising - adCap);
        Add("广告费调增", $"发生{advertising}：限额营收15%={adCap} → 调增{adAdj}（超额准予结转以后年度）", adAdj, "企业所得税法实施条例第四十四条");
        var welCap = R2(wages * 0.14m);
        var welAdj = Math.Max(0m, welfare - welCap);
        Add("职工福利费调增", $"发生{welfare}：限额工资14%={welCap} → 调增{welAdj}", welAdj, "企业所得税法实施条例第四十条");
        var eduCap = R2(wages * 0.08m);
        var eduAdj = Math.Max(0m, education - eduCap);
        Add("职工教育经费调增", $"发生{education}：限额工资8%={eduCap} → 调增{eduAdj}（超额准予结转）", eduAdj, "财税〔2018〕51号");
        var uniCap = R2(wages * 0.02m);
        var uniAdj = Math.Max(0m, unionFunds - uniCap);
        Add("工会经费调增", $"发生{unionFunds}：限额工资2%={uniCap} → 调增{uniAdj}", uniAdj, "企业所得税法实施条例第四十一条");
        rows.Add(new("调增合计", $"合计纳税调增 {total}（并入应纳税所得额）", total, TaxRules.V + "/CIT-adj", "企业所得税法及实施条例"));
        return new CalcOutcome(total, rows);
    }

    /// <summary>留抵退税测算（财政部 税务总局公告2025年第7号，2025年9月申报期起）——估算草稿，实际以税务机关审核为准。
    /// 制造业等4行业按月全额退还；房地产开发60%；其他行业连续6个月增量≥50万且信用A/B级：≤1亿部分60%、超1亿部分30%。</summary>
    public static CalcOutcome RetainedCreditEstimate(string industry, decimal incrementCredit, bool sixMonthsContinuous, string creditGrade)
    {
        var rows = new List<DerivationRow>();
        const string policy = "财政部 税务总局公告2025年第7号";
        if (incrementCredit <= 0)
            return new CalcOutcome(0m, new List<DerivationRow> { new("留抵判定", "无增量留抵税额，不适用退税", 0m, TaxRules.V + "/CREDIT", policy) });
        if (creditGrade is not ("A" or "B"))
        {
            rows.Add(new("信用门槛", $"纳税信用 {creditGrade} 级（须 A/B 级）→ 不符合申请条件", 0m, TaxRules.V + "/CREDIT", policy));
            return new CalcOutcome(0m, rows);
        }
        decimal refund;
        if (industry == "Manufacturing")
        {
            refund = R2(incrementCredit);
            rows.Add(new("制造业等4行业", $"增量留抵 {incrementCredit} 按月全额退还 = {refund}", refund, TaxRules.V + "/CREDIT", policy));
        }
        else if (industry == "RealEstate")
        {
            refund = R2(incrementCredit * 0.6m);
            rows.Add(new("房地产开发", $"增量留抵 {incrementCredit} × 60% = {refund}", refund, TaxRules.V + "/CREDIT", policy));
        }
        else
        {
            if (!sixMonthsContinuous || incrementCredit < 500_000m)
            {
                rows.Add(new("其他行业门槛", $"须连续6个月增量留抵>0 且第6个月≥50万（当前 {incrementCredit}，连续={sixMonthsContinuous}）→ 暂不符合", 0m, TaxRules.V + "/CREDIT", policy));
                return new CalcOutcome(0m, rows);
            }
            var part1 = Math.Min(incrementCredit, 100_000_000m);
            var part2 = Math.Max(0m, incrementCredit - 100_000_000m);
            refund = R2(part1 * 0.6m + part2 * 0.3m);
            rows.Add(new("其他行业分段", $"≤1亿部分 {part1}×60% + 超1亿部分 {part2}×30% = {refund}", refund, TaxRules.V + "/CREDIT", policy));
        }
        rows.Add(new("诚实边界", "本行为测算草稿：退税须向主管税务机关申请并经审核，且36个月内无骗退/虚开/偷税记录", refund, TaxRules.V + "/CREDIT", policy));
        return new CalcOutcome(refund, rows);
    }

    /// <summary>劳务报酬预扣预缴（区别于工资薪金累计预扣）：≤4000减800；>4000减20%费用；
    /// 预扣率20%/30%/40%（应纳税所得额≤2万/2万–5万/>5万，速算扣除0/2000/7000）。</summary>
    public static CalcOutcome LaborServiceIit(decimal income)
    {
        var rows = new List<DerivationRow>();
        var taxable = income <= 4000m ? Math.Max(0m, income - 800m) : R2(income * 0.8m);
        rows.Add(new("减除费用", income <= 4000m ? $"{income} − 800 = {taxable}" : $"{income} × (1−20%) = {taxable}", taxable, TaxRules.V + "/LABOR", "个人所得税法第六条；国家税务总局公告2018年第61号"));
        var (rate, quick) = taxable <= 20000m ? (0.20m, 0m) : taxable <= 50000m ? (0.30m, 2000m) : (0.40m, 7000m);
        var tax = R2(taxable * rate - quick);
        rows.Add(new("预扣税额", $"{taxable} × {rate:P0} − {quick} = {tax}", tax, TaxRules.V + "/LABOR", "个人所得税预扣率表二（劳务报酬）"));
        return new CalcOutcome(tax, rows);
    }

    /// <summary>股息红利个税 20% 代扣。listedHoldingMonths 非 null 时按上市公司差别化（财税〔2015〕101号）。</summary>
    public static CalcOutcome DividendIit(decimal gross, int? listedHoldingMonths = null)
    {
        var rows = new List<DerivationRow>();
        decimal include = 1m;
        string policy = "个人所得税法第三条";
        if (listedHoldingMonths is int m)
        {
            policy = "财税〔2015〕101号";
            include = m > 12 ? 0m : m >= 1 ? 0.5m : 1m;
            rows.Add(new("差别化判定", $"持股 {m} 个月 → 计入比例 {include:P0}", include, TaxRules.V + "/DIV-listed", policy));
        }
        var taxable = R2(gross * include);
        rows.Add(new("计税所得", $"{gross} × {include:P0} = {taxable}", taxable, TaxRules.V + "/DIV", policy));
        var tax = R2(taxable * 0.20m);
        rows.Add(new("代扣税额", $"{taxable} × 20% = {tax}", tax, TaxRules.V + "/DIV", policy));
        return new CalcOutcome(tax, rows);
    }

    /// <summary>工资薪金累计预扣。cumTaxable = 累计收入 − 累计5000/月 − 累计专项扣除 − 累计专项附加。</summary>
    public static CalcOutcome WageIitCumulative(decimal cumIncome, int months, decimal cumSocialPersonal, decimal cumSpecialExtra, decimal alreadyWithheld)
    {
        var rows = new List<DerivationRow>();
        var deduction = 5000m * months;
        var cumTaxable = cumIncome - deduction - cumSocialPersonal - cumSpecialExtra;
        rows.Add(new("累计应纳税所得额", $"{cumIncome} − {deduction}(基本减除) − {cumSocialPersonal}(专项) − {cumSpecialExtra}(专项附加) = {cumTaxable}", cumTaxable, TaxRules.V + "/WAGE", "个人所得税法及实施条例"));
        if (cumTaxable <= 0)
        {
            rows.Add(new("本期应预扣", "累计应纳税所得额 ≤ 0 → 0", 0m, TaxRules.V + "/WAGE", "国家税务总局公告2018年第61号"));
            return new CalcOutcome(0m, rows);
        }
        var (rate, quick) = Bracket(cumTaxable, TaxRules.WageBrackets);
        var cumTax = R2(cumTaxable * rate - quick);
        rows.Add(new("累计应纳税额", $"{cumTaxable} × {rate:P0} − {quick}(速算扣除) = {cumTax}", cumTax, TaxRules.V + "/WAGE", "个人所得税法税率表"));
        var due = cumTax - alreadyWithheld;
        if (due < 0) due = 0; // 累计预扣不退负，年度汇算处理
        rows.Add(new("本期应预扣", $"{cumTax} − {alreadyWithheld}(已预扣) = {due}", due, TaxRules.V + "/WAGE", "国家税务总局公告2018年第61号"));
        return new CalcOutcome(due, rows);
    }

    /// <summary>股权/份额转让个税：财产转让所得 20%。</summary>
    public static CalcOutcome TransferIit(decimal income, decimal originalCost, decimal reasonableFees)
    {
        var taxable = income - originalCost - reasonableFees;
        var rows = new List<DerivationRow>
        {
            new("应纳税所得额", $"{income}(转让收入) − {originalCost}(原值) − {reasonableFees}(合理费用) = {taxable}", taxable, TaxRules.V + "/TRANSFER", "国家税务总局公告2014年第67号")
        };
        if (taxable <= 0)
        {
            rows.Add(new("应纳税额", "所得 ≤ 0 → 0", 0m, TaxRules.V + "/TRANSFER", "个人所得税法"));
            return new CalcOutcome(0m, rows);
        }
        var tax = R2(taxable * 0.20m);
        rows.Add(new("应纳税额", $"{taxable} × 20% = {tax}", tax, TaxRules.V + "/TRANSFER", "个人所得税法第三条"));
        return new CalcOutcome(tax, rows);
    }

    /// <summary>印花税·产权转移书据：价款万分之五；小微/小规模减半（六税两费）。兼容旧接口，内部走全税目引擎。</summary>
    public static CalcOutcome StampDutyTransfer(decimal amount, bool halfReduction, DateOnly at)
        => StampDuty("PropertyTransfer", amount, halfReduction, at);

    /// <summary>法定公积金：税后利润 10%，累计达注册资本 50% 可不再提取。</summary>
    public static CalcOutcome StatutoryReserve(decimal afterTaxProfit, decimal reserveBalance, decimal registeredCapital)
    {
        var rows = new List<DerivationRow>();
        var cap = registeredCapital * 0.5m;
        if (afterTaxProfit <= 0 || reserveBalance >= cap)
        {
            rows.Add(new("提取判定", afterTaxProfit <= 0 ? "无税后利润，不提取" : $"累计公积金 {reserveBalance} ≥ 注册资本50%({cap})，可不再提取", 0m, TaxRules.V + "/RESERVE", "公司法第二百一十条"));
            return new CalcOutcome(0m, rows);
        }
        var want = R2(afterTaxProfit * 0.10m);
        var extract = Math.Min(want, cap - reserveBalance);
        rows.Add(new("按比例提取", $"{afterTaxProfit} × 10% = {want}", want, TaxRules.V + "/RESERVE", "公司法第二百一十条"));
        if (extract < want)
            rows.Add(new("封顶调整", $"补足至注册资本50%上限 {cap} → 实提 {extract}", extract, TaxRules.V + "/RESERVE", "公司法第二百一十条"));
        return new CalcOutcome(extract, rows);
    }

    /// <summary>经营所得个税（个独/合伙自然人/个体户）。individualHalf：个体户 ≤200万部分减半（至2027底）。</summary>
    public static CalcOutcome BusinessIncomeIit(decimal taxableIncome, bool individualHalf, DateOnly at)
    {
        var rows = new List<DerivationRow>();
        if (taxableIncome <= 0)
            return new CalcOutcome(0m, new List<DerivationRow> { new("应税所得", "所得 ≤ 0 → 0", 0m, TaxRules.V + "/BIZ", "财税〔2000〕91号") });
        var (rate, quick) = Bracket(taxableIncome, TaxRules.BizBrackets);
        var tax = R2(taxableIncome * rate - quick);
        rows.Add(new("五级超额累进", $"{taxableIncome} × {rate:P0} − {quick}(速算扣除) = {tax}", tax, TaxRules.V + "/BIZ", "个人所得税法经营所得税率表"));
        if (individualHalf && TaxRules.InEffect(at, TaxRules.Cliff2027))
        {
            var halfBase = Math.Min(taxableIncome, 2_000_000m);
            var (r2, q2) = Bracket(halfBase, TaxRules.BizBrackets);
            var halfTaxPortion = R2(halfBase * r2 - q2);
            // 减半口径：应纳税额中不超过200万所得对应部分减半
            var relief = R2(tax * (halfBase / taxableIncome) * 0.5m);
            var final = tax - relief;
            rows.Add(new("个体户减半", $"≤200万部分({halfBase})对应税额减半，减免 {relief} → {final}", final, TaxRules.V + "/BIZ-half", "财政部 税务总局公告2023年第12号"));
            return new CalcOutcome(final, rows);
        }
        return new CalcOutcome(tax, rows);
    }

    /// <summary>合伙企业先分后税（财税〔2008〕159号）：按协议比例划分所得，留存也计税。</summary>
    public static List<(string partner, decimal share, CalcOutcome tax)> PartnershipAllocate(
        decimal totalIncome, List<(string partner, decimal ratio, bool isNatural)> partners, DateOnly at)
    {
        var sum = partners.Sum(p => p.ratio);
        if (Math.Abs(sum - 1m) > 0.000001m) throw new InvalidOperationException("合伙分配比例之和必须为1（159号文）");
        var result = new List<(string, decimal, CalcOutcome)>();
        foreach (var p in partners)
        {
            var share = R2(totalIncome * p.ratio);
            CalcOutcome tax = p.isNatural
                ? BusinessIncomeIit(share, false, at)
                : new CalcOutcome(R2(share * 0.25m), new List<DerivationRow>
                  {
                      new("法人合伙人", $"分得所得 {share} 并入自身企业所得税（25%示意）", R2(share * 0.25m), TaxRules.V + "/PARTNER-corp", "财税〔2008〕159号")
                  });
            result.Add((p.partner, share, tax));
        }
        return result;
    }
}