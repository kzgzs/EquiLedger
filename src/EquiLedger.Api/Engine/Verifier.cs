// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Api;
using EquiLedger.Core;
using EquiLedger.Storage;
using Npgsql;

namespace EquiLedger.Engine;

/// <summary>全量复算校验器：哈希链连续性 + 签名验证 + 事件重放重建投影 + 逐表比对（A2/A3）。</summary>
public class Verifier
{
    private readonly Db _db;
    private readonly EventStore _store;
    // 1.8.0 进程级闸：并行测试/多请求下同一时刻仅一个临时库重建，避免 CREATE DATABASE 模板锁排队超时
    private static readonly SemaphoreSlim VerifyGate = new(1, 1);
    public Verifier(Db db, EventStore store) { _db = db; _store = store; }

    // 参与比对的确定性投影表（sessions/accounts 为运营身份数据，notifications 只比内容）
    private static readonly string[] Tables =
    {
        "company", "parties", "relations", "resolutions", "rule_versions", "cap_versions", "cap_positions",
        "ledger", "period_locks", "calc_results", "dividend_plans", "employees", "payroll_runs", "payroll_lines",
        "fixed_assets", "depreciation_runs", "materials", "warehouses", "stock_balances", "stock_moves", "equipment", "production_orders",
        "purchase_requests", "purchase_orders", "purchase_deliveries", "purchase_inspections", "purchase_payments", "loans", "loan_interest", "tax_returns", "notify_groups", "notify_bindings",
        "reports",
        "contracts", "contract_milestones", "donations", "tax_policies", "module_states", "todos", "bank_flows", "whitelist_accounts", "investors",
        "evidence_files", "routine_usage", "impact_lists", "sales_orders", "commissions", "bonuses", "access_logs", "legal_library", "external_investments",
        "ip_rights", "ip_events_log", "intangible_assets", "amort_runs", "esop_plans", "esop_virtual_dividends",
        "devices", "scan_packets", "scan_reviews", "piece_records", "quality_records", "logistics_scans",
        "handovers", "emergency_cases", "archives", "form_templates",
        "seals", "seal_usages", "sign_records", "passkey_credentials", "signed_docs",
        "vat_credit_carryforward", "tax_region_rates", "revenue_gross",
        "invoices", "dilution_impacts", "capital_calls", "contract_templates", "compliance_filings"
    };
    // 邀请令牌/会话/账号/设备密钥为运营态：临时库重放会生成但不参与比对（正式库亦不清空）

    public record TableDiff(string Table, long Missing, long Extra);
    public record Report(bool ChainOk, bool SignaturesOk, int EventsChecked, List<string> ChainErrors,
        List<TableDiff> Diffs, bool Ok, DateTimeOffset At);

    public async Task<Report> Verify()
    {
        await VerifyGate.WaitAsync();
        try { return await VerifyCore(); }
        finally { VerifyGate.Release(); }
    }

