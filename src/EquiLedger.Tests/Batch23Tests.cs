// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Core;
using EquiLedger.Engine;
using EquiLedger.Storage;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>2.3.1–2.3.4 发票中心／催缴失权／劳动劳务分流／合同模板／股权双模式／背靠背闸验收。</summary>
public class Batch23Tests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    private async Task RegInv(string id, string no, string dir, decimal amount, decimal rate, JsonObject? links = null)
    {
        await _f.Submit("InvoiceRegistered", "op", null, new JsonObject
        {
            ["invoiceId"] = id, ["invoiceNo"] = no, ["direction"] = dir, ["kind"] = "数电专票",
            ["counterparty"] = "对方公司", ["itemName"] = "货物", ["amount"] = amount, ["taxRate"] = rate,
            ["taxAmount"] = Math.Round(amount * rate, 2), ["issuedOn"] = "2026-12-05", ["period"] = "2026-12",
            ["links"] = links ?? new JsonObject(), ["fileHash"] = HashChain.Sha256(no), ["fileName"] = no + ".xml"
        });
    }

    [Fact]
    public async Task 发票登记四流勾稽与重号闸()
    {
        await _f.Found(companyExtra: new JsonObject { ["vatTaxpayerType"] = "General" });
        await _f.RecordResolution("R-SO1", "General", new JsonObject { ["orderId"] = "SO-1" });
        await _f.Submit("SalesOrderConfirmed", "op", "R-SO1", new JsonObject
        {
            ["orderId"] = "SO-1", ["customer"] = "客户X", ["amount"] = 113000, ["taxRate"] = 0.13m, ["employeeId"] = "op"
        });
        await RegInv("INV-1", "2431200000001", "Output", 100000m, 0.13m, new JsonObject { ["orderId"] = "SO-1" });
        Assert.Equal("Matched", Pg.S((await _f.Rows("SELECT match_status FROM proj.invoices WHERE invoice_id='INV-1'"))[0]["match_status"]));
        var dup = await _f.SubmitFails("InvoiceRegistered", "op", null, new JsonObject
        {
            ["invoiceId"] = "INV-2", ["invoiceNo"] = "2431200000001", ["direction"] = "Output",
            ["counterparty"] = "X", ["amount"] = 100, ["taxRate"] = 0.13, ["taxAmount"] = 13, ["issuedOn"] = "2026-12-05"
        });
        Assert.Equal("Duplicate", dup.Kind);
        var bad = await _f.SubmitFails("InvoiceRegistered", "op", null, new JsonObject
        {
            ["invoiceId"] = "INV-3", ["invoiceNo"] = "2431200000003", ["direction"] = "Output",
            ["counterparty"] = "X", ["amount"] = 100, ["taxRate"] = 0.13, ["taxAmount"] = 20, ["issuedOn"] = "2026-12-05"
        });
        Assert.Equal("BadParams", bad.Kind);
        await RegInv("INV-4", "2431200000004", "Output", 100m, 0.13m, new JsonObject { ["orderId"] = "SO-NONE" });
        Assert.Equal("Unmatched", Pg.S((await _f.Rows("SELECT match_status FROM proj.invoices WHERE invoice_id='INV-4'"))[0]["match_status"]));
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='TaxRisk'") >= 1);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 进项用途确认进入留抵池()
    {
        await _f.Found(companyExtra: new JsonObject { ["vatTaxpayerType"] = "General" });
        await RegInv("INV-I1", "2431200000011", "Input", 10000m, 0.13m);
        await _f.Submit("InvoiceUsageConfirmed", "op", null, new JsonObject { ["invoiceId"] = "INV-I1", ["bookConfirmed"] = true });
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 113000, ["customer"] = "客户X", ["taxRate"] = 0.13 });
        await _f.Submit("VatGeneralDeclared", "op", null, new JsonObject { ["period"] = "2026-12" });
        Assert.Equal(11700m, await _f.ScalarD("SELECT amount FROM proj.calc_results WHERE kind='VAT-general' AND subject='2026-12'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 红冲已抵扣进项先行转出与72小时待确认()
    {
        await _f.Found(companyExtra: new JsonObject { ["vatTaxpayerType"] = "General" });
        await RegInv("INV-I2", "2431200000012", "Input", 10000m, 0.13m);
        await _f.Submit("InvoiceUsageConfirmed", "op", null, new JsonObject { ["invoiceId"] = "INV-I2", ["bookConfirmed"] = true });
        await _f.Submit("InvoiceRedFlushed", "op", null, new JsonObject
        {
            ["blueId"] = "INV-I2", ["redInvoiceNo"] = "2431200000013", ["confirmNo"] = "", ["reason"] = "销货退回"
        });
        var red = (await _f.Rows("SELECT confirm_status,amount,tax_amount FROM proj.invoices WHERE invoice_id='INV-I2-R'"))[0];
        Assert.Equal("WaitingConfirm", Pg.S(red["confirm_status"]));
        Assert.Equal(-10000m, Pg.D(red["amount"]));
        Assert.Equal(1300m, await _f.ScalarD("SELECT COALESCE(SUM(debit),0) FROM proj.ledger WHERE account='TaxPayable' AND memo LIKE '进项转出（红冲）%'"));
        Assert.Equal("RedFlushed", Pg.S((await _f.Rows("SELECT status FROM proj.invoices WHERE invoice_id='INV-I2'"))[0]["status"]));
        await _f.Submit("InvoiceRedConfirmed", "op", null, new JsonObject { ["blueId"] = "INV-I2", ["confirmNo"] = "HZ-2026-001" });
        Assert.Equal("Confirmed", Pg.S((await _f.Rows("SELECT confirm_status FROM proj.invoices WHERE invoice_id='INV-I2-R'"))[0]["confirm_status"]));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 验真失败异常凭证转出()
    {
        await _f.Found(companyExtra: new JsonObject { ["vatTaxpayerType"] = "General" });
        await RegInv("INV-I3", "2431200000014", "Input", 5000m, 0.13m);
        await _f.Submit("InvoiceUsageConfirmed", "op", null, new JsonObject { ["invoiceId"] = "INV-I3", ["bookConfirmed"] = false });
        await _f.Submit("InvoiceVerified", "op", null, new JsonObject { ["invoiceId"] = "INV-I3", ["verifyStatus"] = "Failed", ["reference"] = "manual-check" });
        Assert.Equal("TransferredOut", Pg.S((await _f.Rows("SELECT status FROM proj.invoices WHERE invoice_id='INV-I3'"))[0]["status"]));
        Assert.Equal(650m, await _f.ScalarD("SELECT COALESCE(SUM(debit),0) FROM proj.ledger WHERE account='TaxPayable' AND memo LIKE '进项转出（异常凭证）%'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 催缴宽限闸与失权决议执行()
    {
        await _f.Found();
        await _f.RecordResolution("R-CC1", "CapitalCall", new JsonObject { ["callId"] = "CC-1", ["partyId"] = "alice", ["amount"] = 100000 });
        await _f.RecordResolution("R-CC0", "CapitalCall", new JsonObject { ["callId"] = "CC-X", ["partyId"] = "alice", ["amount"] = 100000 });
        var shortGrace = await _f.SubmitFails("CapitalCallIssued", "op", "R-CC0", new JsonObject { ["callId"] = "CC-X", ["partyId"] = "alice", ["amount"] = 100000, ["graceDays"] = 30 });
        Assert.Equal("GraceTooShort", shortGrace.Kind);
        await _f.Submit("CapitalCallIssued", "op", "R-CC1", new JsonObject { ["callId"] = "CC-1", ["partyId"] = "alice", ["amount"] = 100000, ["graceDays"] = 60 });
        await _f.RecordResolution("R-CF1", "CapitalForfeiture", new JsonObject { ["callId"] = "CC-1" });
        var early = await _f.SubmitFails("CapitalCallForfeited", "op", "R-CF1", new JsonObject { ["callId"] = "CC-1" });
        Assert.Equal("GraceNotEnded", early.Kind);
        // 宽限届满（测试直接推进台账日期；失权路径不做重放比对）
        await _f.Exec("UPDATE proj.capital_calls SET grace_deadline=CURRENT_DATE-1 WHERE call_id='CC-1'");
        await _f.Submit("CapitalCallForfeited", "op", "R-CF1", new JsonObject { ["callId"] = "CC-1" });
        Assert.Equal("Forfeited", Pg.S((await _f.Rows("SELECT status FROM proj.capital_calls WHERE call_id='CC-1'"))[0]["status"]));
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='EquityDisposal'") >= 1);
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='BusinessRegistry' AND title LIKE '%失权公示%'") >= 1);
    }

    [Fact]
    public async Task 劳动劳务分流薪酬引擎()
    {
        await _f.Found();
        await _f.RecordResolution("R-H1", "General", new JsonObject { ["employeeId"] = "E-SVC" });
        await _f.Submit("EmployeeHired", "op", "R-H1", new JsonObject
        {
            ["employeeId"] = "E-SVC", ["partyId"] = "P-SVC", ["name"] = "劳务者", ["hireDate"] = "2026-01-01",
            ["contractId"] = "C-SVC", ["contractKind"] = "Service", ["city"] = "default"
        });
        Assert.Equal(0m, await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='SocialInsurance' AND detail::text LIKE '%E-SVC%'"));
        await _f.RecordResolution("R-H2", "General", new JsonObject { ["employeeId"] = "E-LAB" });
        await _f.Submit("EmployeeHired", "op", "R-H2", new JsonObject
        {
            ["employeeId"] = "E-LAB", ["partyId"] = "P-LAB", ["name"] = "劳动者", ["hireDate"] = "2026-01-01",
            ["contractId"] = "C-LAB", ["contractKind"] = "Labor", ["city"] = "default"
        });
        await _f.RecordResolution("R-W1", "PayrollChange", new JsonObject { ["ruleId"] = "Payroll.Standard", ["kind"] = "Payroll.Standard", ["subject"] = "E-SVC", ["params"] = new JsonObject { ["monthly"] = 10000 } });
        await _f.Submit("RuleActivated", "op", "R-W1", new JsonObject { ["ruleId"] = "Payroll.Standard", ["kind"] = "Payroll.Standard", ["subject"] = "E-SVC", ["params"] = new JsonObject { ["monthly"] = 10000 } });
        await _f.RecordResolution("R-W2", "PayrollChange", new JsonObject { ["ruleId"] = "Payroll.Standard", ["kind"] = "Payroll.Standard", ["subject"] = "E-LAB", ["params"] = new JsonObject { ["monthly"] = 10000 } });
        await _f.Submit("RuleActivated", "op", "R-W2", new JsonObject { ["ruleId"] = "Payroll.Standard", ["kind"] = "Payroll.Standard", ["subject"] = "E-LAB", ["params"] = new JsonObject { ["monthly"] = 10000 } });
        await _f.Submit("PayrollRun", "op", null, new JsonObject { ["period"] = "2026-12" });
        var svc = (await _f.Rows("SELECT si_personal,iit,derivation FROM proj.payroll_lines WHERE employee_id='E-SVC'"))[0];
        Assert.Equal(0m, Pg.D(svc["si_personal"]));
        Assert.Equal(TaxCalc.LaborServiceIit(10000m).Amount, Pg.D(svc["iit"]));
        Assert.Contains("劳务协议", Pg.S(svc["derivation"]));
        var lab = (await _f.Rows("SELECT si_personal,iit FROM proj.payroll_lines WHERE employee_id='E-LAB'"))[0];
        Assert.True(Pg.D(lab["si_personal"]) > 0);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 合同模板版本化与必备条款闸()
    {
        await _f.Found();
        var bad = await _f.SubmitFails("ContractTemplateSaved", "op", null, new JsonObject
        {
            ["templateId"] = "T-L1", ["name"] = "劳动合同", ["category"] = "Labor", ["body"] = "双方约定用工。", ["variables"] = new JsonArray(), ["legalNotes"] = ""
        });
        Assert.Equal("InvalidClause", bad.Kind);
        const string body = "合同期限三年；劳动报酬每月10000元；社会保险依法缴纳；工作内容与地点另行约定。";
        await _f.Submit("ContractTemplateSaved", "op", null, new JsonObject
        {
            ["templateId"] = "T-L1", ["name"] = "劳动合同", ["category"] = "Labor", ["body"] = body, ["variables"] = new JsonArray(), ["legalNotes"] = "劳动合同法第17条"
        });
        await _f.Submit("ContractTemplateSaved", "op", null, new JsonObject
        {
            ["templateId"] = "T-L1", ["name"] = "劳动合同", ["category"] = "Labor", ["body"] = body + "补充试用期条款。", ["variables"] = new JsonArray(), ["legalNotes"] = ""
        });
        Assert.Equal(2m, await _f.ScalarD("SELECT MAX(version) FROM proj.contract_templates WHERE template_id='T-L1'"));
        Assert.Equal("Superseded", Pg.S((await _f.Rows("SELECT status FROM proj.contract_templates WHERE template_id='T-L1' AND version=1"))[0]["status"]));
        await _f.SignContract("C-T1", "劳动类", "劳动合同", new JsonArray(new JsonObject { ["partyId"] = "op", ["role"] = "甲方" }), clauses: null);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 背靠背条款闸()
    {
        await _f.Found();
        await _f.RecordResolution("R-C-B1", "ContractSign", new JsonObject { ["contractId"] = "C-B1" });
        var sme = await _f.SubmitFails("ContractSigned", "op", "R-C-B1", new JsonObject
        {
            ["contractId"] = "C-B1", ["category"] = "采购类", ["contractType"] = "采购合同",
            ["parties"] = new JsonArray(), ["secrecy"] = "Internal", ["docHash"] = "h1",
            ["clauses"] = new JsonArray(new JsonObject { ["kind"] = "BackToBack", ["smeCounterparty"] = true })
        });
        Assert.Equal("InvalidClause", sme.Kind);
        await _f.RecordResolution("R-C-B2", "ContractSign", new JsonObject { ["contractId"] = "C-B2" });
        var raw = await _f.SubmitFails("ContractSigned", "op", "R-C-B2", new JsonObject
        {
            ["contractId"] = "C-B2", ["category"] = "采购类", ["contractType"] = "采购合同",
            ["parties"] = new JsonArray(), ["secrecy"] = "Internal", ["docHash"] = "h2",
            ["clauses"] = new JsonArray(), ["memo"] = "背靠背付款"
        });
        Assert.Equal("BadParams", raw.Kind);
        await _f.SignContract("C-B3", "采购类", "采购合同", new JsonArray(),
            clauses: new JsonArray(new JsonObject { ["kind"] = "BackToBack", ["smeCounterparty"] = false }));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 股权绝对值模式分红候选稿()
    {
        await _f.Found();
        await _f.Submit("CapitalPaidIn", "op", null, new JsonObject { ["partyId"] = "alice", ["amount"] = 600000 });
        await _f.SignContract("CT-SS2", "股权类", "增资协议", new JsonArray("SH2"));
        await _f.RecordResolution("R-SS2", "CapitalIncrease", new JsonObject { ["partyId"] = "SH2", ["subscribed"] = 400000 });
        await _f.Submit("ShareSubscription", "op", "R-SS2", new JsonObject { ["partyId"] = "SH2", ["partyName"] = "股东二", ["subscribed"] = 400000, ["contractId"] = "CT-SS2" });
        await _f.Submit("CapitalPaidIn", "op", null, new JsonObject { ["partyId"] = "SH2", ["amount"] = 400000 });
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM proj.dilution_impacts") >= 1);
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 2000000, ["customer"] = "大客户" });
        await _f.RecordResolution("R-EM1", "CharterAmend", new JsonObject { ["mode"] = "Absolute" });
        await _f.Submit("EquityModeSet", "op", "R-EM1", new JsonObject
        {
            ["mode"] = "Absolute", ["absolute"] = new JsonObject { ["alice"] = 1000, ["SH2"] = 500 }
        });
        await _f.Submit("RevenueRecorded", "op", null, new JsonObject { ["amount"] = 100000, ["customer"] = "客户Y" });
        var plan = (await _f.Rows("SELECT allocations FROM proj.dividend_plans WHERE status='Candidate' ORDER BY fiscal_year DESC"))[0];
        var allocs = (JsonArray)Pg.J(plan["allocations"]);
        var byParty = allocs.Cast<JsonObject>().ToDictionary(a => a["partyId"]!.GetValue<string>(), a => a["gross"]!.GetValue<decimal>());
        Assert.Equal(1000m, byParty["alice"]);
        Assert.Equal(500m, byParty["SH2"]);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 歇业备案与合规备案回执()
    {
        await _f.Found();
        var tooLong = await _f.SubmitFails("CompanyDormant", "op", null, new JsonObject { ["dormantUntil"] = "2031-01-01" });
        Assert.Equal("BadParams", tooLong.Kind);
        await _f.Submit("CompanyDormant", "op", null, new JsonObject { ["dormantUntil"] = "2028-06-30" });
        Assert.NotNull((await _f.Rows("SELECT dormant_until FROM proj.company WHERE id=1"))[0]["dormant_until"]);
        await _f.Submit("ComplianceFiled", "op", null, new JsonObject { ["kind"] = "AnnualReport", ["refYear"] = 2026, ["refId"] = "GS-2026", ["detail"] = new JsonObject { ["receipt"] = "年报回执号" } });
        await _f.Submit("CompanyResume", "op", null, new JsonObject());
        Assert.Null((await _f.Rows("SELECT dormant_until FROM proj.company WHERE id=1"))[0]["dormant_until"]);
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM proj.compliance_filings") >= 2);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task 备案回执销项对应合规待办且不误关()
    {
        await _f.Found();
        await _f.Submit("ComplianceCalendarRun", "op", null, new JsonObject());
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='BeneficialOwner' AND status='Open'") >= 1);
        var otherOpen = await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind<>'BeneficialOwner' AND status='Open'");
        await _f.Submit("ComplianceFiled", "op", null, new JsonObject { ["kind"] = "BeneficialOwner", ["refId"] = "BO-1", ["detail"] = new JsonObject() });
        Assert.Equal(0m, await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind='BeneficialOwner' AND status='Open'"));
        // 精准销项：月报/政策悬崖等其他合规待办不受影响
        Assert.Equal(otherOpen, await _f.ScalarD("SELECT COUNT(*) FROM proj.todos WHERE kind<>'BeneficialOwner' AND status='Open'"));
        Assert.True(await _f.ScalarD("SELECT COUNT(*) FROM proj.compliance_filings WHERE kind='BeneficialOwner'") >= 1);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public void 人力政策纯函数()
    {
        var male = HrPolicy.Estimate(new DateOnly(1970, 5, 1), "Male");
        Assert.Equal(60, male.OriginalAge);
        Assert.True(male.DelayMonths > 0);
        var female = HrPolicy.Estimate(new DateOnly(1980, 3, 1), "Female");
        Assert.Equal(50, female.OriginalAge);
        Assert.Equal("15年", HrPolicy.MinContributionText(2029));
        Assert.Equal("15年6个月", HrPolicy.MinContributionText(2030));
        Assert.Equal("20年", HrPolicy.MinContributionText(2039));
        var (clamped, flag) = HrPolicy.CheckBase(3000m, 4000m, 20000m);
        Assert.Equal(4000m, clamped);
        Assert.NotEqual("", flag);
        var (ok, okFlag) = HrPolicy.CheckBase(8000m, 4000m, 20000m);
        Assert.Equal(8000m, ok);
        Assert.Equal("", okFlag);
    }
}