// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Engine;
using EquiLedger.Storage;
using Npgsql;

namespace EquiLedger.Governance;

public class GuardException : Exception
{
    public string Kind;
    public GuardException(string kind, string message) : base(message) { Kind = kind; }
}

public record Caller(string UserId, string Role, string? PartyId, bool Enabled, bool Frozen);

/// <summary>治理守卫：任何写请求先过 身份→权限→回避→决议/授权→规则守卫（治理层在业务层之上游）。</summary>
public static class Guard
{
    private static readonly HashSet<string> StrictResolution = new()
    {
        "RuleActivated", "ShareSubscription", "ShareTransfer", "ShareExit", "DividendApproved",
        "BonusGranted", "ModuleSwitchChanged", "InvestmentReceived", "OperatorHandover",
        "CorrectionRecorded", "PeriodClosed", "EmployeeLeft", "CompanyInfoChanged", "AccountAdded", "InvestmentMade",
        "FixedAssetDisposed", "ProductionOrderCreated",
        "ArchiveEmploymentUpdated", "ArchiveIdentityUpdated", "FormTemplateReviewed",
        "SealActivated", "SealRevoked", "SealStamped",
        "PurchaseApproved", "PurchasePaymentApproved", "LoanReceived", "LoanRepaid", "TaxReturnFiled",
        "EmployeeShareSubscription", "EmployeeShareGranted", "ReportClosed",
        "EsopGranted", "EsopExercised", "EsopExited", "VirtualDividendDeclared",
        "CapitalCallIssued", "CapitalCallForfeited", "EquityModeSet"
    };
    private static readonly HashSet<string> RoutineOrResolution = new()
    {
        "ExpenseRecorded", "ContractSigned", "EmployeeHired", "SalesOrderConfirmed", "DonationMade", "TaxPolicyActivated"
    };
    /// <summary>重要操作清单：需操作密码二次认证（股权/分红执行/规则/更正/权限/大额资金/关键处置）。</summary>
    public static readonly HashSet<string> CriticalOps = new()
    {
        "ShareSubscription", "ShareTransfer", "ShareExit", "ShareholderDeceased", "DividendPaid",
        "CapitalCallForfeited", "EquityModeSet",
        "RuleActivated", "CorrectionRecorded", "ModuleSwitchChanged", "AccountAdded", "AccountStatusChanged",
        "OperatorHandover", "PayrollPaid", "PurchasePaid", "LoanReceived", "LoanRepaid",
        "IpCapitalized", "IpDisposed", "EsopGranted", "EsopExited", "VirtualDividendPaid",
        "InvestmentMade", "CompanyInfoChanged",
        "HandoverStarted", "HandoverCompleted", "ProfileIdentityUpdated", "EmergencyCompleted", "EmergencyContactUpdated",
        "ArchiveIdentityUpdated", "AccountRoleGranted"
    };
    /// <summary>独资类主体：老板即唯一股东/经营者，向导默认仅操作员+监事；后续入股另行走增资事件。</summary>
    public static readonly HashSet<string> SoloTypes = new() { "一人有限责任公司", "个人独资企业", "个体工商户" };
    /// <summary>1.9.4 质押/冻结/限制闸：股权台账存在未解除记录时，禁止转让/退股（先办理解除并把台账记录办结）。</summary>
    private static async Task RequireNoPledge(NpgsqlConnection conn, string partyId)
    {
        var n = Convert.ToInt64(await conn.Scalar(@"SELECT COUNT(*) FROM proj.biz_records b WHERE b.kind='equity_pledge' AND b.status NOT IN ('已完成','已关闭')
            AND (b.data->>'shareholder'=@p OR b.data->>'shareholder'=(SELECT name FROM proj.parties WHERE party_id=@p))", ("p", partyId)));
        if (n > 0) throw new GuardException("SharePledged", "该股东存在未解除的质押/冻结/限制记录（股权台账），禁止转让/退股；请先办理解除登记并将台账记录置为已完成");
    }
    // 执行/采集类：执行已生效决议或锁定规则、只读采集，凭依据即可（全量留痕推送）
    private static readonly HashSet<string> ExecutionOrCollection = new()
    {
        "CapitalPaidIn", "DividendPaid", "CollectionReceived", "RevenueRecorded",
        "ContractMilestonePerformed", "ContractArchived", "TaxPolicyFetched",
        "PayrollRun", "BankFlowImported", "EvidenceUploaded", "RelationDeclared", "InvestorQualified", "ShareholderDeceased", "TodoCompleted", "LegalEntryAdded", "InvestmentReturnReceived", "PayrollPaid",
        "FixedAssetAcquired", "FixedAssetDepreciationRun", "StockReceived", "StockIssued", "StockCounted", "MaterialDefined", "WarehouseDefined", "EquipmentRegistered", "ProductionCompleted",
        "PurchaseRequested", "PurchaseOrderCreated", "PurchaseDelivered", "PurchaseInspected", "PurchasePaid", "LoanInterestAccrued", "TaxPaid",
        "NotifyGroupConfigured", "SupervisionEmailSet", "ReportFiled",
        "IpRegistered", "IpRecordAdded", "IpValued", "IpCapitalized", "IpAmortizationRun", "IpImpaired", "IpDisposed", "IpRenewalScan",
        "EsopApplied", "EsopReviewed", "EsopVested", "VirtualDividendPaid",
        "DeviceRegistered", "ScanPacketCreated", "ScanAccepted", "ScanQuarantined", "ScanReviewResolved",
        "QualityInspected", "LogisticsScanned", "SalesScanned",
        "BizRecorded", "BizStatusChanged",
        "CompanyTaxProfileSet", "ComplianceCalendarRun", "VatGeneralDeclared",
        "InvoiceRegistered", "InvoiceVerified", "InvoiceUsageConfirmed", "InvoiceRedFlushed", "InvoiceRedConfirmed",
        "ComplianceFiled", "CompanyDormant", "CompanyResume", "ContractTemplateSaved"
    };
    private static readonly Dictionary<string, string> RoutineCategory = new()
    {
        ["ExpenseRecorded"] = "Expense", ["ContractSigned"] = "Contract", ["EmployeeHired"] = "Hire", ["SalesOrderConfirmed"] = "Sales", ["DonationMade"] = "Donation", ["TaxPolicyActivated"] = "TaxPolicy"
    };
    private static readonly Dictionary<string, string[]> AllowedResolutionKinds = new()
    {
        ["RuleActivated"] = new[] { "RuleChange", "PayrollChange", "CommissionChange", "CharterAmend" },
        ["ArchiveEmploymentUpdated"] = new[] { "General", "HR" },
        ["ArchiveIdentityUpdated"] = new[] { "General", "HR" },
        ["FormTemplateReviewed"] = new[] { "FormTemplate" },
        ["SealActivated"] = new[] { "Seal" },
        ["SealRevoked"] = new[] { "Seal" },
        ["SealStamped"] = new[] { "SealUse" },
        ["ShareSubscription"] = new[] { "CapitalIncrease", "ShareSubscription", "Founding" },
        ["ShareTransfer"] = new[] { "ShareTransfer" },
        ["ShareExit"] = new[] { "ShareExit" },
        ["DividendApproved"] = new[] { "Dividend" },
        ["CapitalCallIssued"] = new[] { "CapitalCall" },
        ["CapitalCallForfeited"] = new[] { "CapitalForfeiture" },
        ["EquityModeSet"] = new[] { "CharterAmend" },
        ["BonusGranted"] = new[] { "Bonus" },
        ["ModuleSwitchChanged"] = new[] { "ModuleSwitch" },
        ["InvestmentReceived"] = new[] { "Financing", "CapitalIncrease" },
        ["InvestmentMade"] = new[] { "ExternalInvestment" },
        ["FixedAssetDisposed"] = new[] { "AssetDisposal" },
        ["ProductionOrderCreated"] = new[] { "ProductionPlan" },
        ["PurchaseApproved"] = new[] { "PurchasePlan" },
        ["PurchasePaymentApproved"] = new[] { "PurchasePayment" },
        ["LoanReceived"] = new[] { "Loan" },
        ["LoanRepaid"] = new[] { "LoanRepayment" },
        ["TaxReturnFiled"] = new[] { "TaxFiling" },
        ["EmployeeShareSubscription"] = new[] { "EmployeeShare" },
        ["EmployeeShareGranted"] = new[] { "EmployeeShareGrant" },
        ["ReportClosed"] = new[] { "ReportHandling" },
        ["EsopGranted"] = new[] { "EsopPlan" },
        ["EsopExercised"] = new[] { "EsopExercise" },
        ["EsopExited"] = new[] { "EsopExit" },
        ["VirtualDividendDeclared"] = new[] { "VirtualDividend" },
        ["OperatorHandover"] = new[] { "OperatorHandover" },
        ["CorrectionRecorded"] = new[] { "Correction" },
        ["PeriodClosed"] = new[] { "PeriodClose" },
        ["EmployeeLeft"] = new[] { "EmployeeLeave" },
        ["CompanyInfoChanged"] = new[] { "CompanyChange" },
        ["AccountAdded"] = new[] { "AccountManage", "General" },
        ["ShareholderDeceased"] = new[] { "ShareholderDeath", "General" },
    };

    public static async Task Validate(NpgsqlConnection conn, EventStore.Draft d, Caller caller)
    {
        if (LicenseGate.BlocksWrites)
            throw new GuardException("LicenseInvalid", "商业授权无效或离线超宽限：新增写入已冻结（读取/验真/证据包不受影响），请续订或恢复授权服务器连接");
        var t = d.Type;
        var p = d.Payload;
        // 重要操作二次认证：关键事件必须经操作密码核验（HTTP 层核验后置 opVerified，明文绝不入链）；未设操作密码者同样拒绝（HTTP 提示先设置）
        if (CriticalOps.Contains(t) && p["opVerified"]?.GetValue<bool>() != true)
        {
            var opHash = await conn.Scalar("SELECT op_hash FROM proj.accounts WHERE user_id=@u", ("u", caller.UserId)) as string;
            throw new GuardException("OpSecretRequired", opHash == null ? "重要操作需先在本人的「个人账号」页设置操作密码" : "重要操作需操作密码二次认证（防冒用/胁迫越权）");
        }
        string Ps(string k) => p[k]?.GetValue<string>() ?? "";
        bool Pb(string k) => p[k]?.GetValue<bool>() ?? false;
        decimal Pd(string k) => ApplyCtx.JsonNum(p[k]);
        static void ValidateIdentity(JsonObject a)
        {
            var rn = a["realName"]?.GetValue<string>();
            var id = a["idNumber"]?.GetValue<string>();
            var un = a["username"]?.GetValue<string>() ?? "?";
            if (string.IsNullOrWhiteSpace(rn) || string.IsNullOrWhiteSpace(id) || !System.Text.RegularExpressions.Regex.IsMatch(id, @"^\d{17}[\dXx]$"))
                throw new GuardException("InvalidIdentity", $"账号 {un} 缺真实姓名或有效18位身份证号（全员实名制）");
        }
        if (t == "AccountAdded")
        {
            ValidateIdentity(p);
            // 1.9.1 员工/部门主管无系统账号与登录入口；仅治理角色可经决议开通
            if (Ps("role") is not ("Shareholder" or "Director" or "Chairman" or "Supervisor" or "BackupOperator" or "Admin"))
                throw new GuardException("RoleForbidden", "员工/部门主管无系统账号与登录入口：须自愿入股或公司邀请，经董事/股东线上决议后由操作员开通治理角色账号");
            if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.accounts WHERE username=@u", ("u", Ps("username")))) > 0)
                throw new GuardException("DuplicateAccount", "登录名已存在");
        }

        // 1.9.1 角色授予（自愿入股/公司邀请）：操作员执行＋董事/股东线上决议（HR 类）自验，一次决议一次执行
        if (t == "AccountRoleGranted")
        {
            var ar0 = await conn.Rows("SELECT role FROM proj.accounts WHERE user_id=@u", ("u", d.ActorId));
            if (ar0.Count == 0 || Pg.S(ar0[0]["role"]) != "Operator") throw new GuardException("RoleDenied", "角色授予仅操作员执行");
            if (Ps("role") is not ("Shareholder" or "Director" or "Chairman" or "Supervisor" or "BackupOperator"))
                throw new GuardException("RoleForbidden", "仅可授予治理角色（股东/董事/董事长/监事/后备操作员）");
            if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.accounts WHERE user_id=@u", ("u", Ps("userId")))) == 0)
                throw new GuardException("NoAccount", "账号不存在");
            var rr = await conn.Rows("SELECT passed,consumed,kind FROM proj.resolutions WHERE resolution_no=@r", ("r", d.ResolutionNo ?? ""));
            if (d.ResolutionNo is null || rr.Count == 0 || !(bool)rr[0]["passed"]! || (bool)rr[0]["consumed"]! || Pg.S(rr[0]["kind"]) != "HR")
                throw new GuardException("NoResolution", "角色授予须董事/股东会已通过的线上决议（HR 类），监事会决议不可授予");
            return;
        }

        if (t == "CompanyFounded")
        {
            if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.company")) > 0)
                throw new GuardException("DuplicateSetup", "公司已完成设立，设立向导只能执行一次");
            if (d.Payload["accounts"] is JsonArray accs)
            {
                foreach (JsonObject a in accs) ValidateIdentity(a);
                var ctype = (p["company"] as JsonObject)?["type"]?.GetValue<string>() ?? "";
                if (SoloTypes.Contains(ctype))
                {
                    // 独资类：默认身份仅操作员+监事（老板兼股东/董事以操作员身份承载），不得预设其他治理账号
                    if (accs.Any(a => a!["role"]?.GetValue<string>() is not ("Operator" or "Supervisor")))
                        throw new GuardException("SoloRoles", "一人有限责任公司/个人独资企业/个体工商户设立时仅设操作员与监事；后续有人投资入股再经决议新增股东身份");
                    if (accs.Count(a => a!["role"]?.GetValue<string>() == "Operator") != 1)
                        throw new GuardException("SoloRoles", "独资类主体须且仅须一名授权操作员");
                }
            }
            // 2.3.0 登记字段校验：地区/身份枚举＋新公司法五年出资硬闸（2024-07-01 后设立的有限公司）
            if (p["company"] is JsonObject co2)
            {
                var zone = co2["regionZone"]?.GetValue<string>() ?? "Urban";
                if (zone is not ("Urban" or "CountyTown" or "Other")) throw new GuardException("BadParams", "地区档须为 Urban（市区）/CountyTown（县城·镇）/Other（其他）");
                var vt = co2["vatTaxpayerType"]?.GetValue<string>() ?? "SmallScale";
                if (vt is not ("SmallScale" or "General")) throw new GuardException("BadParams", "纳税人身份须为 SmallScale（小规模）/General（一般纳税人）");
                if ((co2["vatPeriod"]?.GetValue<string>() ?? "Month") is not ("Month" or "Quarter")) throw new GuardException("BadParams", "小规模申报期须为 Month（按月）/Quarter（按季）");
                var est = co2["establishedDate"]?.GetValue<string>();
                var cd = co2["contributionDeadline"]?.GetValue<string>();
                if (est != null && cd != null && DateOnly.TryParse(est, out var eD) && DateOnly.TryParse(cd, out var cD)
                    && eD >= new DateOnly(2024, 7, 1) && co2["type"]?.GetValue<string>() is "有限责任公司" or "一人有限责任公司" or "外商投资企业"
                    && cD > eD.AddYears(5))
                    throw new GuardException("BadParams", "新《公司法》第47条：2024-07-01 后设立的有限公司认缴出资须自成立之日起五年内缴足，出资日期超期");
            }
            return;
        }
        if (t == "SecurityAlert") return; // 系统告警通道
        if (!caller.Enabled || caller.Frozen)
            throw new GuardException("AccountDisabled", "账号已停用/冻结，一切操作被拒绝");

        // ---- 角色通道 ----
        if (t == "AccountStatusChanged")
        {
            if (caller.Role != "Admin") throw new GuardException("RoleDenied", "仅系统管理员可管理账号可用性（且无业务数据权限）");
            return;
        }
        if (t is "ResolutionProposed" or "ResolutionRecorded")
        {
            if (caller.Role is not ("Operator" or "Shareholder" or "Chairman" or "Director")) throw new GuardException("RoleDenied", "议案通道仅限股东/董事/操作员");
            if (t == "ResolutionRecorded" && caller.Role != "Operator") throw new GuardException("RoleDenied", "线下决议纪要由操作员凭签名纪要入链");
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "议案/决议必须附材料或签名纪要（P4 凡变更必有依据）");
            return;
        }
        if (t == "ResolutionVoted")
        {
            // 三会表决：股东会凭股东身份(partyId)；董事会凭董事/董事长身份；监事会凭监事身份；具体资格与计票在投影按主体核验
            var boardRole = caller.Role is "Chairman" or "Director" or "Supervisor";
            var soleOwner = caller.Role == "Operator" && caller.PartyId != null && Ps("partyId") == caller.PartyId;
            if (caller.PartyId == null && !boardRole && !soleOwner) throw new GuardException("RoleDenied", "表决权限属股东/董事/监事（治理通道，非业务写入）");
            return;
        }
        if (t == "ResolutionComment")
        {
            // 列席质询：监事可对任何议案质询；其余须为该主体合格表决人（投影核验）
            if (caller.Role is not ("Supervisor" or "Chairman" or "Director" or "Shareholder" or "Operator")) throw new GuardException("RoleDenied", "质询通道仅限治理身份");
            return;
        }
        if (t is "AccountActivated" or "LoginPasswordReset" or "OpSecretReset" or "LoginPasswordChanged" or "OpSecretChanged"
            or "ProfileContactUpdated" or "ProfileIdentityUpdated")
        {
            // 本人凭据/资料自服务：只能改本人，操作员不可代设/查看他人密码
            if (Ps("userId") != caller.UserId) throw new GuardException("RoleDenied", "凭据与个人资料设置/修改仅限本人");
            if (t == "ProfileIdentityUpdated" && Ps("idNumber") != "" && !System.Text.RegularExpressions.Regex.IsMatch(Ps("idNumber"), @"^\d{17}[\dXx]$"))
                throw new GuardException("InvalidIdentity", "身份证号须为18位（实名核验后更新）");
            return;
        }
        // ---- 操作员交接：发起(操作员+授权依据)→接任者确认→生效时点切换；历史归属不变、不清库、不共用账号 ----
        if (t == "HandoverStarted")
        {
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "仅现任操作员可发起交接");
            var to = Ps("toUserId");
            if (to == caller.UserId) throw new GuardException("BadParams", "不能交接给本人");
            if (to == "")
            {
                var su = p["successor"] as JsonObject ?? new JsonObject();
                ValidateIdentity(su);
                if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.accounts WHERE username=@u", ("u", su["username"]?.GetValue<string>() ?? ""))) > 0)
                    throw new GuardException("DuplicateAccount", "接任者登录名已存在");
            }
            else
            {
                var ar = await conn.Rows("SELECT role,status FROM proj.accounts WHERE user_id=@u", ("u", to));
                if (ar.Count == 0) throw new GuardException("NotFound", "接任者账号不存在");
                if (Pg.S(ar[0]["role"]) == "Operator") throw new GuardException("BadParams", "接任者已是操作员");
            }
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "交接须附授权文件/交接清单");
            if (p["effectiveAt"]?.GetValue<string>() is null or "") throw new GuardException("BadParams", "须确定权限切换生效时点");
            var ctype = Pg.S(await conn.Scalar("SELECT company_type FROM proj.company WHERE id=1"));
            if (!SoloTypes.Contains(ctype))
            {
                // 多元主体：交接授权须股东会/董事会有效决议（OperatorHandover 类）
                if (string.IsNullOrEmpty(d.ResolutionNo)) throw new GuardException("NoResolution", "多元主体操作员交接须绑定有效交接决议");
                var rr = await conn.Rows("SELECT passed,consumed,kind FROM proj.resolutions WHERE resolution_no=@r", ("r", d.ResolutionNo));
                if (rr.Count == 0 || !(bool)rr[0]["passed"]! || (bool)rr[0]["consumed"]! || Pg.S(rr[0]["kind"]) != "OperatorHandover")
                    throw new GuardException("ResolutionNotPassed", "交接决议须已通过、未消费且类型为 OperatorHandover");
            }
            return;
        }
        if (t is "HandoverAccepted" or "HandoverCompleted" or "HandoverCancelled")
        {
            var ho = await conn.Rows("SELECT * FROM proj.handovers WHERE handover_id=@h", ("h", Ps("handoverId")));
            if (ho.Count == 0) throw new GuardException("NotFound", "交接单不存在");
            var h = ho[0]; var st = Pg.S(h["status"]);
            if (t == "HandoverCancelled")
            {
                if (caller.Role != "Operator" || Pg.S(h["from_user"]) != caller.UserId) throw new GuardException("RoleDenied", "仅发起交接的操作员可撤销");
                if (st is not ("Pending" or "Accepted")) throw new GuardException("BadState", "交接已完成/已撤销，不可再撤销");
                return;
            }
            if (Pg.S(h["to_user"]) != caller.UserId) throw new GuardException("RoleDenied", "仅接任者本人可确认/完成交接");
            if (t == "HandoverAccepted")
            {
                if (st != "Pending") throw new GuardException("BadState", "交接单状态不允许确认");
                return;
            }
            if (st != "Accepted") throw new GuardException("BadState", "接任者须先确认接任授权");
            if (DateTimeOffset.UtcNow < new DateTimeOffset(Convert.ToDateTime(h["effective_at"]), TimeSpan.Zero))
                throw new GuardException("TooEarly", "未到约定的权限切换生效时点");
            if (caller.Frozen || !caller.Enabled) throw new GuardException("AccountDisabled", "接任者账号须为可用状态");
            var ctype = Pg.S(await conn.Scalar("SELECT company_type FROM proj.company WHERE id=1"));
            if (!SoloTypes.Contains(ctype))
            {
                var rr = await conn.Rows("SELECT passed FROM proj.resolutions WHERE resolution_no=@r", ("r", Pg.S(h["resolution_no"])));
                if (rr.Count == 0 || !(bool)rr[0]["passed"]!) throw new GuardException("ResolutionNotPassed", "交接授权决议失效，禁止切换");
            }
            return;
        }
        // ---- 紧急接管：登记紧急联系人申请→冻结操作员高风险权限与会话→法律材料核验→新任操作员独立账号；不等于数据重置 ----
        if (t == "EmergencyRequested")
        {
            if (caller.UserId != "system") throw new GuardException("RoleDenied", "紧急接管申请经公开通道核验后由系统入链");
            var ec = Pg.J(await conn.Scalar("SELECT emergency_contact FROM proj.company WHERE id=1"));
            if (ec["name"]?.GetValue<string>() != Ps("contactName") || ec["phone"]?.GetValue<string>() != Ps("contactPhone"))
                throw new GuardException("ContactMismatch", "申请人与设立时登记的紧急联系人姓名/联系方式不符");
            if (ec["canInitiate"]?.GetValue<bool>() != true) throw new GuardException("ContactDenied", "该紧急联系人未被授予发起紧急接管申请的权限");
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "须附死亡/失能证明等有权机关认可材料");
            ValidateIdentity(p["successor"] as JsonObject ?? new JsonObject());
            return;
        }
        if (t == "EmergencyReviewed")
        {
            var cs = await conn.Rows("SELECT * FROM proj.emergency_cases WHERE case_id=@c", ("c", Ps("caseId")));
            if (cs.Count == 0) throw new GuardException("NotFound", "紧急接管案件不存在");
            if (Pg.S(cs[0]["status"]) != "Pending") throw new GuardException("BadState", "案件已核验/已关闭");
            if (caller.UserId == "system")
            {
                // 无其他在世治理身份时：由登记紧急联系人凭一次性核验令牌提交法律材料（软件只记录核验，不决定继承）
                if (Ps("reviewToken") != Pg.S(cs[0]["review_token"])) throw new GuardException("TokenInvalid", "核验令牌无效");
                if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.accounts WHERE role IN ('Chairman','Director','Shareholder','Supervisor') AND status='Active' AND enabled=TRUE AND frozen=FALSE")) > 0)
                    throw new GuardException("ReviewChannel", "存在在世治理身份，须由其核验而非联系人令牌");
            }
            else if (caller.Role is not ("Chairman" or "Director" or "Shareholder" or "Supervisor"))
                throw new GuardException("RoleDenied", "紧急接管核验权属治理身份（股东/董事/监事）");
            if (((JsonObject)Pg.J(cs[0]["approvals"]))[caller.UserId] != null)
                throw new GuardException("AlreadyReviewed", "您已提交过本案核验意见：联合核验一人一票，不得重复投票");
            if (p["approve"]?.GetValue<bool>() == true && (p["legalRefs"] as JsonArray)?.Count is null or 0)
                throw new GuardException("NoEvidence", "批准须附继承/授权/登记变更等法律核验材料");
            return;
        }
        if (t == "EmergencyCompleted")
        {
            var cs = await conn.Rows("SELECT * FROM proj.emergency_cases WHERE case_id=@c", ("c", Ps("caseId")));
            if (cs.Count == 0) throw new GuardException("NotFound", "紧急接管案件不存在");
            if (Pg.S(cs[0]["status"]) != "Approved") throw new GuardException("BadState", "案件须先核验批准");
            if (Pg.S(cs[0]["successor_user_id"]) != caller.UserId) throw new GuardException("RoleDenied", "仅核验确定的继任者本人可完成接管");
            return;
        }
        if (t == "EmergencyContactUpdated")
        {
            // 紧急联系人登记变更：仅操作员（操作密码二次认证+依据留痕）；联系人不自动取得任何系统权限
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "紧急联系人登记变更仅限操作员本人二次认证后操作");
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "紧急联系人登记变更须附依据留痕");
            return;
        }
        // ---- 1.6.0 人员档案：本人自维护联系方式；实名相片二次认证；雇佣敏感字段与模板启用须线上决议 ----
        if (t == "ArchiveCreated")
        {
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "建档由操作员凭档案表格照片+证件哈希录入");
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "建档须附档案表格照片/证件等依据");
            return;
        }
        if (t == "ArchiveContactUpdated")
        {
            if (caller.Role != "Operator" && Ps("userId") != caller.UserId)
                throw new GuardException("RoleDenied", "档案联系方式/特长仅限本人或操作员维护");
            return;
        }
        if (t == "ArchiveIdentityUpdated")
        {
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "实名相片更新须附相片/证件依据");
            if (Ps("userId") == caller.UserId) return; // 本人：操作密码二次认证（CriticalOps 闸）
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "他人实名相片更正仅限操作员凭线上决议");
            // 操作员代更正：落入决议通道
        }
        if (t == "ArchiveEmploymentUpdated")
        {
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "雇佣敏感字段（部门/职位/编号/入离职）仅限操作员凭线上通过决议变更");
            // 落入决议通道
        }
        if (t == "FormTemplateSubmitted")
        {
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "事件表格模板由操作员设计提交");
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "模板设计稿须附依据");
            return;
        }
        if (t == "FormTemplateReviewed")
        {
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "模板启用/驳回由操作员凭决议执行");
            // 落入决议通道（kind=FormTemplate 且已通过）
        }
        // ---- 1.7.0 统一签署体系：印章登记/启用/停用/撤销/盖章 + 签署留痕 + Passkey 公钥凭据 ----
        if (t == "SealRegistered")
        {
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "印章登记申请由操作员提交（附申请及制作资料/证书依据）");
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "印章登记须附申请及制作资料、证书等依据");
            return;
        }
        if (t is "SealActivated" or "SealRevoked")
        {
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "印章启用/撤销由操作员凭线上决议执行");
            // 落入决议通道（kind=Seal 且已通过）
        }
        if (t == "SealSuspended")
        {
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "印章停用为操作员风控处置");
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "停用须附风控依据");
            return;
        }
        if (t == "SealStamped")
        {
            var sr = await conn.Rows("SELECT status,authorized_users FROM proj.seals WHERE seal_id=@s", ("s", Ps("sealId")));
            if (sr.Count == 0) throw new GuardException("NotFound", "印章不存在");
            if (Pg.S(sr[0]["status"]) != "Active") throw new GuardException("SealNotActive", "印章未启用/已停用/已撤销，禁止盖章");
            var au = (JsonArray)Pg.J(sr[0]["authorized_users"]);
            if (caller.Role != "Operator" && !au.Any(x => x?.GetValue<string>() == caller.UserId))
                throw new GuardException("RoleDenied", "盖章仅限印章授权人员或操作员，且须凭使用审批决议");
            // 授权人员（含非操作员）凭使用审批决议盖章：决议校验在本分支内完成后早返
            if (string.IsNullOrEmpty(d.ResolutionNo)) throw new GuardException("NoResolution", "盖章须绑定已通过的印章使用审批决议");
            var ur = await conn.Rows("SELECT * FROM proj.resolutions WHERE resolution_no=@r", ("r", d.ResolutionNo));
            if (ur.Count == 0) throw new GuardException("NoResolution", "决议编号不存在");
            if (!(bool)ur[0]["passed"]!) throw new GuardException("ResolutionNotPassed", "使用审批决议未通过，不得盖章");
            if ((bool)ur[0]["consumed"]!) throw new GuardException("ResolutionConsumed", "使用审批决议已消费，不得重复盖章");
            if (Pg.S(ur[0]["kind"]) != "SealUse") throw new GuardException("ResolutionKind", "盖章须凭 SealUse 类使用审批决议");
            CompareConsistency((JsonObject)Pg.J(ur[0]["params"]), p, "");
            var sd2 = await conn.Rows("SELECT doc_hash,locked FROM proj.signed_docs WHERE doc_ref=@d AND doc_version=@v", ("d", Ps("docRef")), ("v", Ps("docVersion")));
            if (sd2.Count > 0 && (bool)sd2[0]["locked"]! && Pg.S(sd2[0]["doc_hash"]) != Ps("docHash"))
                throw new GuardException("DocLocked", "文件已锁定：与已签署版本哈希不符，禁止盖章（版本留存）");
            return;
        }
        if (t == "SignatureRecorded")
        {
            var m = Ps("method");
            var sigEvCount = (d.Evidence as JsonArray)?.Count ?? 0;
            switch (m)
            {
                case "InternalConfirm":
                    if (!Pb("opVerified")) throw new GuardException("OpSecretRequired", "普通内部确认须操作密码二次认证");
                    break;
                case "Handwrite":
                    if (Ps("signatureHash") == "" || sigEvCount == 0) throw new GuardException("NoEvidence", "手写签名须附签名图依据");
                    break;
                case "PrintImage":
                    if (!Pb("consent")) throw new GuardException("ConsentRequired", "指印图像属生物识别敏感个人信息：须明确告知用途并取得单独同意后方可采集");
                    if (sigEvCount == 0) throw new GuardException("NoEvidence", "数字指印须附指印图像依据");
                    break;
                case "PrintMark":
                    if (!Pb("consent")) throw new GuardException("ConsentRequired", "数字指印标记须明确告知用途并取得单独同意（屏幕按压为符号性标记，非指纹纹路）");
                    if (sigEvCount == 0) throw new GuardException("NoEvidence", "数字指印标记须附标记图依据");
                    break;
                case "PaperPrint":
                    if (sigEvCount == 0) throw new GuardException("NoEvidence", "纸面手印须附拍照/扫描归档依据");
                    break;
                case "LocalBio":
                    if (!Pb("bioVerified")) throw new GuardException("BioVerifyRequired", "本地生物验证须先经 Passkey 断言服务端验签通过");
                    break;
                case "ReliableESign":
                    if (Ps("certRef") == "") throw new GuardException("CertRequired", "正式电子签名须关联具备资质的第三方认证服务证书（接口预留，当前仅证书留痕）");
                    if (!EquiLedger.Engine.SignProvider.Configured) throw new GuardException("EsignNotConfigured", "可靠电子签名须配置第三方签章服务（EQUI_ESIGN_PROVIDER/API_BASE/APP_ID/APP_SECRET），当前未接入");
                    if (!Ps("certRef").StartsWith("esign:")) throw new GuardException("EsignEvidenceMissing", "可靠电子签名须先经 /api/esign/sign 取得服务商签署流与存证号写入 certRef（格式 esign:服务商:flowId:evidence）");
                    break;
                case "CompanySeal":
                    throw new GuardException("RoleDenied", "公司电子盖章须走印章使用审批流程（SealStamped），不得直接留痕");
                default:
                    throw new GuardException("UnknownType", "未知签署方式");
            }
            // 1.7.1 两条路线：正式法律文件签署须文件哈希（完整性校验）+ 签署后锁定（多人签署须同哈希）
            var route = Ps("route") != "" ? Ps("route") : (Ps("docType") is "Resolution" or "SealUsage" ? "Formal" : "Internal");
            if (route == "Formal")
            {
                if (Ps("docHash") == "") throw new GuardException("BadParams", "正式路线签署须上传文件取得哈希：用于完整性校验与签署后锁定");
                var sd = await conn.Rows("SELECT doc_hash,locked FROM proj.signed_docs WHERE doc_ref=@d AND doc_version=@v", ("d", Ps("docRef")), ("v", Ps("docVersion")));
                if (sd.Count > 0 && (bool)sd[0]["locked"]! && Pg.S(sd[0]["doc_hash"]) != Ps("docHash"))
                    throw new GuardException("DocLocked", "文件已锁定：与已签署版本哈希不符，禁止改签（版本留存）");
            }
            return;
        }
        if (t is "PasskeyRegistered" or "PasskeyRemoved")
        {
            if (Ps("userId") != "" && Ps("userId") != caller.UserId) throw new GuardException("RoleDenied", "Passkey 凭据仅限本人管理");
            return;
        }
        if (t == "ResetInvited")
        {
            if (caller.Role != "Operator") throw new GuardException("RoleDenied", "仅操作员可发起重置/激活邀请（只能发链接，不能获知密码）");
            return;
        }
        if (t == "ContractAccessed")
        {
            var cid = Ps("contractId");
            var rows = await conn.Rows("SELECT secrecy,parties FROM proj.contracts WHERE contract_id=@c", ("c", cid));
            if (rows.Count == 0) throw new GuardException("NotFound", "合同不存在");
            var secrecy = Pg.S(rows[0]["secrecy"]);
            if (secrecy == "Private")
            {
                var parties = Pg.J(rows[0]["parties"]).ToJsonString();
                var isParty = caller.PartyId != null && parties.Contains(caller.PartyId);
                var dualAuth = p["dualAuthorized"]?.GetValue<bool>() == true; // 监事调查/司法导出双授权
                if (!isParty && !(caller.Role == "Supervisor" && dualAuth))
                    throw new GuardException("PrivateContract", "私密协议仅签署当事人可查；监事调查/司法导出需双授权且访问留痕");
            }
            return;
        }
        if (t == "ReportInvestigated")
        {
            // 调查取证：监事或操作员（高层共同监督）；须附调查依据
            if (caller.Role != "Supervisor" && caller.Role != "Operator") throw new GuardException("RoleDenied", "举报调查权归监事/操作员（高层共同监督）");
            if (string.IsNullOrWhiteSpace(Ps("findings"))) throw new GuardException("BadParams", "调查结论必填");
            if ((d.Evidence as JsonArray)?.Count is null or 0) throw new GuardException("NoEvidence", "调查取证须附依据");
            return;
        }
        if (caller.Role != "Operator")
            throw new GuardException("NotOperator", "单一授权操作员模式：非操作员的一切写请求拒绝（决策在会议、计算在引擎、执行在一人）");

        // ---- 依据（P4）----
        var evCount = (d.Evidence as JsonArray)?.Count ?? 0;
        if (t != "EvidenceUploaded" && evCount == 0)
            throw new GuardException("NoEvidence", "缺少依据附件，事件不生效（P4：凡变更必有依据）");

        // ---- 期间锁定 ----
        var period = p["period"]?.GetValue<string>();
        if (period != null && Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.period_locks WHERE period=@p", ("p", period))) > 0)
            throw new GuardException("PeriodLocked", $"期间 {period} 已结账锁定，只能做当期更正事件（红字冲销）");

        // ---- 决议 / 例行授权 ----
        if (StrictResolution.Contains(t) || RoutineOrResolution.Contains(t))
        {
            var usedRoutine = false;
            if (d.ResolutionNo is null && RoutineOrResolution.Contains(t))
            {
                usedRoutine = await CheckRoutineAuth(conn, t, Pd("amount"), caller);
                if (usedRoutine) d.Payload["routineCategory"] = RoutineCategory[t];
            }
            if (!usedRoutine)
            {
                if (string.IsNullOrEmpty(d.ResolutionNo))
                    throw new GuardException("NoResolution", "无决议，不提交：写操作必须绑定有效决议编号（或例行授权额度内）");
                var rr = await conn.Rows("SELECT * FROM proj.resolutions WHERE resolution_no=@r", ("r", d.ResolutionNo));
                if (rr.Count == 0) throw new GuardException("NoResolution", "决议编号不存在");
                var res = rr[0];
                if (!(bool)res["passed"]!) throw new GuardException("ResolutionNotPassed", "决议未通过，不得执行");
                if ((bool)res["consumed"]!) throw new GuardException("ResolutionConsumed", "决议已被消费（一次决议一次执行），不得重复使用");
                var kind = Pg.S(res["kind"]);
                if (AllowedResolutionKinds.TryGetValue(t, out var allowed) && !allowed.Contains(kind) && kind != "General")
                    throw new GuardException("ResolutionKind", $"决议类型 {kind} 不适用于 {t}（需 {string.Join("/", allowed)}）");
                if (AllowedResolutionKinds.TryGetValue(t, out var a2) && kind == "General" && StrictResolution.Contains(t) && t != "ShareholderDeceased")
                    throw new GuardException("ResolutionKind", "关键操作不接受通用决议，必须专项决议");
                // 决议一致性比对：决议说涨薪到8000，录成9000 → 直接拒绝
                var resParams = (JsonObject)Pg.J(res["params"]);
                CompareConsistency(resParams, p, "");
            }
        }
        else if (!ExecutionOrCollection.Contains(t) && t != "CompanyFounded")
        {
            throw new GuardException("UnknownType", $"事件类型 {t} 未在治理协议注册");
        }

        // ---- 事件专项守卫 ----
        switch (t)
        {
            case "CapitalPaidIn":
                {
                    var cap = await CapRow(conn, Ps("partyId"));
                    if (cap is null) throw new GuardException("NoPosition", "股东不存在");
                    if (Pd("amount") <= 0 || Pd("amount") > Pg.D(cap["subscribed"]) - Pg.D(cap["paid_in"]))
                        throw new GuardException("AmountMismatch", "实缴金额超过认缴余额");
                    break;
                }
            case "PayrollPaid":
                {
                    var payPeriod = Ps("period");
                    var payRuns = await conn.Rows("SELECT status,totals FROM proj.payroll_runs WHERE period=@p", ("p", payPeriod));
                    if (payRuns.Count == 0) throw new GuardException("NoRun", "该期间尚未算薪，先提交 PayrollRun");
                    if (Pg.S(payRuns[0]["status"]) != "Calculated") throw new GuardException("AlreadyPaid", "该期间已确认发放，不可重复确认");
                    var payNet = decimal.TryParse(Pg.J(payRuns[0]["totals"])["net"]?.ToString(), out var pn) ? pn : 0m;
                    if (Pd("totalAmount") != payNet) throw new GuardException("AmountMismatch", $"确认金额须等于实发合计 {payNet}（与银行回单一致才入链）");
                    break;
                }
            case "FixedAssetAcquired":
                if (Pd("cost") <= 0 || Pd("lifeMonths") <= 0 || Pd("residualRate") < 0 || Pd("residualRate") >= 1) throw new GuardException("BadParams", "成本/折旧月数须为正，残值率∈[0,1)");
                if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.fixed_assets WHERE asset_id=@i", ("i", Ps("assetId")))) > 0) throw new GuardException("Duplicate", "资产卡片已存在");
                break;
            case "FixedAssetDepreciationRun":
                if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.depreciation_runs WHERE period=@p", ("p", Ps("period")))) > 0) throw new GuardException("AlreadyRun", "该期间折旧已计提");
                break;
            case "FixedAssetDisposed":
                {
                    var fa = await conn.Rows("SELECT status FROM proj.fixed_assets WHERE asset_id=@i", ("i", Ps("assetId")));
                    if (fa.Count == 0) throw new GuardException("NoAsset", "资产卡片不存在");
                    if (Pg.S(fa[0]["status"]) == "Disposed") throw new GuardException("AlreadyDisposed", "已处置");
                    if (Pd("proceeds") < 0) throw new GuardException("BadParams", "处置收款不能为负");
                    break;
                }
            case "StockReceived":
                if (Pd("qty") <= 0 || Pd("unitCost") < 0) throw new GuardException("BadParams", "数量须为正、单位成本非负");
                if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.materials WHERE material_id=@i", ("i", Ps("materialId")))) == 0) throw new GuardException("NoMaterial", "物料主数据不存在");
                break;
            case "StockIssued":
                {
                    if (Pd("qty") <= 0) throw new GuardException("BadParams", "出库数量须为正");
                    var sb = await conn.Rows("SELECT qty FROM proj.stock_balances WHERE material_id=@m AND warehouse=@w", ("m", Ps("materialId")), ("w", Ps("warehouse")));
                    if (sb.Count == 0 || Pg.D(sb[0]["qty"]) < Pd("qty")) throw new GuardException("InsufficientStock", "库存不足");
                    break;
                }
            case "SalesOrderConfirmed":
                // 2.0.0 销售成本配比：填了物料/仓库/数量即同步出库结转成本，库存不足拒绝
                if (Ps("materialId") != "")
                {
                    var sb2 = await conn.Rows("SELECT qty FROM proj.stock_balances WHERE material_id=@m AND warehouse=@w", ("m", Ps("materialId")), ("w", Ps("warehouse")));
                    if (sb2.Count == 0 || Pg.D(sb2[0]["qty"]) < Pd("qty")) throw new GuardException("InsufficientStock", "销售出库库存不足（物料/仓库/数量填写有误，或留空不结转成本）");
                }
                goto case "RevenueRecorded";
            case "RevenueRecorded":
                // 2.3.0 一般纳税人销售必须带销项税率（13/9/6/0），小规模无需
                {
                    var vtG = await conn.Scalar("SELECT vat_taxpayer_type FROM proj.company WHERE id=1");
                    if (Pg.S(vtG) == "General" && (!p.ContainsKey("taxRate") || Pd("taxRate") is not (0.13m or 0.09m or 0.06m or 0m)))
                        throw new GuardException("BadParams", "一般纳税人销售/收入须选销项税率 13%/9%/6%/0%");
                }
                break;
            case "CompanyTaxProfileSet":
                if (Ps("regionZone") != "" && Ps("regionZone") is not ("Urban" or "CountyTown" or "Other")) throw new GuardException("BadParams", "地区档须为 Urban/CountyTown/Other");
                if (Ps("vatTaxpayerType") != "" && Ps("vatTaxpayerType") is not ("SmallScale" or "General")) throw new GuardException("BadParams", "纳税人身份须为 SmallScale/General");
                if (Ps("vatPeriod") != "" && Ps("vatPeriod") is not ("Month" or "Quarter")) throw new GuardException("BadParams", "申报期须为 Month/Quarter");
                if (Ps("accountingStandard") != "" && Ps("accountingStandard") is not ("SmallEnterprise" or "Enterprise")) throw new GuardException("BadParams", "会计准则须为 SmallEnterprise（小企业）/Enterprise（企业）");
                if (p.ContainsKey("invoiceQuota") && Pd("invoiceQuota") < 0) throw new GuardException("BadParams", "开票额度不能为负");
                break;
            case "VatGeneralDeclared":
                if (!System.Text.RegularExpressions.Regex.IsMatch(Ps("period"), @"^\d{4}-\d{2}$")) throw new GuardException("BadParams", "期间格式 YYYY-MM");
                if (Pg.S(await conn.Scalar("SELECT vat_taxpayer_type FROM proj.company WHERE id=1")) != "General")
                    throw new GuardException("BadParams", "仅一般纳税人可结算销项进项留抵；小规模走月度销售额口径");
                break;
            case "InvoiceRegistered":
                {
                    if (Ps("direction") is not ("Output" or "Input")) throw new GuardException("BadParams", "发票方向须为 Output（销项）/Input（进项）");
                    if (Ps("invoiceNo") == "") throw new GuardException("BadParams", "发票号码必填");
                    if (Pd("amount") < 0 || Pd("taxAmount") < 0) throw new GuardException("BadParams", "金额与税额不能为负（红冲走 InvoiceRedFlushed）");
                    var rate = Pd("taxRate");
                    if (rate < 0 || rate > 0.13m) throw new GuardException("BadParams", "税率须在 0–13% 之间");
                    if (rate > 0 && Math.Abs(Pd("taxAmount") - Pd("amount") * rate) > 0.02m) throw new GuardException("BadParams", "税额与金额×税率不符（差超2分）");
                    if (!DateOnly.TryParse(Ps("issuedOn"), out _)) throw new GuardException("BadParams", "开票日期必填 YYYY-MM-DD");
                    if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.invoices WHERE invoice_no=@n", ("n", Ps("invoiceNo")))) > 0)
                        throw new GuardException("Duplicate", "发票号码已登记，重复录入拦截");
                    break;
                }
            case "InvoiceVerified":
                {
                    if (Ps("verifyStatus") is not ("Verified" or "Failed")) throw new GuardException("BadParams", "验真结论须为 Verified/Failed");
                    if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.invoices WHERE invoice_id=@i", ("i", Ps("invoiceId")))) == 0)
                        throw new GuardException("NoInvoice", "发票不存在");
                    break;
                }
            case "InvoiceUsageConfirmed":
                {
                    var iv = await conn.Rows("SELECT direction,status FROM proj.invoices WHERE invoice_id=@i", ("i", Ps("invoiceId")));
                    if (iv.Count == 0) throw new GuardException("NoInvoice", "发票不存在");
                    if (Pg.S(iv[0]["direction"]) != "Input") throw new GuardException("BadParams", "仅进项发票可做用途确认");
                    if (Pg.S(iv[0]["status"]) is "RedFlushed" or "TransferredOut") throw new GuardException("BadStatus", "已红冲/已转出发票不得确认用途");
                    if (Pg.S(await conn.Scalar("SELECT vat_taxpayer_type FROM proj.company WHERE id=1")) != "General")
                        throw new GuardException("BadParams", "小规模纳税人无抵扣勾选，用途确认仅一般纳税人");
                    break;
                }
            case "InvoiceRedFlushed":
                {
                    var bl = await conn.Rows("SELECT invoice_no,status FROM proj.invoices WHERE invoice_id=@i", ("i", Ps("blueId")));
                    if (bl.Count == 0) throw new GuardException("NoInvoice", "原蓝票不存在");
                    if (Pg.S(bl[0]["status"]) == "RedFlushed") throw new GuardException("BadStatus", "该蓝票已红冲，不得重复");
                    if (Ps("redInvoiceNo") == "" || Ps("redInvoiceNo") == Pg.S(bl[0]["invoice_no"])) throw new GuardException("BadParams", "红字发票号码必填且不得与原票同号");
                    if (Ps("reason") == "") throw new GuardException("BadParams", "红冲原因必填（销货退回/开票有误/服务中止/销售折让）");
                    break;
                }
            case "InvoiceRedConfirmed":
                {
                    var rd = await conn.Rows("SELECT confirm_status,confirm_deadline FROM proj.invoices WHERE invoice_id=@i", ("i", Ps("blueId") + "-R"));
                    if (rd.Count == 0) throw new GuardException("NoInvoice", "红字票不存在");
                    if (Pg.S(rd[0]["confirm_status"]) != "WaitingConfirm") throw new GuardException("BadStatus", "仅待确认状态可录入确认单编号");
                    if (rd[0]["confirm_deadline"] != DBNull.Value && Convert.ToDateTime(rd[0]["confirm_deadline"]) < DateTime.UtcNow)
                        throw new GuardException("Expired", "红字确认单超72小时未确认已自动撤销，须重新发起红冲");
                    if (Ps("confirmNo") == "") throw new GuardException("BadParams", "确认单编号必填");
                    break;
                }
            case "ComplianceFiled":
                if (Ps("kind") is not ("AnnualReport" or "BeneficialOwner" or "Publicity" or "TaxRegistration" or "SocialInsurance" or "ForeignInvestReport" or "Dormancy"))
                    throw new GuardException("BadParams", "备案类别须为：年报/受益所有人/公示/税务登记/社保/外商投资报告/歇业");
                break;
            case "CapitalCallIssued":
                {
                    if (Pd("amount") <= 0) throw new GuardException("BadParams", "催缴金额须为正");
                    if (Pd("graceDays") < 60) throw new GuardException("GraceTooShort", "催缴宽限期不得少于60日（公司法第五十二条）");
                    var cp = await conn.Rows("SELECT subscribed,paid_in FROM proj.cap_positions WHERE cap_version=(SELECT MAX(version) FROM proj.cap_versions) AND party_id=@p", ("p", Ps("partyId")));
                    if (cp.Count == 0 || Pg.D(cp[0]["subscribed"]) <= Pg.D(cp[0]["paid_in"]))
                        throw new GuardException("BadParams", "催缴对象须为存在未缴出资的股东");
                    break;
                }
            case "CapitalCallForfeited":
                {
                    var cc = await conn.Rows("SELECT status,grace_deadline FROM proj.capital_calls WHERE call_id=@i", ("i", Ps("callId")));
                    if (cc.Count == 0) throw new GuardException("NoCall", "催缴书不存在");
                    if (Pg.S(cc[0]["status"]) != "Called") throw new GuardException("BadStatus", "仅催缴中状态可决议失权");
                    if (DateOnly.FromDateTime(DateTime.UtcNow) <= Pg.Date(cc[0]["grace_deadline"]))
                        throw new GuardException("GraceNotEnded", "宽限期未届满不得失权（公司法第五十二条）");
                    break;
                }
            case "CompanyDormant":
                {
                    if (!DateOnly.TryParse(Ps("dormantUntil"), out var du)) throw new GuardException("BadParams", "歇业截止日必填 YYYY-MM-DD");
                    if (du > DateOnly.FromDateTime(DateTime.UtcNow).AddYears(3)) throw new GuardException("BadParams", "歇业单次不得超过3年（市场主体登记管理条例实施细则）");
                    break;
                }
            case "CompanyResume": break;
            case "ContractTemplateSaved":
                {
                    if (Ps("category") is not ("Labor" or "Service" or "Sales" or "Purchase" or "Lease" or "NDA" or "Custom"))
                        throw new GuardException("BadParams", "模板类别须为：劳动合同/劳务协议/销售/采购/租赁/保密/自定义");
                    if (Ps("body") == "") throw new GuardException("BadParams", "模板正文必填");
                    if (Ps("category") == "Labor" && (!Ps("body").Contains("社会保险") || !Ps("body").Contains("劳动报酬") || !Ps("body").Contains("合同期限")))
                        throw new GuardException("InvalidClause", "劳动合同模板缺必备条款：合同期限/劳动报酬/社会保险（劳动合同法第十七条）");
                    break;
                }
            case "EquityModeSet":
                {
                    if (Ps("mode") is not ("Percent" or "Absolute")) throw new GuardException("BadParams", "股权计量模式须为 Percent（百分比）/Absolute（绝对值）");
                    if (Ps("mode") == "Absolute")
                    {
                        var map = p["absolute"] as JsonObject;
                        if (map == null || map.Count == 0) throw new GuardException("BadParams", "绝对值模式须附各股东分红金额表");
                        foreach (var kv in map) if (kv.Value is not JsonValue jv || !jv.TryGetValue(out decimal dv) || dv < 0)
                            throw new GuardException("BadParams", "绝对值金额须为非负数字");
                    }
                    break;
                }
            case "TaxPolicyFetched":
                if (Ps("kind") is not ("CIT" or "Surcharge")) throw new GuardException("BadParams", "政策类别须为 CIT（企业所得税）/Surcharge（附加税费）");
                if (Ps("title") == "" || Ps("sourceUrl") == "") throw new GuardException("BadParams", "政策标题与原文链接必填（抓取留痕）");
                break;
            case "TaxPolicyActivated":
                {
                    var tp = await conn.Rows("SELECT status FROM proj.tax_policies WHERE policy_id=@i", ("i", Ps("policyId")));
                    if (tp.Count == 0) throw new GuardException("NoPolicy", "政策草稿不存在（先抓取录入）");
                    if (Pg.S(tp[0]["status"]) != "Draft") throw new GuardException("BadStatus", "仅草稿可审核生效（已生效的走新版本替代）");
                    break;
                }
            case "DonationMade":
                if (Pd("amount") <= 0) throw new GuardException("BadParams", "捐赠金额须为正");
                if (Ps("recipient") == "") throw new GuardException("BadParams", "受赠方必填");
                if (Ps("channel") is not ("PublicWelfareOrg" or "Government" or "Direct")) throw new GuardException("BadParams", "捐赠渠道须为：公益性社会组织/政府机关/直接捐赠");
                if (Ps("donatedOn") == "") throw new GuardException("BadParams", "捐赠日期必填（YYYY-MM-DD）");
                break;
            case "CollectionReceived":
                // 2.0.1 销售到收款闭环：回款不得超订单金额（多收/预收须另立订单或决议载明）
                {
                    if (Pd("amount") <= 0) throw new GuardException("BadParams", "回款金额须为正");
                    var so = await conn.Rows("SELECT amount,collected FROM proj.sales_orders WHERE order_id=@o", ("o", Ps("orderId")));
                    if (so.Count == 0) throw new GuardException("NoOrder", "销售订单不存在");
                    if (Pg.D(so[0]["collected"]) + Pd("amount") > Pg.D(so[0]["amount"]))
                        throw new GuardException("OverCollection", $"回款累计超过订单金额（未收余额 {Pg.D(so[0]["amount"]) - Pg.D(so[0]["collected"])}）");
                    break;
                }
            case "StockCounted":
                if (Pd("countedQty") < 0) throw new GuardException("BadParams", "盘点数量非负");
                break;
            case "ProductionCompleted":
                {
                    var po = await conn.Rows("SELECT status,qty,completed_qty,bom FROM proj.production_orders WHERE order_no=@o", ("o", Ps("orderNo")));
                    if (po.Count == 0) throw new GuardException("NoOrder", "生产订单不存在");
                    if (Pg.S(po[0]["status"]) != "Open") throw new GuardException("OrderClosed", "订单已关闭");
                    var cq = Pd("completedQty");
                    if (cq <= 0 || cq > Pg.D(po[0]["qty"]) - Pg.D(po[0]["completed_qty"])) throw new GuardException("BadParams", "完工数量超过订单剩余");
                    foreach (var bl in Pg.J(po[0]["bom"]) as JsonArray ?? new JsonArray())
                    {
                        var need = Convert.ToDecimal(bl!["qtyPer"]!.ToString()) * cq;
                        var have = Convert.ToDecimal(await conn.Scalar("SELECT COALESCE(SUM(qty),0) FROM proj.stock_balances WHERE material_id=@m", ("m", bl["materialId"]!.GetValue<string>())));
                        if (have < need) throw new GuardException("InsufficientStock", $"物料 {bl["materialId"]} 不足以满足 BOM 领料");
                    }
                    break;
                }
            case "PurchaseRequested":
                {
                    var items = p["items"] as JsonArray;
                    if (items is null || items.Count == 0) throw new GuardException("BadParams", "采购明细不能为空");
                    foreach (var it in items) if (Convert.ToDecimal(it!["qty"]!.ToString()) <= 0) throw new GuardException("BadParams", "采购数量须为正");
                    break;
                }
            case "PurchaseApproved":
                {
                    var rq = await conn.Rows("SELECT status FROM proj.purchase_requests WHERE req_no=@r", ("r", Ps("reqNo")));
                    if (rq.Count == 0) throw new GuardException("NoRequest", "采购申请不存在");
                    if (Pg.S(rq[0]["status"]) != "Requested") throw new GuardException("AlreadyApproved", "申请已审批");
                    if (Pd("approvedAmount") <= 0) throw new GuardException("BadParams", "授权额度须为正");
                    break;
                }
            case "PurchaseOrderCreated":
                {
                    var rq = await conn.Rows("SELECT status FROM proj.purchase_requests WHERE req_no=@r", ("r", Ps("reqNo")));
                    if (rq.Count == 0 || Pg.S(rq[0]["status"]) != "Approved") throw new GuardException("NotApproved", "采购申请未经决议批准，不得下单");
                    if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.purchase_orders WHERE po_no=@p", ("p", Ps("poNo")))) > 0) throw new GuardException("Duplicate", "订单号已存在");
                    var items = p["items"] as JsonArray;
                    if (items is null || items.Count == 0) throw new GuardException("BadParams", "订单明细不能为空");
                    break;
                }
            case "PurchaseDelivered":
                {
                    var po = await conn.Rows("SELECT status FROM proj.purchase_orders WHERE po_no=@p", ("p", Ps("poNo")));
                    if (po.Count == 0) throw new GuardException("NoOrder", "采购订单不存在");
                    if (Pg.S(po[0]["status"]) != "Open") throw new GuardException("OrderState", "订单状态不允许交货");
                    if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.purchase_deliveries WHERE delivery_no=@d", ("d", Ps("deliveryNo")))) > 0) throw new GuardException("Duplicate", "交货单号已存在");
                    break;
                }
            case "PurchaseInspected":
                {
                    var dl = await conn.Rows("SELECT items FROM proj.purchase_deliveries WHERE delivery_no=@d", ("d", Ps("deliveryNo")));
                    if (dl.Count == 0) throw new GuardException("NoDelivery", "交货单不存在");
                    if (string.IsNullOrEmpty(Ps("inspector"))) throw new GuardException("BadParams", "验收人必填");
                    var delivered = new Dictionary<string, decimal>();
                    foreach (var it in Pg.J(dl[0]["items"]) as JsonArray ?? new JsonArray())
                        delivered[it!["materialId"]!.GetValue<string>()] = Convert.ToDecimal(it["qty"]!.ToString());
                    foreach (var key in new[] { "accepted", "rejected" })
                        foreach (var it in p[key] as JsonArray ?? new JsonArray())
                        {
                            var mid = it!["materialId"]!.GetValue<string>();
                            var q = Convert.ToDecimal(it["qty"]!.ToString());
                            if (q < 0) throw new GuardException("BadParams", "验收数量非负");
                            delivered[mid] = (delivered.TryGetValue(mid, out var left) ? left : 0) - q;
                            if (delivered[mid] < 0) throw new GuardException("OverAccepted", $"验收+拒收超过交货数量：{mid}");
                        }
                    break;
                }
            case "PurchasePaymentApproved":
            case "PurchasePaid":
                {
                    var po = await conn.Rows("SELECT status,paid_amount FROM proj.purchase_orders WHERE po_no=@p", ("p", Ps("poNo")));
                    if (po.Count == 0) throw new GuardException("NoOrder", "采购订单不存在");
                    if (t == "PurchasePaid")
                    {
                        if (string.IsNullOrEmpty(d.ResolutionNo)) throw new GuardException("NeedResolution", "采购支付必须挂付款审批决议");
                        if (Pg.S(po[0]["status"]) == "Closed") throw new GuardException("OrderClosed", "订单已结清");
                    }
                    else if (Pg.S(po[0]["status"]) != "Inspected") throw new GuardException("OrderState", "未验收不得审批付款");
                    decimal acceptedValue = 0;
                    var ins = await conn.Rows("SELECT accepted FROM proj.purchase_inspections WHERE po_no=@p", ("p", Ps("poNo")));
                    foreach (var i in ins)
                        foreach (var it in Pg.J(i["accepted"]) as JsonArray ?? new JsonArray())
                        {
                            var q = Convert.ToDecimal(it!["qty"]!.ToString()); var u = Convert.ToDecimal(it["unitPrice"]!.ToString());
                            var r = it["taxRate"] is null ? 0m : Convert.ToDecimal(it["taxRate"]!.ToString());
                            acceptedValue += Math.Round(q * u, 2) + Math.Round(Math.Round(q * u, 2) * r, 2);
                        }
                    var outstanding = acceptedValue - Pg.D(po[0]["paid_amount"]);
                    if (Pd("amount") <= 0 || Pd("amount") > outstanding) throw new GuardException("AmountExceed", $"支付金额须∈(0, 未付应付 {outstanding}]");
                    break;
                }
            case "LoanReceived":
                if (Pd("principal") <= 0 || Pd("annualRate") < 0 || Pd("termMonths") <= 0) throw new GuardException("BadParams", "本金/期数须为正、利率非负");
                if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.loans WHERE loan_id=@i", ("i", Ps("loanId")))) > 0) throw new GuardException("Duplicate", "借款编号已存在");
                break;
            case "LoanInterestAccrued":
                {
                    var ln = await conn.Rows("SELECT status,outstanding_principal,annual_rate FROM proj.loans WHERE loan_id=@i", ("i", Ps("loanId")));
                    if (ln.Count == 0) throw new GuardException("NoLoan", "借款不存在");
                    if (Pg.S(ln[0]["status"]) != "Active") throw new GuardException("LoanClosed", "借款已结清");
                    if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.loan_interest WHERE loan_id=@i AND period=@p", ("i", Ps("loanId")), ("p", Ps("period")))) > 0) throw new GuardException("AlreadyAccrued", "该期利息已计提");
                    var expect = Math.Round(Pg.D(ln[0]["outstanding_principal"]) * Pg.D(ln[0]["annual_rate"]) / 12, 2);
                    if (Pd("amount") != expect) throw new GuardException("AmountMismatch", $"利息须等于 剩余本金×年利率÷12 = {expect}");
                    break;
                }
            case "LoanRepaid":
                {
                    var ln = await conn.Rows("SELECT outstanding_principal,accrued_interest FROM proj.loans WHERE loan_id=@i", ("i", Ps("loanId")));
                    if (ln.Count == 0) throw new GuardException("NoLoan", "借款不存在");
                    var pp = Pd("principalPart"); var ip = Pd("interestPart");
                    if (pp < 0 || ip < 0 || pp + ip <= 0) throw new GuardException("BadParams", "还本付息金额非负且合计为正");
                    if (pp > Pg.D(ln[0]["outstanding_principal"])) throw new GuardException("AmountExceed", "还本超过剩余本金");
                    if (ip > Pg.D(ln[0]["accrued_interest"])) throw new GuardException("AmountExceed", "付息超过已计提未付利息");
                    break;
                }
            case "TaxReturnFiled":
                {
                    if (Ps("kind") is not ("VAT" or "Surcharge" or "CIT" or "IIT")) throw new GuardException("BadParams", "税种须为 VAT/Surcharge/CIT/IIT");
                    if (Pd("amount") < 0) throw new GuardException("BadParams", "税额非负");
                    if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.tax_returns WHERE period=@p AND kind=@k", ("p", Ps("period")), ("k", Ps("kind")))) > 0) throw new GuardException("AlreadyFiled", "该期该税种已申报");
                    break;
                }
            case "TaxPaid":
                {
                    var tr = await conn.Rows("SELECT status,amount FROM proj.tax_returns WHERE period=@p AND kind=@k", ("p", Ps("period")), ("k", Ps("kind")));
                    if (tr.Count == 0) throw new GuardException("NoReturn", "先申报后缴纳");
                    if (Pg.S(tr[0]["status"]) != "Filed") throw new GuardException("AlreadyPaid", "已缴纳");
                    if (Pd("amount") != Pg.D(tr[0]["amount"])) throw new GuardException("AmountMismatch", "缴纳金额须等于申报额");
                    break;
                }
            case "NotifyGroupConfigured":
                {
                    if (!EquiLedger.Engine.NotifyPolicy.GroupKinds.Contains(Ps("kind"))) throw new GuardException("BadParams", "群类型须为 company/board/shareholder/supervisor/department/staff");
                    if (!Ps("webhook").StartsWith("https://")) throw new GuardException("BadParams", "webhook 须为 https 地址（企业微信/钉钉/飞书群机器人）");
                    if (p["bindings"] is not JsonArray) throw new GuardException("BadParams", "bindings 须为事件类型数组");
                    break;
                }
            case "EmployeeShareSubscription":
                {
                    var em = await conn.Rows("SELECT party_id,leave_date FROM proj.employees WHERE employee_id=@i", ("i", Ps("employeeId")));
                    if (em.Count == 0) throw new GuardException("NoEmployee", "员工不存在");
                    if (em[0]["leave_date"] is not null and not DBNull) throw new GuardException("EmployeeLeft", "离职员工不得入股");
                    if (Pd("subscribed") <= 0 && (p["targetRatio"] is null || Pd("targetRatio") <= 0 || Pd("targetRatio") >= 1)) throw new GuardException("BadParams", "须填认缴额 subscribed 或目标比例 targetRatio(0,1)");
                    break;
                }
            case "EmployeeShareGranted":
                {
                    var em = await conn.Rows("SELECT party_id,leave_date FROM proj.employees WHERE employee_id=@i", ("i", Ps("employeeId")));
                    if (em.Count == 0) throw new GuardException("NoEmployee", "员工不存在");
                    if (em[0]["leave_date"] is not null and not DBNull) throw new GuardException("EmployeeLeft", "离职员工不得分股");
                    var cap = Pd("capitalAmount");
                    if (cap <= 0) throw new GuardException("BadParams", "分股额度须为正");
                    var src = Ps("source");
                    if (src == "ShareholderGift")
                    {
                        var have = Convert.ToDecimal(await conn.Scalar("SELECT COALESCE(subscribed,0) FROM proj.cap_positions WHERE party_id=@f AND cap_version=(SELECT MAX(version) FROM proj.cap_versions)", ("f", Ps("fromParty"))));
                        if (have < cap) throw new GuardException("InsufficientShares", $"赠与股东持股不足（{have} < {cap}）");
                    }
                    else if (src == "CapitalReserve")
                    {
                        var reserve = Convert.ToDecimal(await conn.Scalar("SELECT COALESCE(SUM(credit-debit),0) FROM proj.ledger WHERE account='CapitalReserve'"));
                        if (reserve < cap) throw new GuardException("InsufficientReserve", $"资本公积余额不足（{reserve} < {cap}）");
                    }
                    else throw new GuardException("BadParams", "source 须为 CapitalReserve 或 ShareholderGift");
                    break;
                }
            case "ReportClosed":
                {
                    var rp = await conn.Rows("SELECT status FROM proj.reports WHERE report_id=@r", ("r", Ps("reportId")));
                    if (rp.Count == 0) throw new GuardException("NoReport", "举报不存在");
                    if (Pg.S(rp[0]["status"]) == "Closed") throw new GuardException("AlreadyClosed", "举报已办结");
                    if (Ps("outcome") is not ("Substantiated" or "PartiallySubstantiated" or "Unsubstantiated")) throw new GuardException("BadParams", "结论须为 Substantiated/PartiallySubstantiated/Unsubstantiated");
                    if (Ps("severity") is not ("General" or "Serious")) throw new GuardException("BadParams", "情节须为 General/Serious（严重者可群通告）");
                    break;
                }
            case "ReportFiled":
                {
                    // 举报处理：操作员（铁面判官）登记监管邮箱转来的材料；被举报≠违规，须调查取证
                    if (Ps("category") is not ("Embezzlement" or "Fraud" or "RelatedPartyTransfer" or "ConflictOfInterest" or "AbuseOfPower" or "Other"))
                        throw new GuardException("BadParams", "举报类别须为 Embezzlement/Fraud/RelatedPartyTransfer/ConflictOfInterest/AbuseOfPower/Other");
                    if (string.IsNullOrWhiteSpace(Ps("description"))) throw new GuardException("BadParams", "举报描述必填");
                    if (string.IsNullOrWhiteSpace(Ps("target"))) throw new GuardException("BadParams", "被举报对象必填");
                    if (Ps("source") is not ("Mailbox" or "Other")) throw new GuardException("BadParams", "来源须为 Mailbox（监管邮箱）或 Other");
                    break;
                }
            case "SupervisionEmailSet":
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(Ps("email"), @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                        throw new GuardException("BadParams", "监管邮箱格式无效");
                    break;
                }
            case "IpRegistered":
                {
                    if (Ps("category") is not ("Patent" or "Trademark" or "Copyright" or "TechSecret" or "DataRight" or "Franchise" or "Other"))
                        throw new GuardException("BadParams", "产权类别须为 Patent/Trademark/Copyright/TechSecret/DataRight/Franchise/Other");
                    if (string.IsNullOrWhiteSpace(Ps("name")) || string.IsNullOrWhiteSpace(Ps("ownerParty"))) throw new GuardException("BadParams", "产权名称与权利人必填");
                    break;
                }
            case "IpRecordAdded":
                {
                    if (await IpRow(conn, Ps("ipId")) is null) throw new GuardException("NoIp", "产权档案不存在");
                    if (Ps("kind") is not ("Transfer" or "License" or "Pledge" or "Dispute" or "Litigation" or "Renewal" or "StatusChange" or "Other"))
                        throw new GuardException("BadParams", "记录类型须为 Transfer/License/Pledge/Dispute/Litigation/Renewal/StatusChange/Other");
                    break;
                }
            case "IpValued":
                {
                    if (await IpRow(conn, Ps("ipId")) is null) throw new GuardException("NoIp", "产权档案不存在");
                    if (Pd("appraisedValue") < 0 || string.IsNullOrWhiteSpace(Ps("appraisalReport"))) throw new GuardException("BadParams", "评估价值须非负且附评估报告引用");
                    break;
                }
            case "IpCapitalized":
                {
                    // CAS6 确认闸门：可辨认性+经济利益流入+成本可靠计量，三者缺一不得入账
                    var ip = await IpRow(conn, Ps("ipId"));
                    if (ip is null) throw new GuardException("NoIp", "产权档案不存在");
                    if (ip["linked_asset_id"] is not null and not DBNull) throw new GuardException("AlreadyLinked", "该产权已关联无形资产账簿");
                    var cr = p["criteria"] as JsonObject;
                    if (cr?["identifiable"]?.GetValue<bool>() != true || cr?["economicBenefits"]?.GetValue<bool>() != true || cr?["costReliable"]?.GetValue<bool>() != true)
                        throw new GuardException("NotRecognizable", "不满足无形资产确认条件（可辨认性/经济利益流入/成本可靠计量），产权档案保留但不得计入财务资产");
                    if (Pd("cost") <= 0 || (int)Pd("lifeMonths") <= 0) throw new GuardException("BadParams", "成本须为正且使用寿命月数须为正");
                    if (Ps("payMode") is not ("Bank" or "AP")) throw new GuardException("BadParams", "payMode 须为 Bank/AP");
                    break;
                }
            case "IpImpaired":
                {
                    var ia = await IntangibleRow(conn, Ps("assetId"));
                    if (ia is null || Pg.S(ia["status"]) != "Active") throw new GuardException("NoAsset", "无形资产不存在或已处置");
                    var book = Pg.D(ia["cost"]) - Pg.D(ia["accumulated_amort"]) - Pg.D(ia["impairment"]);
                    if (Pd("amount") <= 0 || Pd("amount") > book) throw new GuardException("AmountExceed", $"减值额须为正且不超过账面价值 {book}");
                    break;
                }
            case "IpDisposed":
                {
                    var ia = await IntangibleRow(conn, Ps("assetId"));
                    if (ia is null || Pg.S(ia["status"]) != "Active") throw new GuardException("NoAsset", "无形资产不存在或已处置");
                    if (Pd("proceeds") < 0) throw new GuardException("BadParams", "处置收入须非负");
                    break;
                }
            case "IpAmortizationRun":
                {
                    if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.amort_runs WHERE period=@p", ("p", Ps("period")))) > 0)
                        throw new GuardException("AlreadyRun", $"期间 {Ps("period")} 已摊销");
                    break;
                }
            case "EsopApplied":
                {
                    var em = await conn.Rows("SELECT leave_date FROM proj.employees WHERE employee_id=@i", ("i", Ps("employeeId")));
                    if (em.Count == 0) throw new GuardException("NoEmployee", "员工不存在");
                    if (em[0]["leave_date"] is not null and not DBNull) throw new GuardException("EmployeeLeft", "离职员工不得参与持股计划");
                    if (Ps("form") is not ("DirectTransfer" or "CapitalIncrease" or "Platform" or "Option" or "Virtual"))
                        throw new GuardException("BadParams", "形式须为 DirectTransfer/CapitalIncrease/Platform/Option/Virtual（五形式分离管理）");
                    if (Pd("quantity") <= 0 && (p["ratio"] is null || Pd("ratio") <= 0 || Pd("ratio") >= 1)) throw new GuardException("BadParams", "须填数量 quantity 或比例 ratio(0,1)");
                    break;
                }
            case "EsopReviewed":
                {
                    var pl = await EsopRow(conn, Ps("planId"));
                    if (pl is null) throw new GuardException("NoPlan", "持股计划不存在");
                    if (Pg.S(pl["status"]) != "Applied") throw new GuardException("BadStatus", "仅已申请计划可审核");
                    if (Ps("result") is not ("Approved" or "Rejected")) throw new GuardException("BadParams", "审核结果须为 Approved/Rejected");
                    if (string.IsNullOrWhiteSpace(Ps("review"))) throw new GuardException("BadParams", "审核意见必填");
                    break;
                }
            case "EsopGranted":
                {
                    var pl = await EsopRow(conn, Ps("planId"));
                    if (pl is null) throw new GuardException("NoPlan", "持股计划不存在");
                    if (Pg.S(pl["status"]) != "Reviewed") throw new GuardException("BadStatus", "计划须先通过资格审核");
                    if (string.IsNullOrWhiteSpace(Ps("confirmRef"))) throw new GuardException("NoConfirm", "须附员工确认凭据（授予不等于自动完成法律变更）");
                    var form = Pg.S(pl["form"]);
                    if (form == "DirectTransfer")
                    {
                        await RequireSignedContract(conn, Ps("contractId"), new[] { "股权类" });
                        var res = await ResolutionParams(conn, d.ResolutionNo!);
                        if (res?["preemptionWaived"]?.GetValue<bool>() != true)
                            throw new GuardException("Preemption", "受让老股须其他股东放弃优先购买权（决议载明）");
                        if (string.IsNullOrWhiteSpace(Ps("fromParty"))) throw new GuardException("BadParams", "须填出让股东 fromParty");
                    }
                    else if (form == "Platform" && string.IsNullOrWhiteSpace(Ps("platformParty") == "" ? Pg.S(pl["platform_party"]) : Ps("platformParty")))
                        throw new GuardException("BadParams", "持股平台形式须填平台股东 platformParty");
                    else if (form == "Virtual" && (Pg.D(pl["ratio"]) <= 0 || Pg.D(pl["ratio"]) >= 1))
                        throw new GuardException("BadParams", "虚拟分红权比例须在 (0,1)");
                    break;
                }
            case "EsopVested":
                {
                    var pl = await EsopRow(conn, Ps("planId"));
                    if (pl is null || Pg.S(pl["form"]) != "Option") throw new GuardException("BadForm", "仅期权计划可归属");
                    if (Pg.S(pl["status"]) != "Granted") throw new GuardException("BadStatus", "计划须已授予");
                    if (p["conditionsMet"]?.GetValue<bool>() != true) throw new GuardException("ConditionsNotMet", "归属条件未满足（服务年限/业绩等）");
                    if (Pd("quantity") <= 0 || Pd("quantity") > Pg.D(pl["granted_qty"]) - Pg.D(pl["vested_qty"])) throw new GuardException("AmountExceed", "归属数量超过未归属余额");
                    if (Pd("fairValue") < 0) throw new GuardException("BadParams", "授予日公允价值须非负");
                    break;
                }
            case "EsopExercised":
                {
                    var pl = await EsopRow(conn, Ps("planId"));
                    if (pl is null || Pg.S(pl["form"]) != "Option") throw new GuardException("BadForm", "仅期权计划可行权");
                    if (Pd("quantity") <= 0 || Pd("quantity") > Pg.D(pl["vested_qty"]) - Pg.D(pl["exercised_qty"])) throw new GuardException("AmountExceed", "行权数量超过已归属未行权余额");
                    break;
                }
            case "EsopExited":
                {
                    var pl = await EsopRow(conn, Ps("planId"));
                    if (pl is null) throw new GuardException("NoPlan", "持股计划不存在");
                    if (Pg.S(pl["status"]) == "Exited") throw new GuardException("AlreadyExited", "计划已退出");
                    if (Pg.S(pl["form"]) is "DirectTransfer" or "CapitalIncrease" && Pd("capitalAmount") <= 0) throw new GuardException("BadParams", "实股退出须填退出注册资本额 capitalAmount");
                    break;
                }
            case "VirtualDividendDeclared":
                {
                    var pl = await EsopRow(conn, Ps("planId"));
                    if (pl is null || Pg.S(pl["form"]) != "Virtual") throw new GuardException("BadForm", "仅虚拟分红权计划可宣告分红");
                    if (Pg.S(pl["status"]) != "Granted") throw new GuardException("BadStatus", "计划须已授予");
                    if (Pd("amount") <= 0) throw new GuardException("BadParams", "分红额须为正");
                    break;
                }
            case "VirtualDividendPaid":
                {
                    var vd = await conn.Rows("SELECT status,amount FROM proj.esop_virtual_dividends WHERE id=@i", ("i", Ps("dividendId")));
                    if (vd.Count == 0) throw new GuardException("NoDividend", "先宣告后支付");
                    if (Pg.S(vd[0]["status"]) != "Declared") throw new GuardException("AlreadyPaid", "已支付");
                    if (Pd("amount") != Pg.D(vd[0]["amount"])) throw new GuardException("AmountMismatch", "支付额须等于宣告额");
                    break;
                }
            case "PeriodClosed":
                {
                    // 1.9.0 结账前置：试算平衡＋当期银行流水异常清零，否则拒绝结账
                    var per = Ps("period");
                    var diff = Convert.ToDecimal(await conn.Scalar("SELECT COALESCE(SUM(debit),0)-COALESCE(SUM(credit),0) FROM proj.ledger WHERE period=@p", ("p", per)));
                    if (diff != 0) throw new GuardException("CloseUnbalanced", $"期间 {per} 试算不平衡（借-贷={diff}），不得结账");
                    var un = Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.bank_flows WHERE status='UnmatchedException' AND to_char(flow_date,'YYYY-MM')=@p", ("p", per)));
                    if (un > 0) throw new GuardException("CloseBankException", $"期间 {per} 尚有 {un} 条银行流水异常未处理，不得结账");
                    break;
                }
            case "DeviceRegistered":
                {
                    if (Ps("adapter") is not ("usb" or "serial" or "network" or "sdk" or "camera")) throw new GuardException("BadParams", "适配器须为 usb/serial/network/sdk/camera（统一接入协议，不绑定品牌）");
                    if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.devices WHERE device_id=@d", ("d", Ps("deviceId")))) > 0) throw new GuardException("DuplicateDevice", "设备已注册");
                    break;
                }
            case "ScanPacketCreated":
                {
                    if (Ps("kind") is not ("ProductionPack" or "WarehouseIn" or "WarehouseOut" or "WarehouseCount" or "QualityCheck" or "Logistics" or "Sales"))
                        throw new GuardException("BadParams", "业务包类型须为 ProductionPack/WarehouseIn/WarehouseOut/WarehouseCount/QualityCheck/Logistics/Sales");
                    if (string.IsNullOrWhiteSpace(Ps("refId")) || p["payload"] is not JsonObject) throw new GuardException("BadParams", "refId 与 payload 必填");
                    break;
                }
            case "ScanAccepted":
                {
                    var pk = await conn.Rows("SELECT status FROM proj.scan_packets WHERE packet_id=@p", ("p", Ps("packetId")));
                    if (pk.Count == 0) throw new GuardException("NoPacket", "业务包不存在");
                    if (Pg.S(pk[0]["status"]) != "Ready") throw new GuardException("DuplicateScan", "业务包已消费/隔离，重复扫描拒绝");
                    var dv = await conn.Rows("SELECT enabled FROM proj.devices WHERE device_id=@d", ("d", Ps("deviceId")));
                    if (dv.Count == 0 || !(bool)dv[0]["enabled"]!) throw new GuardException("DeviceDenied", "设备未注册或已停用");
                    break;
                }
            case "ScanQuarantined":
                {
                    var pk = await conn.Rows("SELECT status FROM proj.scan_packets WHERE packet_id=@p", ("p", Ps("packetId")));
                    if (pk.Count == 0 || Pg.S(pk[0]["status"]) != "Ready") throw new GuardException("BadStatus", "仅待消费业务包可隔离");
                    if (string.IsNullOrWhiteSpace(Ps("reason"))) throw new GuardException("BadParams", "隔离原因必填");
                    break;
                }
            case "ScanReviewResolved":
                {
                    var rv = await conn.Rows("SELECT status FROM proj.scan_reviews WHERE review_id=@r", ("r", Ps("reviewId")));
                    if (rv.Count == 0) throw new GuardException("NoReview", "复核单不存在");
                    if (Pg.S(rv[0]["status"]) != "Open") throw new GuardException("AlreadyResolved", "复核已处理");
                    if (Ps("result") is not ("Approved" or "Rejected")) throw new GuardException("BadParams", "复核结果须为 Approved/Rejected");
                    break;
                }
            case "BizRecorded":
                {
                    if (string.IsNullOrWhiteSpace(Ps("kind")) || string.IsNullOrWhiteSpace(Ps("title")))
                        throw new GuardException("BadParams", "业务台账类别/标题必填");
                    break;
                }
            case "BizStatusChanged":
                {
                    if (string.IsNullOrWhiteSpace(Ps("recordId")) || string.IsNullOrWhiteSpace(Ps("status")))
                        throw new GuardException("BadParams", "台账记录/状态必填");
                    break;
                }
            case "QualityInspected":
                {
                    if (Ps("result") is not ("Pass" or "Fail")) throw new GuardException("BadParams", "质检结果须为 Pass/Fail");
                    if (Pd("qty") <= 0 || string.IsNullOrWhiteSpace(Ps("batch")) || string.IsNullOrWhiteSpace(Ps("product")) || string.IsNullOrWhiteSpace(Ps("inspector")) || string.IsNullOrWhiteSpace(Ps("standard")))
                        throw new GuardException("BadParams", "批次/产品/检验人/检验标准/数量必填");
                    break;
                }
            case "LogisticsScanned":
                {
                    if (Ps("stage") is not ("Handover" or "Ship" or "Receive")) throw new GuardException("BadParams", "物流阶段须为 Handover/Ship/Receive");
                    if (string.IsNullOrWhiteSpace(Ps("tracking"))) throw new GuardException("BadParams", "运单/包裹号必填");
                    break;
                }
            case "SalesScanned":
                {
                    if (Pd("amount") <= 0 || Pd("qty") <= 0 || string.IsNullOrWhiteSpace(Ps("orderId")) || string.IsNullOrWhiteSpace(Ps("customer")) || string.IsNullOrWhiteSpace(Ps("materialId")) || string.IsNullOrWhiteSpace(Ps("warehouse")))
                        throw new GuardException("BadParams", "销售扫码须含订单/客户/金额/物料/仓库/数量");
                    break;
                }
            case "ShareSubscription":
            case "ShareTransfer":
                {
                    await RequireSignedContract(conn, Ps("contractId"), new[] { "股权类", "融资类" });
                    if (t == "ShareTransfer")
                    {
                        var res = await ResolutionParams(conn, d.ResolutionNo!);
                        if (res?["preemptionWaived"]?.GetValue<bool>() != true)
                            throw new GuardException("Preemption", "对外转让必须走完通知→优先购买权行使期流程（决议须载明其他股东放弃优先购买权）");
                        await RequireNoPledge(conn, Ps("fromParty"));
                    }
                    break;
                }
            case "ShareExit":
                {
                    var cap = await CapRow(conn, Ps("partyId"));
                    if (cap is null || Pd("capitalAmount") > Pg.D(cap["subscribed"]))
                        throw new GuardException("AmountMismatch", "退股额度超过持股");
                    await RequireNoPledge(conn, Ps("partyId"));
                    break;
                }
            case "DividendApproved":
                {
                    var plan = await conn.Rows("SELECT status,distributable FROM proj.dividend_plans WHERE plan_id=@p", ("p", Ps("planId")));
                    if (plan.Count == 0 || Pg.S(plan[0]["status"]) != "Candidate")
                        throw new GuardException("PlanState", "分红方案不存在或非候选稿（结果数字由引擎生成，人工只能决议）");
                    break;
                }
            case "DividendPaid":
                {
                    var done = await conn.Scalar("SELECT status FROM proj.todos WHERE todo_id=@t", ("t", $"TD-TaxFiling-{Ps("planId")}"));
                    if (Pg.S(done) != "Done")
                        throw new GuardException("TaxNotFiled", "代扣个税未申报，不允许标记分红完成");
                    break;
                }
            case "RuleActivated":
                {
                    if (p["effectiveFrom"] is JsonValue ef && DateTimeOffset.TryParse(ef.GetValue<string>(), out var eff) && eff.Date < DateTime.UtcNow.Date)
                        throw new GuardException("Retroactive", "规则只对未来生效，禁止追溯修改（P1 规则前置）");
                    var kind = Ps("kind");
                    if (kind == "Charter.ExemptLoss")
                        throw new GuardException("InvalidClause", "“某股东永远不承担亏损”类条款与公司法强制性规定冲突，无效条款拦截");
                    if (kind == "Partnership.Allocation" && p["params"]?["partners"] is JsonArray pa)
                    {
                        var sum = 0m; var anyZero = false;
                        foreach (JsonObject x in pa) { var r = x["ratio"]!.GetValue<decimal>(); sum += r; if (r <= 0) anyZero = true; }
                        if (Math.Abs(sum - 1m) > 0.000001m || anyZero)
                            throw new GuardException("InvalidClause", "合伙协议不得约定将全部利润分配给部分合伙人（159号文），比例之和须为1且人人有份");
                    }
                    break;
                }
            case "ContractMilestonePerformed":
                {
                    var ct = await conn.Rows("SELECT status FROM proj.contracts WHERE contract_id=@c", ("c", Ps("contractId")));
                    if (ct.Count == 0) throw new GuardException("NoContract", "合同不存在");
                    if (Pg.S(ct[0]["status"]) != "Signed") throw new GuardException("BadStatus", "仅生效（Signed）合同可登记履约里程碑");
                    if (Ps("milestone") == "") throw new GuardException("BadParams", "里程碑名称必填");
                    if (Ps("performedOn") == "") throw new GuardException("BadParams", "履约日期必填（YYYY-MM-DD）");
                    if (Pd("amount") < 0) throw new GuardException("BadParams", "里程碑金额非负");
                    break;
                }
            case "ContractArchived":
                {
                    var ct = await conn.Rows("SELECT status,expires_on FROM proj.contracts WHERE contract_id=@c", ("c", Ps("contractId")));
                    if (ct.Count == 0) throw new GuardException("NoContract", "合同不存在");
                    var st = Pg.S(ct[0]["status"]);
                    if (st == "Archived") throw new GuardException("BadStatus", "合同已归档");
                    var expired = ct[0]["expires_on"] is DateTime ed && DateOnly.FromDateTime(ed) < DateOnly.FromDateTime(DateTime.UtcNow);
                    if (st == "Signed" && !expired) throw new GuardException("BadStatus", "生效且未到期合同不可归档（先解除/续签/补充替代）");
                    break;
                }
            case "ContractSigned": await ContractGuard(conn, d); break;
            case "EmployeeLeft":
                if (p["selfConfirmed"]?.GetValue<bool>() != true)
                    throw new GuardException("SelfConfirm", "离职事件需本人实名确认，代签不可能（P5）");
                break;
            case "ModuleSwitchChanged": await ModuleGuard(conn, d); break;
            case "InvestmentReceived": await InvestmentGuard(conn, d); break;
            case "ExpenseRecorded":
                {
                    var acct = p["payeeAccount"]?.GetValue<string>();
                    if (acct != null && Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.whitelist_accounts WHERE account_no=@a", ("a", acct))) == 0)
                        throw new GuardException("Whitelist", "收款账户不在白名单（新增账户需双人复核决议），付款拦截");
                    break;
                }
            case "OperatorHandover":
                {
                    var res = await ResolutionParams(conn, d.ResolutionNo!);
                    if (res?["supervisorSign"]?.GetValue<bool>() != true || res?["shareholderSign"]?.GetValue<bool>() != true)
                        throw new GuardException("DualSign", "后备操作员紧急启用需监事+股东代表双签决议");
                    break;
                }
        }
    }

    private static async Task<bool> CheckRoutineAuth(NpgsqlConnection conn, string type, decimal amount, Caller caller)
    {
        var rows = await conn.Rows("SELECT params FROM proj.rule_versions WHERE kind='RoutineAuth' AND status='Active' ORDER BY version DESC LIMIT 1");
        if (rows.Count == 0) return false;
        var rule = (JsonObject)Pg.J(rows[0]["params"]);
        var cat = RoutineCategory[type];
        var cats = rule["categories"] as JsonArray;
        if (cats is null || !cats.Any(x => x!.GetValue<string>() == cat)) return false;
        var single = ApplyCtx.JsonNum(rule["singleLimit"]);
        var monthly = ApplyCtx.JsonNum(rule["monthlyCap"]);
        if (amount > single) return false;
        var month = DateTime.UtcNow.ToString("yyyy-MM");
        var used = Pg.D(await conn.Scalar("SELECT used FROM proj.routine_usage WHERE month=@m AND category=@c", ("m", month), ("c", cat)));
        if (used + amount > monthly) return false;
        return true;
    }

    private static void CompareConsistency(JsonObject resParams, JsonObject payload, string path)
    {
        foreach (var kv in resParams)
        {
            if (kv.Key is "subjectParty" or "preemptionWaived" or "supervisorSign" or "shareholderSign" or "note") continue;
            var pv = payload[kv.Key];
            if (pv is null) throw new GuardException("ResolutionMismatch", $"决议参数 {path}{kv.Key} 在录入内容中缺失");
            CompareNode(kv.Value, pv, path + kv.Key + ".");
        }
    }

    private static void CompareNode(JsonNode? a, JsonNode? b, string path)
    {
        if (a is JsonObject ao && b is JsonObject bo) { CompareConsistency(ao, bo, path); return; }
        if (a is JsonArray aa && b is JsonArray ba)
        {
            if (aa.Count != ba.Count) throw new GuardException("ResolutionMismatch", $"决议与录入不一致：{path} 数组长度");
            for (var i = 0; i < aa.Count; i++) CompareNode(aa[i], ba[i], path + $"[{i}].");
            return;
        }
        decimal? Na(JsonNode? n) => n is JsonValue v && v.TryGetValue(out decimal d) ? d : null;
        var na = Na(a); var nb = Na(b);
        if (na != null && nb != null) { if (na != nb) throw new GuardException("ResolutionMismatch", $"决议与录入不一致：{path} 决议={na} 录入={nb}"); return; }
        var sa = a?.ToJsonString(); var sb = b?.ToJsonString();
        if (sa != sb) throw new GuardException("ResolutionMismatch", $"决议与录入不一致：{path} 决议={sa} 录入={sb}");
    }

    private static async Task<Dictionary<string, object?>?> CapRow(NpgsqlConnection conn, string partyId)
    {
        var rows = await conn.Rows(@"SELECT cp.* FROM proj.cap_positions cp WHERE cp.cap_version=(SELECT MAX(version) FROM proj.cap_versions) AND cp.party_id=@p", ("p", partyId));
        return rows.FirstOrDefault();
    }

    private static async Task<Dictionary<string, object?>?> IpRow(NpgsqlConnection conn, string ipId)
        => (await conn.Rows("SELECT * FROM proj.ip_rights WHERE ip_id=@i", ("i", ipId))).FirstOrDefault();

    private static async Task<Dictionary<string, object?>?> IntangibleRow(NpgsqlConnection conn, string assetId)
        => (await conn.Rows("SELECT * FROM proj.intangible_assets WHERE asset_id=@i", ("i", assetId))).FirstOrDefault();

    private static async Task<Dictionary<string, object?>?> EsopRow(NpgsqlConnection conn, string planId)
        => (await conn.Rows("SELECT * FROM proj.esop_plans WHERE plan_id=@i", ("i", planId))).FirstOrDefault();

    private static async Task<JsonObject?> ResolutionParams(NpgsqlConnection conn, string no)
    {
        var rows = await conn.Rows("SELECT params FROM proj.resolutions WHERE resolution_no=@r", ("r", no));
        return rows.Count == 0 ? null : (JsonObject)Pg.J(rows[0]["params"]);
    }

    private static async Task RequireSignedContract(NpgsqlConnection conn, string contractId, string[] categories)
    {
        if (string.IsNullOrEmpty(contractId)) throw new GuardException("NoContract", "合同未签署入链，股权登记不生效（M7：合同是规则来源）");
        var rows = await conn.Rows("SELECT category,status FROM proj.contracts WHERE contract_id=@c", ("c", contractId));
        if (rows.Count == 0 || Pg.S(rows[0]["status"]) != "Signed" || !categories.Contains(Pg.S(rows[0]["category"])))
            throw new GuardException("NoContract", "必须绑定已签署的股权类/融资类合同");
    }

    private static async Task ContractGuard(NpgsqlConnection conn, EventStore.Draft d)
    {
        var p = d.Payload;
        var type = p["contractType"]?.GetValue<string>() ?? "";
        // 2.1.0 续签：被续签合同须存在且生效
        if (p["renewalOf"] is JsonValue ro)
        {
            var old = await conn.Rows("SELECT status FROM proj.contracts WHERE contract_id=@c", ("c", ro.GetValue<string>()));
            if (old.Count == 0) throw new GuardException("NoContract", "被续签合同不存在");
            if (Pg.S(old[0]["status"]) != "Signed") throw new GuardException("BadStatus", "仅生效合同可续签（已替代/解除的走补充或新签）");
        }
        var clauses = p["clauses"] as JsonArray ?? new JsonArray();
        decimal Num(JsonNode? n) => ApplyCtx.JsonNum(n);

        if (type.Contains("放弃社保") || clauses.Any(x => x?["kind"]?.GetValue<string>() == "SiWaiver"))
            throw new GuardException("SiWaiverInvalid", "“自愿放弃社保”约定依法无效（法释〔2025〕12号第十九条），拒绝录入为免缴依据；员工据此解约可主张经济补偿N");
        if (type == "竞业限制协议")
        {
            var months = Num(clauses.FirstOrDefault(x => x?["kind"]?.GetValue<string>() == "NonCompete")?["months"]);
            var comp = Num(clauses.FirstOrDefault(x => x?["kind"]?.GetValue<string>() == "NonCompete")?["monthlyCompensation"]);
            if (months > 24) throw new GuardException("InvalidClause", "竞业限制期限不得超过2年（劳动合同法第二十四条）");
            if (comp <= 0) throw new GuardException("InvalidClause", "竞业限制必须约定按月经济补偿，否则协议对员工无约束力");
        }
        if (type == "培训服务期协议")
        {
            var fee = Num(clauses.FirstOrDefault(x => x?["kind"]?.GetValue<string>() == "Training")?["trainingFee"]);
            var penalty = Num(clauses.FirstOrDefault(x => x?["kind"]?.GetValue<string>() == "Training")?["penalty"]);
            if (penalty > fee) throw new GuardException("InvalidClause", "服务期违约金不得超过培训费用（劳动合同法第二十二条）");
        }
        if (type == "担保合同")
        {
            var rn = d.ResolutionNo;
            var ok = rn != null && Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.resolutions WHERE resolution_no=@r AND kind='Guarantee' AND passed=TRUE", ("r", rn))) > 0;
            if (!ok) throw new GuardException("GuaranteeBlocked", "对外担保未经股东会决议，系统硬拦截并向全体股东告警");
        }
        var text = System.Text.Json.JsonSerializer.Serialize(p, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        if ((type.Contains("投资") || type.Contains("入股") || p["category"]?.GetValue<string>() == "融资类") &&
            (text.Contains("保本") || text.Contains("保收益") || text.Contains("固定回报") || text.Contains("承诺回购保")))
            throw new GuardException("IllegalFundraising", "保本保收益/固定回报条款涉嫌非法集资，守卫直接拦截");
        // 背靠背条款：法释〔2024〕11号——大型企业与中小企业约定以第三方付款为付款前提的条款无效
        var btb = clauses.FirstOrDefault(x => x?["kind"]?.GetValue<string>() == "BackToBack");
        if (btb != null && btb["smeCounterparty"]?.GetValue<bool>() == true)
            throw new GuardException("InvalidClause", "大型企业对中小企业的“背靠背”付款条款无效（法释〔2024〕11号），拒绝录入");
        if (text.Contains("背靠背") && btb == null)
            throw new GuardException("BadParams", "含“背靠背”表述须以结构化条款录入并声明相对方是否中小企业（smeCounterparty）");
    }

    private static async Task ModuleGuard(NpgsqlConnection conn, EventStore.Draft d)
    {
        var mid = d.Payload["moduleId"]?.GetValue<string>() ?? "";
        var target = d.Payload["targetState"]?.GetValue<string>() ?? "";
        var rows = await conn.Rows("SELECT * FROM proj.module_states WHERE module_id=@m", ("m", mid));
        if (rows.Count == 0) throw new GuardException("NoModule", "模块不存在");
        var m = rows[0];
        if (target is "Disabled" or "Suspended" or "Archived")
        {
            if ((bool)m["mandatory"]!)
            {
                if (mid == "M13" && Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.employees WHERE leave_date IS NULL")) > 0)
                    throw new GuardException("MandatoryModule", "存在在册员工，社保模块不可停用（法定义务）");
                if (mid != "M13")
                    throw new GuardException("MandatoryModule", "基础治理模块不可关闭（治理地基）");
            }
            return;
        }
        if (target == "Enabled")
        {
            var prereqs = (JsonArray)Pg.J(m["prereqs"]);
            foreach (JsonObject q in prereqs)
            {
                var kind = q["kind"]!.GetValue<string>(); var value = q["value"]!.GetValue<string>();
                var ok = kind switch
                {
                    "CompanyType" => Pg.S(await conn.Scalar("SELECT company_type FROM proj.company WHERE id=1")) == value,
                    "IndustryTag" => Pg.S(await conn.Scalar("SELECT industry_tags FROM proj.company WHERE id=1")).Contains(value),
                    "ResolutionKind" => Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.resolutions WHERE kind=@k AND passed=TRUE", ("k", value))) > 0,
                    _ => false
                };
                if (!ok) throw new GuardException("PrereqUnmet", $"模块 {mid} 先决条件未满足：{kind}={value}（开关置灰，强行开启被拒绝并留痕）");
            }
        }
    }

    private static async Task InvestmentGuard(NpgsqlConnection conn, EventStore.Draft d)
    {
        var p = d.Payload;
        if (Pg.S(await conn.Scalar("SELECT state FROM proj.module_states WHERE module_id='M15'")) != "Enabled")
            throw new GuardException("ModuleDisabled", "在线投资模块未启用（需融资决议+合规检查）");
        var investor = p["investorId"]?.GetValue<string>() ?? "";
        if (Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.investors WHERE investor_id=@i AND qualified=TRUE", ("i", investor))) == 0)
            throw new GuardException("NotQualified", "投资人未完成合格投资者认定，禁止注资");
        var cid = p["contractId"]?.GetValue<string>() ?? "";
        var contracts = await conn.Rows("SELECT status,category,doc_hash FROM proj.contracts WHERE contract_id=@c", ("c", cid));
        if (contracts.Count == 0 || Pg.S(contracts[0]["status"]) != "Signed")
            throw new GuardException("NoContract", "入股合同未电子签署入链，到账不确认为注资（款项挂异常原路处理）");
        var amount = ApplyCtx.JsonNum(p["amount"]);
        var clauseAmount = p["contractAmount"] is null ? -1m : ApplyCtx.JsonNum(p["contractAmount"]);
        if (clauseAmount != amount)
            throw new GuardException("AmountMismatch", "到账与合同金额不符（多付/少付/第三方代付），挂异常不确认入股");
        var companyType = Pg.S(await conn.Scalar("SELECT company_type FROM proj.company WHERE id=1"));
        var limit = companyType == "股份有限公司" ? 200 : 50;
        var count = Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.cap_positions WHERE cap_version=(SELECT MAX(version) FROM proj.cap_versions) AND status='Normal'"));
        var isNew = await CapRow(conn, investor) is null;
        if (count + (isNew ? 1 : 0) > limit)
            throw new GuardException("HeadcountRedline", $"股东人数触及红线（{limit}人），融资流程冻结——越线涉嫌擅自公开发行/非法集资");
    }
}