    private async Task<Report> VerifyCore()
    {
        return await _store.WithLock(async () =>
        {
            var events = await _store.ReadAll();
            var chainErrors = new List<string>();
            var prev = HashChain.Genesis;
            var sigOk = true;

            await using var app = _db.App();
            var pubKeys = (await app.Rows("SELECT user_id,pub_key FROM proj.accounts")).ToDictionary(r => Pg.S(r["user_id"]), r => Pg.S(r["pub_key"]));

            foreach (var e in events)
            {
                var expect = HashChain.ComputeEventHash(prev, e.EventId.ToString(), e.Type, e.ActorId, e.OccurredAt, e.ResolutionNo, e.Evidence, e.Payload, e.RuleRefs);
                if (expect != e.Hash || e.PrevHash != prev)
                    chainErrors.Add($"seq={e.Seq} 哈希链断裂（存储哈希 {e.Hash[..12]}… ≠ 重算 {expect[..12]}…）");
                if (pubKeys.TryGetValue(e.ActorId, out var pk))
                {
                    if (!Crypto.Verify(pk, e.Hash, e.Signature)) { sigOk = false; chainErrors.Add($"seq={e.Seq} 签名验证失败（actor={e.ActorId}）"); }
                }
                prev = e.Hash;
            }

            // 1.8.0 隔离复算：临时数据库重放重建＋逐表行多重集比对；正式 proj 表全程只读（不 TRUNCATE、无清空/重建风险）
            var tmpName = "equi_verify_" + Guid.NewGuid().ToString("N")[..12];
            var tmpCs = new NpgsqlConnectionStringBuilder(_db.OwnerCs) { Database = tmpName }.ConnectionString;
            var initPath = Environment.GetEnvironmentVariable("EQUI_INIT_SQL") ?? "/app/db/init.sql";
            var tmpDb = new Db(tmpCs, tmpCs, initPath);
            await using (var owner = _db.Owner())
                await owner.Exec($"CREATE DATABASE {tmpName} TEMPLATE template0");
            var diffs = new List<TableDiff>();
            try
            {
                await tmpDb.InitAsync();
                await using (var app2 = tmpDb.App())
                {
                    await using var tx = await app2.BeginTransactionAsync();
                    foreach (var e in events)
                    {
                        var ctx = new ApplyCtx(app2, tx, e);
                        await Projection.Apply(ctx);
                        await Propagation.Run(ctx);
                    }
                    await tx.CommitAsync();
                }
                // 系统预置法务知识为确定性参考数据：重建后同样注入，再参与比对
                await LegalSeed.EnsureAsync(tmpDb);
                await TaxRegionSeed.EnsureAsync(tmpDb);
                await using var prod = _db.Owner();
                await using var tmpc = tmpDb.Owner();
                // 1.8.1 个人签署证据复验：链内 Passkey 断言三件套＋公钥/challenge/rpId 离线复验签
                foreach (var sr in await tmpc.Rows("SELECT assertion_authdata,assertion_clientdata,assertion_sig,assertion_challenge,pubkey_b64,rp_id FROM proj.sign_records WHERE assertion_sig<>''"))
                {
                    var cd = WebAuthn.FromB64Url(Pg.S(sr["assertion_clientdata"]));
                    var origin = JsonNode.Parse(System.Text.Encoding.UTF8.GetString(cd))!["origin"]?.GetValue<string>() ?? "";
                    if (!WebAuthn.VerifyAssertion(WebAuthn.FromB64Url(Pg.S(sr["assertion_authdata"])), cd,
                        WebAuthn.FromB64Url(Pg.S(sr["assertion_sig"])), Pg.S(sr["pubkey_b64"]), Pg.S(sr["assertion_challenge"]), origin, Pg.S(sr["rp_id"])))
                    { sigOk = false; chainErrors.Add("个人签署证据复验失败（sign_records Passkey 断言）"); }
                }
                foreach (var t in Tables)
                {
                    var a = await prod.Rows($"SELECT * FROM proj.{t}");
                    var b = await tmpc.Rows($"SELECT * FROM proj.{t}");
                    var (missing, extra) = MultisetDiff(a, b);
                    if (missing > 0 || extra > 0) diffs.Add(new TableDiff(t, missing, extra));
                }
                // notifications 内容比对（推送状态为运营数据，不参与）
                var na = await prod.Rows("SELECT channel,summary,source_event_id FROM proj.notifications");
                var nb = await tmpc.Rows("SELECT channel,summary,source_event_id FROM proj.notifications");
                var (nMissing, _) = MultisetDiff(na, nb);
                if (nMissing > 0) diffs.Add(new TableDiff("notifications", nMissing, 0));
            }
            finally
            {
                await using var owner = _db.Owner();
                await owner.Exec($"DROP DATABASE IF EXISTS {tmpName} WITH (FORCE)");
            }

            var ok = chainErrors.Count == 0 && sigOk && diffs.Count == 0;
            return new Report(chainErrors.Count == 0, sigOk, events.Count, chainErrors, diffs, ok, DateTimeOffset.UtcNow);
        });
    }

