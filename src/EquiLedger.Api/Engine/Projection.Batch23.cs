// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Storage;

namespace EquiLedger.Engine;

/// <summary>2.3.1–2.3.4：发票中心／工商合规包／劳动社保包／股权双模式／稀释台账。</summary>
public static partial class Projection
{
    // ---------- 发票中心 ----------
    private static async Task InvoiceRegistered(ApplyCtx c)
    {
        var id = c.Ps("invoiceId"); var dir = c.Ps("direction");
        var amount = c.Pd("amount"); var tax = c.Pd("taxAmount"); var rate = c.Pd("taxRate");
        var issued = DateOnly.Parse(c.Ps("issuedOn"));
        var period = c.P["period"]?.GetValue<string>() ?? issued.ToString("yyyy-MM");
        var total = R2(amount + tax);
        var links = c.P["links"] as JsonObject ?? new JsonObject();
        // 四流勾稽：订单/合同/资金/物流引用存在且金额一致=Matched；部分=Partial；引用缺失=Unmatched
        var checks = new JsonArray(); var okCnt = 0; var refCnt = 0;
        async Task Check(string key, string sql, string idVal, bool amountEq)
        {
            refCnt++;
            var exists = Convert.ToInt64(await c.Scalar(sql, ("id", idVal))) > 0;
            var amtOk = true;
            if (exists && amountEq)
            {
                var amt = Pg.D(await c.Scalar(sql.Replace("COUNT(*)", "COALESCE(amount,0)"), ("id", idVal)));
                amtOk = Math.Abs(amt - total) < 0.02m;
            }
            if (exists && amtOk) okCnt++;
            checks.Add(new JsonObject { ["flow"] = key, ["ref"] = idVal, ["ok"] = exists && amtOk });
        }
        if (links["orderId"]?.GetValue<string>() is string oid && oid != "")
            await Check("订单流", "SELECT COUNT(*) FROM proj.sales_orders WHERE order_id=@id", oid, true);
        if (links["poNo"]?.GetValue<string>() is string po && po != "")
            await Check("订单流", "SELECT COUNT(*) FROM proj.purchase_orders WHERE po_no=@id", po, true);
        if (links["contractId"]?.GetValue<string>() is string cid && cid != "")
            await Check("合同流", "SELECT COUNT(*) FROM proj.contracts WHERE contract_id=@id", cid, false);
        if (links["flowId"]?.GetValue<string>() is string fid && fid != "")
            await Check("资金流", "SELECT COUNT(*) FROM proj.bank_flows WHERE flow_id=@id", fid, true);
        if (links["waybillNo"]?.GetValue<string>() is string wb && wb != "")
            await Check("物流流", "SELECT COUNT(*) FROM proj.biz_records WHERE kind='transport_order' AND ref_id=@id", wb, true);
        var match = refCnt == 0 ? "Unchecked" : okCnt == refCnt ? "Matched" : okCnt > 0 ? "Partial" : "Unmatched";
        links["matchDetail"] = checks;
        var status = dir == "Output" ? "Issued" : "Received";
        await c.ExecJ(@"INSERT INTO proj.invoices(invoice_id,invoice_no,direction,kind,counterparty,item_name,tax_class_code,
            amount,tax_rate,tax_amount,total,issued_on,period,status,match_status,file_hash,file_name,links,resolution_no,source_event_id)
            VALUES(@id,@no,@dir,@k,@cp,@item,@tc,@amt,@rate,@tax,@tot,@io,@pe,@st,@ms,@fh,@fn,@lk,@rn,@e)",
            new[] { ("lk", (JsonNode?)links) },
            ("id", id), ("no", c.Ps("invoiceNo")), ("dir", dir), ("k", c.P["kind"]?.GetValue<string>() ?? "数电专票"),
            ("cp", c.P["counterparty"]?.GetValue<string>() ?? ""), ("item", c.P["itemName"]?.GetValue<string>() ?? ""),
            ("tc", c.P["taxClassCode"]?.GetValue<string>() ?? ""),
            ("amt", amount), ("rate", rate), ("tax", tax), ("tot", total), ("io", issued), ("pe", period),
            ("st", status), ("ms", match), ("fh", c.P["fileHash"]?.GetValue<string>() ?? ""), ("fn", c.P["fileName"]?.GetValue<string>() ?? ""),
            ("rn", (object?)c.Evt.ResolutionNo ?? DBNull.Value), ("e", c.Evt.EventId));
        if (match == "Unmatched")
            await c.Todo("TaxRisk", $"发票 {c.Ps("invoiceNo")} 四流勾稽未过：引用单据缺失或金额不符，先核对再抵扣/入账", new JsonObject { ["invoiceId"] = id }, idSuffix: id);
        c.Impact($"发票登记 {c.Ps("invoiceNo")}（{(dir == "Output" ? "销项" : "进项")}，价税合计 {total}），勾稽={match}");
    }

    private static async Task InvoiceVerified(ApplyCtx c)
    {
        var id = c.Ps("invoiceId"); var st = c.Ps("verifyStatus");
        var row = await InvoiceRow(c, id);
        await c.Exec("UPDATE proj.invoices SET verify_status=@s, verify_ref=@r WHERE invoice_id=@id",
            ("s", st), ("r", c.P["reference"]?.GetValue<string>() ?? "manual"), ("id", id));
        if (st == "Failed")
        {
            await c.Todo("TaxRisk", $"发票 {Pg.S(row["invoice_no"])} 验真失败（状态不符/红冲/作废），不得抵扣", new JsonObject { ["invoiceId"] = id }, idSuffix: id);
            if (Pg.S(row["direction"]) == "Input" && Convert.ToBoolean(row["use_confirmed"]))
            {
                // 国家税务总局公告2019年第38号：异常凭证已抵扣的先行转出
                await c.Ledger(c.Period, "TaxPayable", Pg.D(row["tax_amount"]), 0, $"进项转出（异常凭证）{Pg.S(row["invoice_no"])}");
                await c.Exec("UPDATE proj.invoices SET status='TransferredOut', use_confirmed=FALSE WHERE invoice_id=@id", ("id", id));
            }
        }
    }

    private static async Task InvoiceUsageConfirmed(ApplyCtx c)
    {
        var id = c.Ps("invoiceId");
        await c.Exec("UPDATE proj.invoices SET use_confirmed=TRUE, book_confirmed=@b, status='Confirmed' WHERE invoice_id=@id",
            ("b", c.P["bookConfirmed"]?.GetValue<bool>() ?? false), ("id", id));
        c.Impact($"进项发票 {id} 用途已确认，税额进入留抵池（勾选抵扣以电子税局为准）");
    }

    private static async Task InvoiceRedFlushed(ApplyCtx c)
    {
        var blueId = c.Ps("blueId");
        var blue = await InvoiceRow(c, blueId);
        var confirmNo = c.P["confirmNo"]?.GetValue<string>() ?? "";
        var needConfirm = Convert.ToBoolean(blue["use_confirmed"]) || Convert.ToBoolean(blue["book_confirmed"]);
        var confirmStatus = confirmNo != "" ? "Confirmed" : needConfirm ? "WaitingConfirm" : "";
        var deadline = c.Evt.OccurredAt.AddHours(72);
        await c.Exec("UPDATE proj.invoices SET status='RedFlushed' WHERE invoice_id=@id", ("id", blueId));
        await c.Exec(@"INSERT INTO proj.invoices(invoice_id,invoice_no,direction,kind,counterparty,item_name,tax_class_code,
            amount,tax_rate,tax_amount,total,issued_on,period,status,red_of,confirm_no,confirm_status,confirm_deadline,source_event_id)
            VALUES(@id,@no,@dir,@k,@cp,@item,@tc,@amt,@rate,@tax,@tot,@io,@pe,@st,@ro,@cn,@cs,@cd,@e)",
            ("id", blueId + "-R"), ("no", c.Ps("redInvoiceNo")), ("dir", Pg.S(blue["direction"])), ("k", Pg.S(blue["kind"])),
            ("cp", Pg.S(blue["counterparty"])), ("item", Pg.S(blue["item_name"])), ("tc", Pg.S(blue["tax_class_code"])),
            ("amt", -Pg.D(blue["amount"])), ("rate", Pg.D(blue["tax_rate"])), ("tax", -Pg.D(blue["tax_amount"])), ("tot", -Pg.D(blue["total"])),
            ("io", DateOnly.FromDateTime(c.Evt.OccurredAt.UtcDateTime)), ("pe", c.Period),
            ("st", Pg.S(blue["direction"]) == "Output" ? "Issued" : "Received"),
            ("ro", blueId), ("cn", confirmNo), ("cs", confirmStatus),
            ("cd", (object?)(confirmStatus == "WaitingConfirm" ? deadline.UtcDateTime : DBNull.Value)), ("e", c.Evt.EventId));
        if (Pg.S(blue["direction"]) == "Input" && Convert.ToBoolean(blue["use_confirmed"]))
        {
            await c.Ledger(c.Period, "TaxPayable", Pg.D(blue["tax_amount"]), 0, $"进项转出（红冲）{Pg.S(blue["invoice_no"])}");
            await c.Exec("UPDATE proj.invoices SET use_confirmed=FALSE WHERE invoice_id=@id", ("id", blueId));
        }
        if (confirmStatus == "WaitingConfirm")
            await c.Todo("TaxRisk", $"红字确认单待对方确认：{blueId}，72 小时内未确认自动撤销（国家税务总局公告2024年第11号）", new JsonObject { ["invoiceId"] = blueId, ["deadline"] = AtO(deadline) }, idSuffix: blueId);
        c.Impact($"蓝字发票 {blueId} 已红冲，红字票 {c.Ps("redInvoiceNo")} 入链");
    }

    private static async Task InvoiceRedConfirmed(ApplyCtx c)
    {
        var blueId = c.Ps("blueId");
        await c.Exec("UPDATE proj.invoices SET confirm_no=@cn, confirm_status='Confirmed', confirm_deadline=NULL WHERE invoice_id=@id",
            ("cn", c.Ps("confirmNo")), ("id", blueId + "-R"));
    }

    private static async Task<Dictionary<string, object?>> InvoiceRow(ApplyCtx c, string id)
    {
        var rows = await c.Rows("SELECT * FROM proj.invoices WHERE invoice_id=@id", ("id", id));
        if (rows.Count == 0) throw new InvalidOperationException("发票不存在：" + id);
        return rows[0];
    }

    // ---------- 工商合规包 ----------
    private static async Task ComplianceFiled(ApplyCtx c)
    {
        var kind = c.Ps("kind");
        var refYear = c.P["refYear"] is JsonValue yv && yv.TryGetValue(out int yi) ? yi : c.Evt.OccurredAt.Year;
        await c.ExecJ(@"INSERT INTO proj.compliance_filings(filing_id,kind,ref_year,ref_id,detail,filed_on,source_event_id)
            VALUES(@id,@k,@y,@r,@d,@on,@e)",
            new[] { ("d", c.P["detail"] ?? new JsonObject()) },
            ("id", $"CF-{c.Eid}"), ("k", kind), ("y", refYear),
            ("r", c.P["refId"]?.GetValue<string>() ?? ""), ("on", DateOnly.FromDateTime(c.Evt.OccurredAt.UtcDateTime)), ("e", c.Evt.EventId));
        // 回执入链即销项对应合规日历待办（按法定事项 kind 精确匹配，避免误关其他待办）
        var todoKind = kind switch
        {
            "AnnualReport" => "AnnualReport",
            "BeneficialOwner" => "BeneficialOwner",
            "Publicity" => "BusinessRegistry",
            _ => null
        };
        if (todoKind != null)
        {
            var before = Convert.ToInt64(await c.Scalar("SELECT COUNT(*) FROM proj.todos WHERE kind=@k AND status='Open'", ("k", todoKind)));
            if (kind == "AnnualReport")
                await c.Exec("UPDATE proj.todos SET status='Done' WHERE kind='AnnualReport' AND status='Open' AND title LIKE @like", ("like", $"%{refYear}%"));
            else if (kind == "Publicity")
                await c.Exec("UPDATE proj.todos SET status='Done' WHERE kind='BusinessRegistry' AND status='Open' AND title LIKE '%公示%'");
            else
                await c.Exec("UPDATE proj.todos SET status='Done' WHERE kind=@k AND status='Open'", ("k", todoKind));
            var after = Convert.ToInt64(await c.Scalar("SELECT COUNT(*) FROM proj.todos WHERE kind=@k AND status='Open'", ("k", todoKind)));
            var closed = before - after;
            c.Impact($"合规备案回执入链：{kind}" + (closed > 0 ? $"，同步销项 {closed} 项合规待办" : ""));
        }
        else
        {
            c.Impact($"合规备案回执入链：{kind}");
        }
    }

    private static async Task CapitalCallIssued(ApplyCtx c)
    {
        var callId = c.Ps("callId"); var party = c.Ps("partyId"); var amount = c.Pd("amount");
        var grace = Convert.ToInt32(c.Pd("graceDays"));
        var called = DateOnly.FromDateTime(c.Evt.OccurredAt.UtcDateTime);
        await c.Exec("INSERT INTO proj.capital_calls(call_id,party_id,amount,called_on,grace_deadline,status,source_event_id) VALUES(@id,@p,@a,@on,@dl,'Called',@e)",
            ("id", callId), ("p", party), ("a", amount), ("on", called), ("dl", called.AddDays(grace)), ("e", c.Evt.EventId));
        await c.Todo("CapitalCall", $"催缴书已发 {party}：缴资 {amount}，宽限至 {called.AddDays(grace)}（法定不得少于60日）", new JsonObject { ["callId"] = callId }, idSuffix: callId);
        c.Impact($"催缴书 {callId} 入链，宽限 {grace} 日");
    }

    private static async Task CapitalCallForfeited(ApplyCtx c)
    {
        var callId = c.Ps("callId");
        var rows = await c.Rows("SELECT * FROM proj.capital_calls WHERE call_id=@id", ("id", callId));
        if (rows.Count == 0) throw new InvalidOperationException("催缴书不存在");
        var call = rows[0];
        await c.Exec("UPDATE proj.capital_calls SET status='Forfeited' WHERE call_id=@id", ("id", callId));
        await c.Todo("EquityDisposal", $"失权股权处置：{Pg.S(call["party_id"])} 未缴 {Pg.D(call["amount"])}，六个月内转让或减资注销", new JsonObject { ["callId"] = callId }, idSuffix: callId);
        await c.Todo("BusinessRegistry", "失权公示待办：国家企业信用信息公示系统（决议后20个工作日内）", new JsonObject { ["callId"] = callId }, idSuffix: callId + "-pub");
        c.Impact($"股东失权决议执行：{callId}，失权通知与公示待办已生成");
    }

    private static async Task CompanyDormant(ApplyCtx c)
    {
        var until = DateOnly.Parse(c.Ps("dormantUntil"));
        await c.Exec("UPDATE proj.company SET dormant_until=@u", ("u", until));
        await c.ExecJ("INSERT INTO proj.compliance_filings(filing_id,kind,ref_year,ref_id,detail,filed_on,source_event_id) VALUES(@id,'Dormancy',@y,'',@d,@on,@e)",
            new[] { ("d", (JsonNode?)new JsonObject { ["dormantUntil"] = until.ToString("yyyy-MM-dd") }) },
            ("id", $"CF-{c.Eid}"), ("y", c.Evt.OccurredAt.Year), ("on", DateOnly.FromDateTime(c.Evt.OccurredAt.UtcDateTime)), ("e", c.Evt.EventId));
        c.Impact($"歇业备案入链：至 {until}（单次不超过3年，歇业期间仍须年报）");
    }

    private static async Task CompanyResume(ApplyCtx c)
    {
        await c.Exec("UPDATE proj.company SET dormant_until=NULL");
        await c.Exec("UPDATE proj.todos SET status='Done' WHERE kind='DormancyExpiry' AND status='Open'");
        await c.Todo("BusinessRegistry", "恢复营业公示待办：公示系统公示恢复经营", new JsonObject());
        c.Impact("恢复营业：歇业状态清除，歇业到期待办自动销项");
    }

    // ---------- 劳动社保包 / 股权双模式 ----------
    private static async Task ContractTemplateSaved(ApplyCtx c)
    {
        var tid = c.Ps("templateId");
        var ver = Convert.ToInt32(await c.Scalar("SELECT COALESCE(MAX(version),0)+1 FROM proj.contract_templates WHERE template_id=@t", ("t", tid)));
        await c.Exec("UPDATE proj.contract_templates SET status='Superseded' WHERE template_id=@t AND status='Active'", ("t", tid));
        var notes = c.P["legalNotes"]?.GetValue<string>() ?? "";
        await c.ExecJ(@"INSERT INTO proj.contract_templates(template_id,version,name,category,body,variables,legal_notes,status,resolution_no,created_at,source_event_id)
            VALUES(@t,@v,@n,@c,@b,@va,@ln,'Active',@rn,@ts,@e)",
            new[] { ("va", c.P["variables"] ?? new JsonArray()) },
            ("t", tid), ("v", ver), ("n", c.Ps("name")), ("c", c.Ps("category")), ("b", c.Ps("body")), ("ln", notes),
            ("rn", c.Evt.ResolutionNo ?? ""), ("ts", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        c.Impact($"合同模板 {tid} 第 {ver} 版生效（旧版留痕可追溯）");
    }

    private static async Task EquityModeSet(ApplyCtx c)
    {
        var mode = c.Ps("mode");
        await c.ExecJ("UPDATE proj.company SET equity_mode=@m, equity_absolute=@a",
            new[] { ("a", (JsonNode?)(c.P["absolute"] ?? new JsonObject())) }, ("m", mode));
        c.Impact($"股权计量模式切换为 {(mode == "Absolute" ? "绝对值（金额）" : "百分比")}，由章程修正决议规定；分红候选稿下次重算生效");
    }

    // ---------- 增资稀释影响台账 ----------
    private static async Task RecordDilution(ApplyCtx c, List<ApplyCtx.Pos> before, List<ApplyCtx.Pos> after)
    {
        var tb = before.Where(p => p.Status == "Normal").Sum(p => p.Subscribed);
        var ta = after.Where(p => p.Status == "Normal").Sum(p => p.Subscribed);
        if (tb <= 0 || ta <= 0 || tb == ta) return;
        foreach (var p in before.Where(p => p.Status == "Normal"))
        {
            var na = after.FirstOrDefault(x => x.PartyId == p.PartyId);
            var rb = Math.Round(p.Subscribed / tb, 6); var ra = Math.Round((na?.Subscribed ?? 0) / ta, 6);
            if (rb == ra) continue;
            await c.Exec(@"INSERT INTO proj.dilution_impacts(party_id,before_ratio,after_ratio,subscribed,paid_in,source_event_id)
                VALUES(@p,@rb,@ra,@s,@pi,@e)",
                ("p", p.PartyId), ("rb", rb), ("ra", ra), ("s", na?.Subscribed ?? 0m), ("pi", na?.PaidIn ?? 0m), ("e", c.Evt.EventId));
        }
    }
}