    /// <summary>1.8.0 显式修复（操作员确认后调用）：单事务内清空正式投影并从事件流重放，原子提交；失败整体回滚。日常 Verify 保持只读。</summary>
    public async Task<bool> Repair()
    {
        await VerifyGate.WaitAsync();
        try
        {
            return await _store.WithLock(async () =>
            {
                var events = await _store.ReadAll();
                await using var owner = _db.Owner();
                await using var tx = await owner.BeginTransactionAsync();
                await owner.ExecTx($"TRUNCATE {string.Join(",", Tables.Select(t => "proj." + t))}, proj.invites, proj.notifications RESTART IDENTITY CASCADE", tx);
                foreach (var e in events)
                {
                    var ctx = new ApplyCtx(owner, tx, e);
                    await Projection.Apply(ctx);
                    await Propagation.Run(ctx);
                }
                await tx.CommitAsync();
                await LegalSeed.EnsureAsync(_db);
                await TaxRegionSeed.EnsureAsync(_db);
                return true;
            });
        }
        finally { VerifyGate.Release(); }
    }

    /// <summary>行多重集比对：missing=正式有而重建缺（重放丢失），extra=重建多出（重放虚构）。行按列名序＋不变格式规范化。</summary>
    private static (long Missing, long Extra) MultisetDiff(List<Dictionary<string, object?>> prod, List<Dictionary<string, object?>> rebuilt)
    {
        var count = new Dictionary<string, long>();
        foreach (var r in prod) { var k = RowKey(r); count[k] = count.GetValueOrDefault(k) + 1; }
        foreach (var r in rebuilt) { var k = RowKey(r); count[k] = count.GetValueOrDefault(k) - 1; }
        long missing = 0, extra = 0;
        foreach (var v in count.Values) { if (v > 0) missing += v; else extra -= v; }
        return (missing, extra);
    }

    private static string RowKey(Dictionary<string, object?> r) => string.Join("\u0001",
        r.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value switch
        {
            null or DBNull => "\u0000",
            DateTime dt => dt.ToUniversalTime().ToString("O"),
            DateTimeOffset dto => dto.UtcDateTime.ToString("O"),
            decimal d => d.ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonNode j => j.ToJsonString(),
            _ => Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture) ?? ""
        }));

    /// <summary>司法友好证据包：事件链 + 公钥与签名 + 锚定记录 + 复算说明。</summary>
    public async Task<JsonObject> EvidencePackage()
    {
        var events = await _store.ReadAll();
        await using var conn = _db.App();
        var accounts = await conn.Rows("SELECT user_id,display_name,role,pub_key FROM proj.accounts");
        var anchors = await conn.Rows("SELECT upto_seq,head_hash,anchored_at,anchor_ref FROM events.anchors ORDER BY id");
        var arr = new JsonArray();
        foreach (var e in events)
            arr.Add(new JsonObject
            {
                ["seq"] = e.Seq, ["eventId"] = e.EventId.ToString(), ["type"] = e.Type, ["actor"] = e.ActorId,
                ["occurredAt"] = e.OccurredAt.ToString("O"), ["resolutionNo"] = e.ResolutionNo,
                ["evidence"] = e.Evidence.DeepClone(), ["payload"] = e.Payload.DeepClone(),
                ["ruleRefs"] = e.RuleRefs.DeepClone(), ["prevHash"] = e.PrevHash, ["hash"] = e.Hash, ["signature"] = e.Signature
            });
        return new JsonObject
        {
            ["attribution"] = HashChain.Attribution,
            ["exportedAt"] = DateTimeOffset.UtcNow.ToString("O"),
            ["chainAlgorithm"] = "SHA-256(prevHash | canonicalJSON(core))，签名 ECDSA P-256 / SHA-256",
            ["replayInstructions"] = "按 seq 顺序重放 payload 至投影即可复现全部报表；每条事件哈希可由 prevHash 与核心字段独立重算验证",
            ["accounts"] = new JsonArray(accounts.Select(a => (JsonNode)new JsonObject
            { ["userId"] = Pg.S(a["user_id"]), ["displayName"] = Pg.S(a["display_name"]), ["role"] = Pg.S(a["role"]), ["publicKey"] = Pg.S(a["pub_key"]) }).ToArray()),
            ["anchors"] = new JsonArray(anchors.Select(a => (JsonNode)new JsonObject
            { ["uptoSeq"] = Convert.ToInt64(a["upto_seq"]), ["headHash"] = Pg.S(a["head_hash"]), ["anchoredAt"] = ((DateTime)a["anchored_at"]!).ToString("O"), ["ref"] = Pg.S(a["anchor_ref"]) }).ToArray()),
            ["events"] = arr
        };
    }
}