// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Core;
using EquiLedger.Engine;
using EquiLedger.Governance;
using EquiLedger.Storage;
using Npgsql;

namespace EquiLedger.Api;

public static class Endpoints
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string code, DateTime exp)> Captchas = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int n, DateTime until)> Lockouts = new();
    // 1.9.7 集团/第三方只读拉取：equi=标准快照接口；third=按配置的请求方式/头/体调用对方 API
    private static async Task<HttpResponseMessage> GroupFetch(HttpClient http, string kind, string url, string token, string method, JsonObject headers, string reqBody, int depth = 0)
    {
        var full = kind == "equi" ? url + "/api/group/snapshot?token=" + Uri.EscapeDataString(token) + "&depth=" + depth : url;
        var msg = new HttpRequestMessage(method == "POST" ? HttpMethod.Post : HttpMethod.Get, full);
        foreach (var kv in headers) if (kv.Value != null) msg.Headers.TryAddWithoutValidation(kv.Key, kv.Value.ToString());
        if (method == "POST") msg.Content = new StringContent(reqBody, System.Text.Encoding.UTF8, "application/json");
        return await http.SendAsync(msg);
    }
    // 字段路径取值：点分路径＋数组下标，如 Result.Rows.0.FAmount
    private static JsonNode? JPath(JsonNode? root, string path)
    {
        var cur = root;
        foreach (var seg in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (cur is JsonObject o) cur = o[seg];
            else if (cur is JsonArray a && int.TryParse(seg, out var i)) cur = i >= 0 && i < a.Count ? a[i] : null;
            else return null;
        }
        return cur;
    }
    // 2.2.2 第三方快照字段映射（ overview 与递归快照共用）
    private static JsonObject GroupThirdSnap(JsonNode doc, JsonObject mp)
    {
        JsonNode? M(string key) => (mp[key] != null ? JPath(doc, mp[key]!.GetValue<string>()) : JPath(doc, key))?.DeepClone();
        return new JsonObject
        {
            ["third"] = true,
            ["company"] = new JsonObject { ["name"] = M("company.name") ?? "", ["registeredCapital"] = M("company.registeredCapital") ?? 0 },
            ["period"] = M("period") ?? DateTime.UtcNow.ToString("yyyy-MM"),
            ["totalAssets"] = M("totalAssets") ?? 0, ["totalLiabilities"] = M("totalLiabilities") ?? 0, ["totalEquity"] = M("totalEquity") ?? 0,
            ["netProfit"] = M("netProfit") ?? 0, ["employeeCount"] = M("employeeCount") ?? 0, ["openTodos"] = M("openTodos") ?? 0, ["eventCount"] = M("eventCount") ?? 0,
            ["balanced"] = M("balanced") ?? true,
            ["shareholders"] = M("shareholders") ?? new JsonArray(),
            ["recentEvents"] = M("recentEvents") ?? new JsonArray()
        };
    }
    // 2.2.3 采购单含税估值（验收优先，与 /api/arap 同口径）
    private static async Task<decimal> PoValue(Npgsql.NpgsqlConnection conn, Dictionary<string, object?> po)
    {
        decimal val = 0;
        var ins = await conn.Rows("SELECT accepted FROM proj.purchase_inspections WHERE po_no=@p", ("p", Pg.S(po["po_no"])));
        var src = ins.Count > 0 ? ins.Select(i => Pg.J(i["accepted"])).ToList() : new List<JsonNode> { Pg.J(po["items"]) };
        foreach (var arr in src)
            foreach (var it in arr as JsonArray ?? new JsonArray())
            {
                var q = Convert.ToDecimal(it!["qty"]!.ToString()); var u = Convert.ToDecimal(it["unitPrice"]!.ToString());
                var r = it["taxRate"] is null ? 0m : Convert.ToDecimal(it["taxRate"]!.ToString());
                val += Math.Round(q * u, 2) + Math.Round(Math.Round(q * u, 2) * r, 2);
            }
        return val;
    }
    // 2.2.2 递归只读快照：depth>0 时逐层下拉直接下级的快照（凭证逐跳保管、不出服务端）；depth 上限防环
    public static async Task<JsonObject> GroupSnapshot(Db db, int depth)
    {
        await using var conn = db.App();
        var company = (await conn.Rows("SELECT name,registered_capital FROM proj.company WHERE id=1")).FirstOrDefault();
        var period = DateTime.UtcNow.ToString("yyyy-MM");
        var all = await conn.Rows("SELECT * FROM proj.ledger ORDER BY id");
        var chart = await conn.Rows("SELECT * FROM proj.chart_of_accounts ORDER BY code");
        var cum = Finance.Sums(all, r => Pg.S(r["period"]).CompareTo(period) <= 0);
        var per = Finance.Sums(all, r => Pg.S(r["period"]) == period);
        var bs = Finance.BalanceSheet(cum, chart); var inc = Finance.Income(per, per, chart);
        var cap = await conn.Rows(@"SELECT cp.party_id,pa.name,cp.ratio,cp.status FROM proj.cap_positions cp JOIN proj.parties pa ON pa.party_id=cp.party_id
            WHERE cp.cap_version=(SELECT MAX(version) FROM proj.cap_versions) ORDER BY cp.ratio DESC");
        var empCount = await conn.Scalar("SELECT COUNT(*) FROM proj.employees WHERE leave_date IS NULL");
        var todoCount = await conn.Scalar("SELECT COUNT(*) FROM proj.todos WHERE status='Open'");
        var evCount = await conn.Scalar("SELECT COUNT(*) FROM events.event_log");
        var recent = await conn.Rows("SELECT event_type,occurred_at FROM events.event_log ORDER BY seq DESC LIMIT 10");
        // 2.2.3 内部往来候选：按本层"集团内部往来对象名录"提取未收/未付余额（供合并工作底稿一键抵消）
        var internals = (await conn.Rows("SELECT name FROM proj.group_internal_parties")).Select(r => Pg.S(r["name"])).ToHashSet();
        decimal iRecv = 0, iPay = 0;
        if (internals.Count > 0)
        {
            foreach (var o in await conn.Rows("SELECT customer,amount,collected FROM proj.sales_orders"))
                if (internals.Contains(Pg.S(o["customer"]))) iRecv += Pg.D(o["amount"]) - Pg.D(o["collected"]);
            foreach (var po in await conn.Rows("SELECT po_no,supplier,paid_amount,items FROM proj.purchase_orders"))
                if (internals.Contains(Pg.S(po["supplier"]))) iPay += Math.Max(0, await PoValue(conn, po) - Pg.D(po["paid_amount"]));
        }
        var snap = new JsonObject
        {
            ["company"] = company is null ? null : new JsonObject { ["name"] = Pg.S(company["name"]), ["registeredCapital"] = Pg.D(company["registered_capital"]) },
            ["period"] = period, ["totalAssets"] = bs["totalAssets"]?.DeepClone(), ["totalLiabilities"] = bs["totalLiabilities"]?.DeepClone(), ["totalEquity"] = bs["totalEquity"]?.DeepClone(), ["balanced"] = bs["balanced"]?.DeepClone(),
            ["netProfit"] = inc["period"]?["netProfit"]?.DeepClone(),
            ["shareholders"] = new JsonArray(cap.Select(r => (JsonNode)new JsonObject { ["partyId"] = Pg.S(r["party_id"]), ["name"] = Pg.S(r["name"]), ["ratio"] = Pg.D(r["ratio"]), ["status"] = Pg.S(r["status"]) }).ToArray()),
            ["employeeCount"] = Convert.ToInt64(empCount), ["openTodos"] = Convert.ToInt64(todoCount), ["eventCount"] = Convert.ToInt64(evCount),
            ["recentEvents"] = new JsonArray(recent.Select(r => (JsonNode)new JsonObject { ["type"] = Pg.S(r["event_type"]), ["at"] = r["occurred_at"]?.ToString() }).ToArray())
        };
        snap["internalReceivable"] = iRecv;
        snap["internalPayable"] = iPay;
        if (depth > 0)
        {
            var kids = await conn.Rows("SELECT * FROM proj.group_children WHERE enabled=TRUE ORDER BY id");
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var arr = new JsonArray();
            foreach (var k in kids)
            {
                var kind = Pg.S(k["kind"]);
                try
                {
                    var resp = await GroupFetch(http, kind, Pg.S(k["base_url"]), Pg.S(k["token"]), Pg.S(k["http_method"]),
                        (Pg.J(k["auth_headers"]) as JsonObject) ?? new JsonObject(), Pg.S(k["req_body"]), depth - 1);
                    if (resp.IsSuccessStatusCode)
                    {
                        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync())!.AsObject();
                        arr.Add(new JsonObject { ["name"] = Pg.S(k["name"]), ["kind"] = kind, ["ok"] = true, ["snapshot"] = kind == "third" ? GroupThirdSnap(doc, (Pg.J(k["map"]) as JsonObject) ?? new JsonObject()) : doc });
                    }
                    else arr.Add(new JsonObject { ["name"] = Pg.S(k["name"]), ["kind"] = kind, ["ok"] = false, ["error"] = $"下级拒绝（{(int)resp.StatusCode}）：凭证可能已被吊销" });
                }
                catch (Exception ex) { arr.Add(new JsonObject { ["name"] = Pg.S(k["name"]), ["kind"] = kind, ["ok"] = false, ["error"] = "无法连接：" + ex.Message }); }
            }
            snap["childrenSummary"] = arr;
        }
        return snap;
    }
    private static async Task<Caller?> Auth(HttpRequest req, Db db)
    {
        var h = req.Headers.Authorization.ToString();
        if (!h.StartsWith("Bearer ")) return null;
        var token = h[7..];
        await using var conn = db.App();
        var rows = await conn.Rows(@"SELECT a.user_id,a.role,a.party_id,a.enabled,a.frozen,s.last_seen FROM proj.sessions s
            JOIN proj.accounts a ON a.user_id=s.user_id WHERE s.token=@t", ("t", token));
        if (rows.Count == 0) return null;
        // 1.9.1 员工/部门主管无系统登录入口：既有员工会话一律失效
        if (Pg.S(rows[0]["role"]) == "Employee") return null;
        // 1.7.2 空闲自动退出：30分钟无操作会话失效（刷新页面也不会恢复登录态）
        if (DateTime.UtcNow - (DateTime)rows[0]["last_seen"]! > TimeSpan.FromMinutes(30))
        {
            await conn.Exec("DELETE FROM proj.sessions WHERE token=@t", ("t", token));
            return null;
        }
        await conn.Exec("UPDATE proj.sessions SET last_seen=@now WHERE token=@t", ("now", DateTime.UtcNow), ("t", token));
        var r = rows[0];
        return new Caller(Pg.S(r["user_id"]), Pg.S(r["role"]), r["party_id"] as string, (bool)r["enabled"]!, (bool)r["frozen"]!);
    }

    private static IResult Deny(string msg) => Results.Json(new { error = msg }, statusCode: 403);

    // jsonb 列以字符串返回，统一解析为结构化 JSON 供前端直接使用
    private static object? JVal(object? v)
    {
        if (v is string s && (s.StartsWith('{') || s.StartsWith('[')))
        {
            try { return JsonNode.Parse(s) ?? v; } catch { return v; }
        }
        return v;
    }
    private static List<Dictionary<string, object?>> JRows(IEnumerable<Dictionary<string, object?>> rows) =>
        rows.Select(r => r.ToDictionary(k => k.Key, k => JVal(k.Value))).ToList();
    private static Dictionary<string, object?>? JRow(Dictionary<string, object?>? r) =>
        r?.ToDictionary(k => k.Key, k => JVal(k.Value));

    public static void Map(WebApplication app, Db db, EventStore store, Verifier verifier)
    {
        // ---------- 设立向导（仅一次） ----------
        app.MapPost("/api/setup", async (JsonObject body) =>
        {
            var draft = new EventStore.Draft("CompanyFounded", "founder", null,
                body["evidence"] ?? new JsonArray(new JsonObject { ["name"] = "公司章程与股东协议", ["hash"] = HashChain.Sha256(body.ToJsonString()) }),
                body);
            try
            {
                await using var conn = db.App();
                await Guard.Validate(conn, draft, new Caller("founder", "Founder", null, true, false));
                var e = await store.Append(draft);
                SetupState.Founded = true; // 设立后向导代码不再下发（/wizard.js 404）
                return Results.Json(new { ok = true, eventId = e.EventId, hash = e.Hash });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });

        app.MapPost("/api/login", async (JsonObject body) =>
        {
            if (LicenseGate.UiLocked) return Deny("授权未激活或已失效：请先在授权页输入授权证书激活");
            var username = body["username"]?.GetValue<string>() ?? "";
            // 登录验证码（数字+字母）+ 失败锁定：防脚本撞库
            var cid = body["captchaId"]?.GetValue<string>() ?? "";
            var ctext = (body["captchaText"]?.GetValue<string>() ?? "").Trim().ToUpperInvariant();
            if (!Captchas.TryRemove(cid, out var cap) || cap.exp < DateTime.UtcNow || cap.code != ctext)
                return Results.Json(new { error = "验证码错误或已过期，请刷新重试" }, statusCode: 401);
            if (Lockouts.TryGetValue(username, out var lk) && lk.until > DateTime.UtcNow)
                return Results.Json(new { error = "失败次数过多，账号临时锁定10分钟" }, statusCode: 403);
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT * FROM proj.accounts WHERE username=@u", ("u", username));
            if (rows.Count > 0 && Pg.S(rows[0]["role"]) == "Employee")
                return Results.Json(new { error = "员工/部门主管无系统登录入口：须自愿入股或公司邀请，经董事/股东线上决议后由操作员开通治理角色账号" }, statusCode: 403);
            if (rows.Count == 0 || Pg.S(rows[0]["status"]) == "Pending" || !Crypto.VerifyPassword(body["password"]?.GetValue<string>() ?? "", Pg.S(rows[0]["pwd_hash"])))
            {
                var n = (Lockouts.TryGetValue(username, out var cur) ? cur.n : 0) + 1;
                Lockouts[username] = (n, n >= 5 ? DateTime.UtcNow.AddMinutes(10) : DateTime.MinValue);
                return Results.Json(new { error = Pg.S(rows.Count > 0 ? rows[0]["status"] : "") == "Pending" ? "账号待激活：请通过操作员发送的邀请链接自行设置密码" : "用户名或密码错误" }, statusCode: 401);
            }
            Lockouts.TryRemove(username, out _);
            if (!(bool)rows[0]["enabled"]!) return Results.Json(new { error = "账号已停用" }, statusCode: 403);
            var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            await conn.Exec("INSERT INTO proj.sessions(token,user_id,created_at,last_seen) VALUES(@t,@u,@now,@now)", ("t", token), ("u", rows[0]["user_id"]), ("now", DateTime.UtcNow));
            return Results.Json(new { token, userId = rows[0]["user_id"], role = rows[0]["role"], displayName = rows[0]["display_name"], frozen = rows[0]["frozen"], partyId = rows[0]["party_id"] is DBNull ? null : rows[0]["party_id"] });
        });

        // 登录验证码：服务端生成数字+字母 SVG，5分钟一次性
        app.MapGet("/api/captcha", () =>
        {
            const string chars = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
            var code = new string(Enumerable.Range(0, 4).Select(_ => chars[System.Security.Cryptography.RandomNumberGenerator.GetInt32(chars.Length)]).ToArray());
            var id = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
            Captchas[id] = (code, DateTime.UtcNow.AddMinutes(5));
            var rnd = new Random();
            var glyphs = string.Join("", code.Select((ch, i) => $"<text x='{12 + i * 26}' y='{30 + rnd.Next(-4, 5)}' font-size='24' font-family='Consolas,monospace' fill='#3a4a6b' transform='rotate({rnd.Next(-18, 19)} {12 + i * 26} 30)'>{ch}</text>"));
            var noise = string.Join("", Enumerable.Range(0, 5).Select(_ => $"<line x1='{rnd.Next(0, 110)}' y1='{rnd.Next(0, 44)}' x2='{rnd.Next(0, 110)}' y2='{rnd.Next(0, 44)}' stroke='#9aa7c7' stroke-width='1'/>"));
            var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='118' height='44'><rect width='118' height='44' fill='#eef1f8'/>{noise}{glyphs}</svg>";
            return Results.Json(new { id, svg });
        });

        // 1.8.2 授权矩阵：员工仅本人数据＋治理公示；敏感业务读集中拦截（端点×角色矩阵见本地 授权矩阵.md）
        var empDenied = new[] { "/api/dashboard", "/api/cap", "/api/events", "/api/calcs", "/api/dividends", "/api/rules", "/api/ledger", "/api/chart", "/api/vouchers", "/api/reports", "/api/trial-balance", "/api/arap", "/api/assets", "/api/stock", "/api/equipment", "/api/production", "/api/resource-plan", "/api/purchase", "/api/loans", "/api/tax-returns", "/api/tax-return", "/api/notify-groups", "/api/notify-logs", "/api/complaints", "/api/devices", "/api/scan-packets", "/api/scan-logs", "/api/scan-reviews", "/api/quality", "/api/logistics", "/api/piece-records", "/api/ip-rights", "/api/ip-detail", "/api/intangibles", "/api/employees", "/api/payroll", "/api/contracts", "/api/seals", "/api/signed-docs", "/api/verify", "/api/esop-plans", "/api/esop-dividends" };
        app.Use(async (ctx, next) =>
        {
            var tok = ctx.Request.Headers.Authorization.ToString();
            if (tok.StartsWith("Bearer ") && ctx.Request.Path.StartsWithSegments("/api"))
            {
                await using var mc = db.App();
                var rr = await mc.Rows("SELECT a.role FROM proj.sessions s JOIN proj.accounts a ON a.user_id=s.user_id WHERE s.token=@t", ("t", tok[7..]));
                if (rr.Count > 0 && Pg.S(rr[0]["role"]) == "Employee" && empDenied.Any(p => ctx.Request.Path.StartsWithSegments(p)))
                {
                    ctx.Response.StatusCode = 403;
                    await ctx.Response.WriteAsJsonAsync(new { error = "无权访问：员工仅可读取本人数据与治理公示（决议/待办/通知/法务库/本人档案）" });
                    return;
                }
            }
            await next();
        });

        app.MapGet("/api/me", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            return c is null ? Deny("未登录") : Results.Json(new { c.UserId, c.Role, c.PartyId, c.Enabled, c.Frozen });
        });

        // ---------- 邀请激活/重置与个人凭据：操作员只发一次性链接，密码/操作密码本人自设、操作员不可见 ----------
        app.MapGet("/api/invite-info", async (string token) =>
        {
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT i.user_id,i.kind,i.used,i.expires_at,a.display_name,a.role FROM proj.invites i JOIN proj.accounts a ON a.user_id=i.user_id WHERE i.token=@t", ("t", token));
            if (rows.Count == 0) return Results.Json(new { error = "链接无效" }, statusCode: 404);
            var r = rows[0];
            if ((bool)r["used"]! || Convert.ToDateTime(r["expires_at"]) < DateTime.UtcNow) return Results.Json(new { error = "链接已使用或已过期，请操作员重新发送" }, statusCode: 410);
            return Results.Json(new { userId = r["user_id"], displayName = r["display_name"], role = r["role"], kind = r["kind"] });
        });

        app.MapPost("/api/invite-accept", async (JsonObject body) =>
        {
            var token = body["token"]?.GetValue<string>() ?? "";
            await using var conn = db.App();
            var iv = await conn.Rows("SELECT * FROM proj.invites WHERE token=@t", ("t", token));
            if (iv.Count == 0) return Results.Json(new { error = "链接无效" }, statusCode: 404);
            var userId = Pg.S(iv[0]["user_id"]); var kind = Pg.S(iv[0]["kind"]);
            var acc = await conn.Rows("SELECT role,party_id,enabled,frozen FROM proj.accounts WHERE user_id=@u", ("u", userId));
            if (acc.Count == 0) return Results.Json(new { error = "账号不存在" }, statusCode: 404);
            var pwd = body["password"]?.GetValue<string>() ?? "";
            var op = body["opSecret"]?.GetValue<string>() ?? "";
            if (kind is "activate" or "reset_login" && pwd.Length < 8) return Results.Json(new { error = "登录密码至少8位" }, statusCode: 400);
            if (kind is "activate" or "reset_op" && op.Length < 8) return Results.Json(new { error = "操作密码至少8位" }, statusCode: 400);
            var type = kind switch { "activate" => "AccountActivated", "reset_login" => "LoginPasswordReset", _ => "OpSecretReset" };
            var payload = new JsonObject { ["token"] = token, ["userId"] = userId };
            if (kind is "activate" or "reset_login") payload["pwdHash"] = Crypto.HashPassword(pwd);
            if (kind is "activate" or "reset_op") payload["opHash"] = Crypto.HashPassword(op);
            var caller = new Caller(userId, Pg.S(acc[0]["role"]), acc[0]["party_id"] as string, (bool)acc[0]["enabled"]!, (bool)acc[0]["frozen"]!);
            var draft = new EventStore.Draft(type, userId, null, new JsonArray(new JsonObject { ["name"] = "本人凭据自设", ["hash"] = HashChain.Sha256(token + userId) }), payload);
            try
            {
                await using var c2 = db.App();
                await Guard.Validate(c2, draft, caller);
                var e = await store.Append(draft);
                return Results.Json(new { ok = true, hash = e.Hash });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message }, statusCode: 403); }
        });

        app.MapPost("/api/invite", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可发起邀请/重置（只发链接，不能获知密码）");
            var userId = body["userId"]?.GetValue<string>() ?? "";
            var kind = body["kind"]?.GetValue<string>() ?? "reset_login";
            var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            var draft = new EventStore.Draft("ResetInvited", c.UserId, null, new JsonArray(), new JsonObject { ["userId"] = userId, ["kind"] = kind, ["token"] = token });
            try
            {
                await using var conn = db.App();
                await Guard.Validate(conn, draft, c);
                await store.Append(draft);
                return Results.Json(new { ok = true, token, link = $"/#invite={token}" });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message }, statusCode: 403); }
        });

        app.MapGet("/api/invites", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可查看邀请链接");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT i.token,i.user_id,i.kind,i.expires_at,i.used,a.display_name,a.status FROM proj.invites i JOIN proj.accounts a ON a.user_id=i.user_id ORDER BY i.expires_at DESC LIMIT 100")));
        });

        app.MapGet("/api/accounts", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可管理账号（且不可查看任何密码）");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT user_id,username,display_name,role,party_id,status,enabled,frozen,(op_hash IS NOT NULL) AS has_op FROM proj.accounts ORDER BY username")));
        });

        app.MapGet("/api/my-profile", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var r = (await conn.Rows("SELECT user_id,display_name,role,party_id,real_name,id_number,op_hash,status,bank_account,social_account,wechat,alipay,dingtalk,email FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)))[0];
            var id = Pg.S(r["id_number"]);
            return Results.Json(new
            {
                userId = r["user_id"], displayName = r["display_name"], role = r["role"], partyId = r["party_id"] is DBNull ? null : r["party_id"],
                realName = r["real_name"], idMasked = id.Length >= 10 ? id[..6] + "********" + id[^4..] : id,
                hasOp = r["op_hash"] is not DBNull, status = r["status"],
                bankAccount = r["bank_account"] is DBNull ? "" : r["bank_account"], socialAccount = r["social_account"] is DBNull ? "" : r["social_account"],
                wechat = r["wechat"] is DBNull ? "" : r["wechat"], alipay = r["alipay"] is DBNull ? "" : r["alipay"],
                dingtalk = r["dingtalk"] is DBNull ? "" : r["dingtalk"], email = r["email"] is DBNull ? "" : r["email"]
            });
        });

        app.MapPost("/api/my-password", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var hash = Pg.S(await conn.Scalar("SELECT pwd_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)));
            if (!Crypto.VerifyPassword(body["oldPassword"]?.GetValue<string>() ?? "", hash)) return Deny("原登录密码错误");
            var np = body["newPassword"]?.GetValue<string>() ?? "";
            if (np.Length < 8) return Deny("新登录密码至少8位");
            var draft = new EventStore.Draft("LoginPasswordChanged", c.UserId, null, new JsonArray(), new JsonObject { ["userId"] = c.UserId, ["pwdHash"] = Crypto.HashPassword(np) });
            await using var c2 = db.App();
            await Guard.Validate(c2, draft, c);
            await store.Append(draft);
            return Results.Json(new { ok = true, relogin = true });
        });

        app.MapPost("/api/my-op", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var row = (await conn.Rows("SELECT pwd_hash,op_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)))[0];
            if (!Crypto.VerifyPassword(body["loginPassword"]?.GetValue<string>() ?? "", Pg.S(row["pwd_hash"]))) return Deny("登录密码核验失败");
            var oldOp = row["op_hash"] as string;
            if (oldOp != null && !Crypto.VerifyPassword(body["oldOp"]?.GetValue<string>() ?? "", oldOp)) return Deny("原操作密码错误");
            var np = body["newOp"]?.GetValue<string>() ?? "";
            if (np.Length < 8) return Deny("操作密码至少8位");
            var draft = new EventStore.Draft("OpSecretChanged", c.UserId, null, new JsonArray(), new JsonObject { ["userId"] = c.UserId, ["opHash"] = Crypto.HashPassword(np) });
            await using var c2 = db.App();
            await Guard.Validate(c2, draft, c);
            await store.Append(draft);
            return Results.Json(new { ok = true });
        });

        // ---------- 个人资料自维护：联系方式直改；实名/身份证/银行/社保须操作密码二次核验（本人-only） ----------
        app.MapPost("/api/my-profile", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var idPayload = new JsonObject { ["userId"] = c.UserId }; var hasId = false;
            foreach (var k in new[] { "realName", "idNumber", "bankAccount", "socialAccount" })
                if (body[k] != null) { idPayload[k] = body[k]!.GetValue<string>(); hasId = true; }
            var ctPayload = new JsonObject { ["userId"] = c.UserId }; var hasCt = false;
            foreach (var k in new[] { "wechat", "alipay", "dingtalk", "email" })
                if (body[k] != null) { ctPayload[k] = body[k]!.GetValue<string>(); hasCt = true; }
            if (!hasId && !hasCt) return Deny("没有需要修改的字段");
            try
            {
                if (hasId)
                {
                    var opHash = await conn.Scalar("SELECT op_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)) as string;
                    if (opHash == null) return Deny("修改实名/银行/社保资料需先在「个人账号」设置操作密码");
                    if (!Crypto.VerifyPassword(body["opSecret"]?.GetValue<string>() ?? "", opHash)) return Deny("操作密码错误：资料修改二次核验未通过");
                    idPayload["opVerified"] = true;
                    var d1 = new EventStore.Draft("ProfileIdentityUpdated", c.UserId, null, new JsonArray(), idPayload);
                    await using var g1 = db.App(); await Guard.Validate(g1, d1, c); await store.Append(d1);
                }
                if (hasCt)
                {
                    var d2 = new EventStore.Draft("ProfileContactUpdated", c.UserId, null, new JsonArray(), ctPayload);
                    await using var g2 = db.App(); await Guard.Validate(g2, d2, c); await store.Append(d2);
                }
                return Results.Json(new { ok = true });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });

        // ---------- 操作员交接：发起→接任者确认→生效时点切换；不清库/不删原账号/不继承密码/不共用账号 ----------
        app.MapPost("/api/handover", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅现任操作员可发起交接");
            await using var oc = db.App();
            var opHash = await oc.Scalar("SELECT op_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)) as string;
            if (opHash == null) return Deny("请先在「个人账号」设置操作密码");
            if (!Crypto.VerifyPassword(body["opSecret"]?.GetValue<string>() ?? "", opHash)) return Deny("操作密码错误：交接发起二次认证未通过");
            var payload = (JsonObject?)body["payload"] ?? new JsonObject();
            payload["opVerified"] = true;
            var draft = new EventStore.Draft("HandoverStarted", c.UserId, body["resolutionNo"]?.GetValue<string>(), body["evidence"] ?? new JsonArray(), payload);
            try
            {
                await using var conn = db.App(); await Guard.Validate(conn, draft, c);
                var e = await store.Append(draft);
                return Results.Json(new { ok = true, handoverId = "HO" + e.EventId.ToString("N")[..10], hash = e.Hash });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/handover-accept", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var draft = new EventStore.Draft("HandoverAccepted", c.UserId, null, new JsonArray(), new JsonObject { ["handoverId"] = body["handoverId"]?.GetValue<string>() ?? "" });
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/handover-complete", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var oc = db.App();
            var opHash = await oc.Scalar("SELECT op_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)) as string;
            if (opHash == null) return Deny("请先在「个人账号」设置操作密码");
            if (!Crypto.VerifyPassword(body["opSecret"]?.GetValue<string>() ?? "", opHash)) return Deny("操作密码错误：交接完成二次认证未通过");
            var draft = new EventStore.Draft("HandoverCompleted", c.UserId, null, new JsonArray(), new JsonObject { ["handoverId"] = body["handoverId"]?.GetValue<string>() ?? "", ["opVerified"] = true });
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true, relogin = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/handover-cancel", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var draft = new EventStore.Draft("HandoverCancelled", c.UserId, null, new JsonArray(), new JsonObject { ["handoverId"] = body["handoverId"]?.GetValue<string>() ?? "" });
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapGet("/api/handovers", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var rows = c.Role == "Operator"
                ? await conn.Rows("SELECT * FROM proj.handovers ORDER BY created_at DESC LIMIT 50")
                : await conn.Rows("SELECT * FROM proj.handovers WHERE to_user=@u ORDER BY created_at DESC LIMIT 20", ("u", c.UserId));
            return Results.Json(JRows(rows));
        });

        // ---------- 紧急接管：公开申请(登记紧急联系人核验)→冻结操作员→法律材料核验→继任者独立账号；不等于数据重置 ----------
        app.MapPost("/api/emergency/request", async (JsonObject body) =>
        {
            var payload = new JsonObject
            {
                ["contactName"] = body["contactName"]?.GetValue<string>() ?? "",
                ["contactPhone"] = body["contactPhone"]?.GetValue<string>() ?? "",
                ["applicantName"] = body["applicantName"]?.GetValue<string>() ?? "",
                ["relation"] = body["relation"]?.GetValue<string>() ?? "",
                ["reason"] = body["reason"]?.GetValue<string>() ?? "",
                ["successor"] = body["successor"]?.DeepClone() ?? new JsonObject()
            };
            var draft = new EventStore.Draft("EmergencyRequested", "system", null, body["proof"] ?? new JsonArray(), payload);
            try
            {
                await using var conn = db.App();
                await Guard.Validate(conn, draft, new Caller("system", "System", null, true, false));
                var e = await store.Append(draft);
                var cid = "EM" + e.EventId.ToString("N")[..10];
                var gov = Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.accounts WHERE role IN ('Chairman','Director','Shareholder','Supervisor') AND status='Active' AND enabled=TRUE AND frozen=FALSE"));
                var tk = await conn.Scalar("SELECT review_token FROM proj.emergency_cases WHERE case_id=@c", ("c", cid));
                return Results.Json(new { ok = true, caseId = cid, reviewToken = gov == 0 ? tk : null, reviewByGovernance = gov > 0 });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/emergency/review", async (HttpRequest req, JsonObject body) =>
        {
            var tokenPath = body["reviewToken"] != null;
            Caller c;
            if (tokenPath) c = new Caller("system", "System", null, true, false);
            else
            {
                var ac = await Auth(req, db);
                if (ac is null) return Deny("未登录");
                c = ac;
            }
            var legal = (JsonArray)(body["legalRefs"]?.DeepClone() ?? new JsonArray());
            var payload = new JsonObject
            {
                ["caseId"] = body["caseId"]?.GetValue<string>() ?? "",
                ["approve"] = body["approve"]?.GetValue<bool>() ?? false,
                ["legalRefs"] = legal,
                ["note"] = body["note"]?.GetValue<string>() ?? ""
            };
            if (tokenPath) payload["reviewToken"] = body["reviewToken"]!.GetValue<string>();
            var draft = new EventStore.Draft("EmergencyReviewed", c.UserId, null, legal, payload);
            try
            {
                await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft);
                string? inviteLink = null;
                if (payload["approve"]!.GetValue<bool>())
                {
                    var su = await conn.Scalar("SELECT successor_user_id FROM proj.emergency_cases WHERE case_id=@c", ("c", payload["caseId"]!.GetValue<string>()));
                    if (su is string sun)
                    {
                        var tk = await conn.Scalar("SELECT token FROM proj.invites WHERE user_id=@u AND kind='activate' AND used=FALSE ORDER BY expires_at DESC LIMIT 1", ("u", sun));
                        if (tk is string tks) inviteLink = "/#invite=" + tks;
                    }
                }
                var st = await conn.Rows("SELECT status, approvals FROM proj.emergency_cases WHERE case_id=@c", ("c", payload["caseId"]!.GetValue<string>()));
                var apj = (JsonObject)Pg.J(st[0]["approvals"]);
                var yes = apj.Count(kv => kv.Value?["approve"]?.GetValue<bool>() == true);
                var reqCount = Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.accounts WHERE role IN ('Chairman','Director','Shareholder','Supervisor') AND status='Active' AND enabled=TRUE AND frozen=FALSE"));
                return Results.Json(new { ok = true, inviteLink, status = Pg.S(st[0]["status"]), approved = yes, required = reqCount });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/emergency/complete", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var oc = db.App();
            var opHash = await oc.Scalar("SELECT op_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)) as string;
            if (opHash == null) return Deny("请先在「个人账号」设置操作密码");
            if (!Crypto.VerifyPassword(body["opSecret"]?.GetValue<string>() ?? "", opHash)) return Deny("操作密码错误：接管完成二次认证未通过");
            var draft = new EventStore.Draft("EmergencyCompleted", c.UserId, null, new JsonArray(), new JsonObject { ["caseId"] = body["caseId"]?.GetValue<string>() ?? "", ["opVerified"] = true });
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true, relogin = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapGet("/api/emergency/cases", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role is not ("Operator" or "Chairman" or "Director" or "Shareholder" or "Supervisor")) return Deny("仅治理身份可查看紧急接管案件");
            await using var conn = db.App();
            var cases = JRows(await conn.Rows("SELECT case_id,contact_name,applicant_name,relation,reason,status,successor_user_id,approvals,created_at FROM proj.emergency_cases ORDER BY created_at DESC LIMIT 50"));
            var required = JRows(await conn.Rows("SELECT user_id,display_name,role FROM proj.accounts WHERE role IN ('Chairman','Director','Shareholder','Supervisor') AND status='Active' AND enabled=TRUE AND frozen=FALSE ORDER BY user_id"));
            return Results.Json(new { cases, required });
        });
        app.MapGet("/api/emergency/status", async (string caseId, string phone) =>
        {
            await using var conn = db.App();
            var ec = Pg.J(await conn.Scalar("SELECT emergency_contact FROM proj.company WHERE id=1"));
            if (ec["phone"]?.GetValue<string>() != phone) return Deny("联系方式与登记紧急联系人不符");
            var rows = await conn.Rows("SELECT case_id,status,successor_user_id,created_at FROM proj.emergency_cases WHERE case_id=@c", ("c", caseId));
            return rows.Count == 0 ? Results.Json(new { error = "案件不存在" }, statusCode: 404) : Results.Json(JRow(rows[0]));
        });
        app.MapPost("/api/emergency-contact", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可变更紧急联系人登记");
            await using var oc = db.App();
            var opHash = await oc.Scalar("SELECT op_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)) as string;
            if (opHash == null) return Deny("请先在「个人账号」设置操作密码");
            if (!Crypto.VerifyPassword(body["opSecret"]?.GetValue<string>() ?? "", opHash)) return Deny("操作密码错误");
            var draft = new EventStore.Draft("EmergencyContactUpdated", c.UserId, null, body["evidence"] ?? new JsonArray(),
                new JsonObject { ["contact"] = body["contact"]?.DeepClone() ?? new JsonObject(), ["opVerified"] = true });
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapGet("/api/emergency-contact", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可查看紧急联系人登记");
            await using var conn = db.App();
            return Results.Json(Pg.J(await conn.Scalar("SELECT emergency_contact FROM proj.company WHERE id=1")));
        });

        // ---------- 通用事件提交（治理守卫 → 事件入链 → 自动联动） ----------
        app.MapPost("/api/events", async (HttpRequest req, JsonObject body) =>
        {
            var caller = await Auth(req, db);
            if (caller is null) return Deny("未登录");
            var type = body["type"]?.GetValue<string>() ?? "";
            var payload = (JsonObject?)body["payload"] ?? new JsonObject();
            var evidence = body["evidence"] ?? new JsonArray();
            // 重要操作二次认证：操作密码仅在此核验，明文剔除绝不入链
            if (Guard.CriticalOps.Contains(type))
            {
                await using var oc = db.App();
                var opHash = await oc.Scalar("SELECT op_hash FROM proj.accounts WHERE user_id=@u", ("u", caller.UserId)) as string;
                if (opHash == null) return Deny("重要操作需先在本人的「个人账号」页设置操作密码");
                var opSecret = body["opSecret"]?.GetValue<string>() ?? "";
                if (!Crypto.VerifyPassword(opSecret, opHash)) return Deny("操作密码错误：重要操作二次认证未通过");
                payload["opVerified"] = true;
            }
            var draft = new EventStore.Draft(type, caller.UserId, body["resolutionNo"]?.GetValue<string>(), evidence, payload);
            try
            {
                await using (var conn = db.App())
                    await Guard.Validate(conn, draft, caller);
                // 规则版本快照：事件永远引用其发生时有效的规则版本（P6 可复算）
                await using (var conn = db.App())
                {
                    var rules = await conn.Rows("SELECT rule_id,version FROM proj.rule_versions WHERE status='Active' ORDER BY rule_id");
                    draft = draft with { RuleRefs = new JsonArray(rules.Select(r => (JsonNode)new JsonObject { ["ruleId"] = Pg.S(r["rule_id"]), ["version"] = Convert.ToInt32(r["version"]) }).ToArray()) };
                }
                var e = await store.Append(draft);
                await using var conn2 = db.App();
                var impacts = await conn2.Rows("SELECT impacts FROM proj.impact_lists WHERE source_event_id=@e", ("e", e.EventId));
                return Results.Json(new { ok = true, eventId = e.EventId, seq = e.Seq, hash = e.Hash, impacts = impacts.Count > 0 ? Pg.J(impacts[0]["impacts"]) : new JsonArray() });
            }
            catch (GuardException g)
            {
                await store.Append(new EventStore.Draft("SecurityAlert", caller.UserId, null, new JsonArray(),
                    new JsonObject { ["kind"] = g.Kind, ["detail"] = new JsonObject { ["attemptedType"] = type, ["message"] = g.Message, ["payload"] = payload.DeepClone() } }));
                return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403);
            }
            catch (Exception ex) { return Results.Json(new { error = ex.Message }, statusCode: 400); }
        });

        // ---------- 只读视图（股东全量知情权；管理员无业务读取权） ----------
        string[] ReadRoles = { "Operator", "Shareholder", "Supervisor", "Employee", "BackupOperator", "FormerOperator", "Chairman", "Director" };

        app.MapGet("/api/dashboard", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问（管理员无业务数据读取权）");
            await using var conn = db.App();
            var company = (await conn.Rows("SELECT * FROM proj.company WHERE id=1")).FirstOrDefault();
            var capVer = await conn.Scalar("SELECT COALESCE(MAX(version),0) FROM proj.cap_versions");
            var eventCount = await conn.Scalar("SELECT COUNT(*) FROM events.event_log");
            var openTodos = await conn.Scalar("SELECT COUNT(*) FROM proj.todos WHERE status='Open'");
            var bank = await conn.Scalar("SELECT COALESCE(SUM(debit-credit),0) FROM proj.ledger WHERE account='Bank'");
            return Results.Json(new { company = JRow(company), capVersion = capVer, eventCount, openTodos, bankBalance = bank });
        });

        app.MapGet("/api/cap", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var versions = await conn.Rows("SELECT * FROM proj.cap_versions ORDER BY version DESC");
            var positions = await conn.Rows(@"SELECT cp.*, p.name FROM proj.cap_positions cp LEFT JOIN proj.parties p ON p.party_id=cp.party_id
                WHERE cp.cap_version=(SELECT COALESCE(MAX(version),0) FROM proj.cap_versions) ORDER BY cp.party_id");
            return Results.Json(new { versions = JRows(versions), positions = JRows(positions) });
        });

        app.MapGet("/api/events", async (HttpRequest req, int limit = 100) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT seq,event_id,event_type,actor_id,occurred_at,resolution_no,hash,payload FROM events.event_log ORDER BY seq DESC LIMIT @l", ("l", limit));
            return Results.Json(JRows(rows));
        });

        app.MapGet("/api/calcs", async (HttpRequest req, string? kind) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var rows = kind is null
                ? await conn.Rows("SELECT * FROM proj.calc_results ORDER BY created_at DESC LIMIT 100")
                : await conn.Rows("SELECT * FROM proj.calc_results WHERE kind=@k ORDER BY created_at DESC LIMIT 100", ("k", kind));
            return Results.Json(JRows(rows));
        });

        app.MapGet("/api/dividends", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT * FROM proj.dividend_plans ORDER BY fiscal_year DESC, plan_id DESC LIMIT 50")));
        });

        app.MapGet("/api/resolutions", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT * FROM proj.resolutions ORDER BY created_at DESC LIMIT 100")));
        });

        app.MapGet("/api/rules", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT * FROM proj.rule_versions ORDER BY rule_id, version")));
        });

        app.MapGet("/api/todos", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT * FROM proj.todos ORDER BY created_at DESC LIMIT 200")));
        });

        app.MapGet("/api/notifications", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT * FROM proj.notifications ORDER BY id DESC LIMIT 100")));
        });

        app.MapGet("/api/modules", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT * FROM proj.module_states ORDER BY module_id")));
        });

        app.MapGet("/api/ledger", async (HttpRequest req, string? period) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var rows = period is null
                ? await conn.Rows("SELECT * FROM proj.ledger ORDER BY id DESC LIMIT 200")
                : await conn.Rows("SELECT * FROM proj.ledger WHERE period=@p ORDER BY id", ("p", period));
            var locks = await conn.Rows("SELECT period FROM proj.period_locks");
            return Results.Json(new { entries = JRows(rows), lockedPeriods = locks.Select(l => Pg.S(l["period"])) });
        });

        // ---------- 模块三：财务会计（科目/凭证/三表/余额表/往来台账；全部为账本聚合视图，不重复建账） ----------
        app.MapGet("/api/chart", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT * FROM proj.chart_of_accounts ORDER BY code")));
        });

        app.MapGet("/api/vouchers", async (HttpRequest req, string period) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT * FROM proj.ledger WHERE period=@p ORDER BY id", ("p", period));
            var evs = await conn.Rows("SELECT seq,event_id,event_type AS type,resolution_no,evidence FROM events.event_log");
            var byId = evs.ToDictionary(e => (Guid)e["event_id"]!, e => e);
            var chart = await conn.Rows("SELECT * FROM proj.chart_of_accounts ORDER BY code");
            return Results.Json(Finance.Vouchers(period, rows, byId, chart));
        });

        app.MapGet("/api/reports", async (HttpRequest req, string period) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var all = await conn.Rows("SELECT * FROM proj.ledger ORDER BY id");
            var chart = await conn.Rows("SELECT * FROM proj.chart_of_accounts ORDER BY code");
            var evs = await conn.Rows("SELECT event_id,event_type AS type FROM events.event_log");
            var year = period[..4];
            var cum = Finance.Sums(all, r => Pg.S(r["period"]).CompareTo(period) <= 0);
            var per = Finance.Sums(all, r => Pg.S(r["period"]) == period);
            var ytd = Finance.Sums(all, r => Pg.S(r["period"]).StartsWith(year) && Pg.S(r["period"]).CompareTo(period) <= 0);
            var perRows = all.Where(r => Pg.S(r["period"]) == period).ToList();
            return Results.Json(new
            {
                balanceSheet = Finance.BalanceSheet(cum, chart),
                income = Finance.Income(per, ytd, chart),
                cashFlow = Finance.CashFlow(perRows, evs.ToDictionary(e => (Guid)e["event_id"]!, e => Pg.S(e["type"])))
            });
        });

        app.MapGet("/api/trial-balance", async (HttpRequest req, string period) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var all = await conn.Rows("SELECT * FROM proj.ledger ORDER BY id");
            var chart = await conn.Rows("SELECT * FROM proj.chart_of_accounts ORDER BY code");
            var cum = Finance.Sums(all, r => Pg.S(r["period"]).CompareTo(period) <= 0);
            var per = Finance.Sums(all, r => Pg.S(r["period"]) == period);
            return Results.Json(Finance.Trial(per, cum, chart));
        });

        app.MapGet("/api/arap", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var orders = await conn.Rows("SELECT order_id,customer,amount,collected,confirmed_at FROM proj.sales_orders WHERE amount>collected ORDER BY confirmed_at");
            var now = DateTimeOffset.UtcNow;
            var recv = orders.Select(o =>
            {
                var ca = DateTime.SpecifyKind((DateTime)o["confirmed_at"]!, DateTimeKind.Utc);
                var days = (now - new DateTimeOffset(ca, TimeSpan.Zero)).TotalDays;
                return new JsonObject
                {
                    ["orderId"] = Pg.S(o["order_id"]), ["customer"] = Pg.S(o["customer"]),
                    ["balance"] = Pg.D(o["amount"]) - Pg.D(o["collected"]),
                    ["aging"] = days <= 30 ? "≤30天" : days <= 90 ? "31-90天" : days <= 180 ? "91-180天" : ">180天"
                };
            }).ToArray();
            var runs = await conn.Rows("SELECT period,totals FROM proj.payroll_runs WHERE status='Calculated' ORDER BY period");
            var plans = await conn.Rows("SELECT plan_id,fiscal_year,allocations FROM proj.dividend_plans WHERE status='Approved' ORDER BY fiscal_year");
            var coms = await conn.Rows("SELECT COALESCE(SUM(amount),0) AS s FROM proj.commissions WHERE status='Pending'");
            var pay = new JsonArray();
            foreach (var r in runs) pay.Add(new JsonObject { ["kind"] = "应付工资", ["ref"] = Pg.S(r["period"]), ["amount"] = decimal.TryParse(Pg.J(r["totals"])["net"]?.ToString(), out var pn) ? pn : 0m });
            foreach (var p in plans)
            {
                decimal sum = 0;
                foreach (var n in Pg.J(p["allocations"]) as JsonArray ?? new JsonArray())
                    sum += decimal.TryParse(n?["net"]?.ToString(), out var v) ? v : (decimal.TryParse(n?["amount"]?.ToString(), out var v2) ? v2 : 0);
                pay.Add(new JsonObject { ["kind"] = "应付股利", ["ref"] = Pg.S(p["plan_id"]), ["amount"] = sum });
            }
            if (Pg.D(coms[0]["s"]) > 0) pay.Add(new JsonObject { ["kind"] = "应付提成", ["ref"] = "Pending", ["amount"] = Pg.D(coms[0]["s"]) });
            // 2.0.1 客户/供应商往来汇总（只读聚合，与账龄/应付同源）
            var cust = recv.GroupBy(r => Pg.S(r["customer"])).Select(g => new JsonObject
            {
                ["customer"] = g.Key, ["orders"] = g.Count(),
                ["balance"] = g.Sum(x => x["balance"]!.GetValue<decimal>())
            }).ToArray();
            var pos = await conn.Rows("SELECT po_no,supplier,paid_amount,items,status FROM proj.purchase_orders ORDER BY po_no");
            var sup = new JsonArray();
            foreach (var po in pos)
            {
                decimal val = 0;
                var ins = await conn.Rows("SELECT accepted FROM proj.purchase_inspections WHERE po_no=@p", ("p", Pg.S(po["po_no"])));
                var src = ins.Count > 0 ? ins.Select(i => Pg.J(i["accepted"])).ToList() : new List<JsonNode> { Pg.J(po["items"]) };
                foreach (var arr in src)
                    foreach (var it in arr as JsonArray ?? new JsonArray())
                    {
                        var q = Convert.ToDecimal(it!["qty"]!.ToString()); var u = Convert.ToDecimal(it["unitPrice"]!.ToString());
                        var r = it["taxRate"] is null ? 0m : Convert.ToDecimal(it["taxRate"]!.ToString());
                        val += Math.Round(q * u, 2) + Math.Round(Math.Round(q * u, 2) * r, 2);
                    }
                var paid = Pg.D(po["paid_amount"]);
                sup.Add(new JsonObject
                {
                    ["poNo"] = Pg.S(po["po_no"]), ["supplier"] = Pg.S(po["supplier"]),
                    ["value"] = val, ["paid"] = paid, ["balance"] = Math.Max(0m, val - paid), ["status"] = Pg.S(po["status"])
                });
            }
            return Results.Json(new { receivables = recv, payables = pay, customers = cust, suppliers = sup });
        });

        // ---------- 第四体系：资源管理（固资/库存/设备/生产/资源计划） ----------
        app.MapGet("/api/assets", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(new JsonArray((await conn.Rows("SELECT * FROM proj.fixed_assets ORDER BY asset_id")).Select(r => (JsonNode)new JsonObject
            {
                ["assetId"] = Pg.S(r["asset_id"]), ["name"] = Pg.S(r["name"]), ["category"] = Pg.S(r["category"]),
                ["cost"] = Pg.D(r["cost"]), ["accumulated"] = Pg.D(r["accumulated_dep"]), ["net"] = Pg.D(r["cost"]) - Pg.D(r["accumulated_dep"]),
                ["lifeMonths"] = Convert.ToInt32(r["life_months"]), ["residualRate"] = Pg.D(r["residual_rate"]),
                ["department"] = Pg.S(r["department"]), ["location"] = Pg.S(r["location"]), ["status"] = Pg.S(r["status"])
            }).ToArray()));
        });
        app.MapGet("/api/stock", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var bal = await conn.Rows("SELECT b.*,m.name,m.unit,m.category,m.safety_stock FROM proj.stock_balances b JOIN proj.materials m ON m.material_id=b.material_id ORDER BY b.material_id,b.warehouse");
            var moves = await conn.Rows("SELECT * FROM proj.stock_moves ORDER BY move_id DESC LIMIT 50");
            return Results.Json(new
            {
                balances = new JsonArray(bal.Select(r => (JsonNode)new JsonObject { ["materialId"] = Pg.S(r["material_id"]), ["name"] = Pg.S(r["name"]), ["warehouse"] = Pg.S(r["warehouse"]), ["qty"] = Pg.D(r["qty"]), ["avgCost"] = Pg.D(r["avg_cost"]), ["value"] = Math.Round(Pg.D(r["qty"]) * Pg.D(r["avg_cost"]), 2), ["unit"] = Pg.S(r["unit"]), ["safetyStock"] = Pg.D(r["safety_stock"]), ["belowSafety"] = Pg.D(r["qty"]) < Pg.D(r["safety_stock"]) }).ToArray()),
                moves = new JsonArray(moves.Select(r => (JsonNode)new JsonObject { ["moveId"] = Pg.S(r["move_id"]), ["materialId"] = Pg.S(r["material_id"]), ["warehouse"] = Pg.S(r["warehouse"]), ["direction"] = Pg.S(r["direction"]), ["qty"] = Pg.D(r["qty"]), ["amount"] = Pg.D(r["amount"]), ["memo"] = Pg.S(r["memo"]) }).ToArray())
            });
        });
        app.MapGet("/api/equipment", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(new JsonArray((await conn.Rows("SELECT * FROM proj.equipment ORDER BY equip_id")).Select(r => (JsonNode)new JsonObject { ["equipId"] = Pg.S(r["equip_id"]), ["name"] = Pg.S(r["name"]), ["type"] = Pg.S(r["type"]), ["location"] = Pg.S(r["location"]), ["status"] = Pg.S(r["status"]), ["capacityPerDay"] = Pg.D(r["capacity_per_day"]), ["linkedAssetId"] = Pg.S(r["linked_asset_id"]) }).ToArray()));
        });
        app.MapGet("/api/production", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(new JsonArray((await conn.Rows("SELECT * FROM proj.production_orders ORDER BY order_no")).Select(r => (JsonNode)new JsonObject { ["orderNo"] = Pg.S(r["order_no"]), ["product"] = Pg.S(r["product_material_id"]), ["qty"] = Pg.D(r["qty"]), ["completed"] = Pg.D(r["completed_qty"]), ["bom"] = Pg.J(r["bom"]), ["equipmentId"] = Pg.S(r["equipment_id"]), ["status"] = Pg.S(r["status"]) }).ToArray()));
        });
        app.MapGet("/api/resource-plan", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var orders = await conn.Rows("SELECT * FROM proj.production_orders WHERE status='Open' ORDER BY order_no");
            var mats = await conn.Rows("SELECT m.*,COALESCE((SELECT SUM(qty) FROM proj.stock_balances b WHERE b.material_id=m.material_id),0) AS onhand FROM proj.materials m ORDER BY m.material_id");
            var gross = new Dictionary<string, decimal>();
            foreach (var o in orders)
                foreach (var bl in Pg.J(o["bom"]) as JsonArray ?? new JsonArray())
                {
                    var mid = bl!["materialId"]!.GetValue<string>();
                    var need = Convert.ToDecimal(bl["qtyPer"]!.ToString()) * (Pg.D(o["qty"]) - Pg.D(o["completed_qty"]));
                    gross[mid] = (gross.TryGetValue(mid, out var g) ? g : 0) + need;
                }
            var reqs = mats.Where(m => gross.ContainsKey(Pg.S(m["material_id"]))).Select(m =>
            {
                var mid = Pg.S(m["material_id"]); var g = gross[mid]; var onhand = Convert.ToDecimal(m["onhand"]);
                var net = Math.Max(0, g - onhand);
                return new JsonObject { ["materialId"] = mid, ["name"] = Pg.S(m["name"]), ["gross"] = g, ["onHand"] = onhand, ["net"] = net, ["safetyStock"] = Pg.D(m["safety_stock"]), ["suggestPurchase"] = net };
            }).ToArray();
            var eqLoad = await conn.Rows("SELECT e.equip_id,e.name,e.capacity_per_day,COALESCE(SUM(o.qty-o.completed_qty),0) AS load FROM proj.equipment e LEFT JOIN proj.production_orders o ON o.equipment_id=e.equip_id AND o.status='Open' GROUP BY e.equip_id,e.name,e.capacity_per_day ORDER BY e.equip_id");
            var load = eqLoad.Select(r => new JsonObject { ["equipId"] = Pg.S(r["equip_id"]), ["name"] = Pg.S(r["name"]), ["openQty"] = Convert.ToDecimal(r["load"]), ["capacityPerDay"] = Pg.D(r["capacity_per_day"]), ["estimatedDays"] = Pg.D(r["capacity_per_day"]) > 0 ? Math.Round(Convert.ToDecimal(r["load"]) / Pg.D(r["capacity_per_day"]), 1) : 0m }).ToArray();
            return Results.Json(new { materialRequirements = reqs, equipmentLoad = load });
        });

        // ---------- 第二体系贯通：采购链 / 借款 / 纳税申报 ----------
        app.MapGet("/api/purchase", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(new
            {
                requests = JRows(await conn.Rows("SELECT req_no,department,items,reason,status FROM proj.purchase_requests ORDER BY req_no")),
                orders = JRows(await conn.Rows("SELECT po_no,req_no,supplier,items,status,paid_amount FROM proj.purchase_orders ORDER BY po_no")),
                deliveries = JRows(await conn.Rows("SELECT delivery_no,po_no,items,delivered_date FROM proj.purchase_deliveries ORDER BY delivery_no")),
                inspections = JRows(await conn.Rows("SELECT inspection_no,po_no,accepted,rejected,inspector FROM proj.purchase_inspections ORDER BY inspection_no")),
                payments = JRows(await conn.Rows("SELECT pay_id,po_no,amount,receipt_hash FROM proj.purchase_payments ORDER BY pay_id"))
            });
        });
        app.MapGet("/api/loans", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(new
            {
                loans = JRows(await conn.Rows("SELECT loan_id,lender,principal,annual_rate,term_months,outstanding_principal,accrued_interest,paid_interest,status FROM proj.loans ORDER BY loan_id")),
                interest = JRows(await conn.Rows("SELECT loan_id,period,amount FROM proj.loan_interest ORDER BY loan_id,period"))
            });
        });
        app.MapGet("/api/tax-returns", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT return_id,period,kind,amount,status FROM proj.tax_returns ORDER BY period,kind")));
        });
        app.MapGet("/api/tax-return", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var period = req.Query["period"].ToString();
            if (string.IsNullOrEmpty(period)) period = DateTimeOffset.UtcNow.ToString("yyyy-MM");
            var output = Convert.ToDecimal(await conn.Scalar("SELECT COALESCE(SUM(l.credit),0) FROM proj.ledger l JOIN events.event_log e ON e.event_id=l.source_event_id WHERE l.account='TaxPayable' AND l.period=@p AND e.event_type IN ('RevenueRecorded','SalesOrderConfirmed')", ("p", period)));
            var input = Convert.ToDecimal(await conn.Scalar("SELECT COALESCE(SUM(l.debit),0) FROM proj.ledger l JOIN events.event_log e ON e.event_id=l.source_event_id WHERE l.account='TaxPayable' AND l.period=@p AND e.event_type='PurchaseInspected'", ("p", period)));
            var vat = Math.Max(0, output - input);
            var iit = 0m;
            foreach (var r in await conn.Rows("SELECT totals FROM proj.payroll_runs WHERE period=@p", ("p", period)))
                iit += decimal.TryParse(Pg.J(r["totals"])["iit"]?.ToString(), out var v) ? v : 0;
            // 2.1.1 公益性捐赠税前扣除：年度利润总额12%限额＋超额结转三年（先当年后结转）
            var year = int.Parse(period[..4]);
            var elig = new Dictionary<int, decimal>();
            foreach (var d in await conn.Rows("SELECT amount,channel,receipt_no,donated_on FROM proj.donations"))
            {
                if (!Engine.DonationPolicy.IsDeductible(Pg.S(d["channel"]), Pg.S(d["receipt_no"]))) continue;
                var dy = DateOnly.FromDateTime((DateTime)d["donated_on"]!).Year;
                elig[dy] = (elig.TryGetValue(dy, out var ev0) ? ev0 : 0) + Pg.D(d["amount"]);
            }
            var profits = new Dictionary<int, decimal>();
            decimal YearProfit(int y) => profits[y];
            for (var y = year - 3; y <= year; y++)
            {
                var to = y == year ? period : $"{y}-12";
                profits[y] = Convert.ToDecimal(await conn.Scalar("SELECT COALESCE(SUM(CASE WHEN ch.category='pl_revenue' THEN l.credit-l.debit WHEN ch.category='pl_expense' AND l.account<>'IncomeTaxExpense' THEN l.debit-l.credit ELSE 0 END),0) FROM proj.ledger l JOIN proj.chart_of_accounts ch ON ch.account_key=l.account WHERE l.period>=@f AND l.period<=@t", ("f", $"{y}-01"), ("t", to)));
            }
            var dd = Engine.DonationPolicy.Compute(elig, YearProfit, year);
            // 2.1.2 税务政策版本管道：生效版本税率引用（未配置用标准默认）
            var citPol = await conn.Rows("SELECT params,version FROM proj.tax_policies WHERE kind='CIT' AND status='Active' ORDER BY version DESC LIMIT 1");
            var surPol = await conn.Rows("SELECT params,version FROM proj.tax_policies WHERE kind='Surcharge' AND status='Active' ORDER BY version DESC LIMIT 1");
            decimal Rate(List<Dictionary<string, object?>> r, decimal def) => r.Count > 0 && Pg.J(r[0]["params"])["rate"] is JsonValue jv3 && jv3.TryGetValue(out decimal x3) ? x3 : def;
            var citRate = Rate(citPol, 0.25m); var surRate = Rate(surPol, 0.12m);
            var polRef = $"税率依据：CIT {(citPol.Count > 0 ? "政策v" + citPol[0]["version"] : "标准默认25%")}、附加 {(surPol.Count > 0 ? "政策v" + surPol[0]["version"] : "地区引擎：城建税三档+教育3%+地方教育2%")}";
            // 2.3.0 附加税费地区引擎：按营业执照所在地三档＋六税两费减半；政策管道 Surcharge 生效版本可整体覆盖
            var coRow = (await conn.Rows("SELECT company_type,vat_taxpayer_type,region_zone FROM proj.company WHERE id=1")).FirstOrDefault();
            var zone = coRow is null ? "Urban" : Pg.S(coRow["region_zone"]);
            var vatType = coRow is null ? "SmallScale" : Pg.S(coRow["vat_taxpayer_type"]);
            var half = vatType == "SmallScale" || (coRow != null && Guard.SoloTypes.Contains(Pg.S(coRow["company_type"])));
            var atEnd = DateOnly.Parse(period + "-01").AddMonths(1).AddDays(-1);
            var surCalc = Engine.TaxCalc.Surcharges(vat, zone, half, atEnd);
            var surPayable = surPol.Count > 0 ? Math.Round(vat * surRate, 2) : surCalc.Amount;
            var creditRow = await conn.Rows("SELECT amount FROM proj.vat_credit_carryforward WHERE period=@p", ("p", period));
            return Results.Json(new
            {
                period,
                vat = new { output, input, payable = vat, vatType, endingCredit = creditRow.Count > 0 ? Pg.D(creditRow[0]["amount"]) : 0m },
                surcharge = new
                {
                    @base = vat, zone, zoneName = Engine.TaxRegionSeed.ZoneName(zone), half,
                    rate = surPol.Count > 0 ? surRate : (decimal?)null, payable = surPayable,
                    policyOverride = surPol.Count > 0,
                    rows = surCalc.Rows.Select(r => new { r.Step, r.Formula, r.Value, r.Policy }).ToArray()
                },
                cit = new
                {
                    profit = dd.YtdProfit, rate = citRate,
                    donationDeduction = dd.Deducted,
                    payable = Math.Round(Math.Max(0, dd.YtdProfit - dd.Deducted) * citRate, 2),
                    note = "年度累计利润总额−公益性捐赠扣除（12%限额、超额结转三年）后按政策税率草稿；" + polRef,
                    donation = new
                    {
                        cap = dd.Cap, eligibleThisYear = dd.EligibleThisYear, deducted = dd.Deducted,
                        carryforward = dd.Carryforward,
                        pool = dd.Pool.Select(e => new { year = e.Year, amount = e.Amount }).ToArray()
                    }
                },
                iit = new { payable = iit }
            });
        });
        app.MapGet("/api/tax-profile", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var r = (await conn.Rows("SELECT name,company_type,region_province,region_city,region_zone,vat_taxpayer_type,vat_period,invoice_quota,established_date,contribution_deadline,accounting_standard,registration_liaison,dormant_until FROM proj.company WHERE id=1")).FirstOrDefault();
            if (r is null) return Results.Json(new { founded = false });
            var d = new Dictionary<string, object?>(r)
            {
                ["zoneName"] = Engine.TaxRegionSeed.ZoneName(Pg.S(r["region_zone"])),
                ["urbanRate"] = Engine.TaxRegionSeed.ZoneRate(Pg.S(r["region_zone"])),
                ["vatTypeName"] = Pg.S(r["vat_taxpayer_type"]) == "General" ? "一般纳税人" : "小规模纳税人",
                ["vatPeriodName"] = Pg.S(r["vat_period"]) == "Quarter" ? "按季（起征点30万）" : "按月（起征点10万）",
                ["policyRef"] = Engine.TaxRegionSeed.DefaultPolicyRef
            };
            return Results.Json(d);
        });
        app.MapGet("/api/vat-credit-refund", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var period = req.Query["period"].ToString();
            if (string.IsNullOrEmpty(period)) period = DateTimeOffset.UtcNow.ToString("yyyy-MM");
            var industry = req.Query["industry"].ToString(); if (industry == "") industry = "Other";
            var grade = req.Query["grade"].ToString(); if (grade == "") grade = "B";
            var six = req.Query["sixMonths"].ToString() == "1";
            decimal.TryParse(req.Query["baseCredit"].ToString(), out var baseCredit);
            var cur = await conn.Rows("SELECT amount FROM proj.vat_credit_carryforward WHERE period=@p", ("p", period));
            var ending = cur.Count > 0 ? Pg.D(cur[0]["amount"]) : 0m;
            var increment = Math.Max(0, ending - baseCredit);
            var est = Engine.TaxCalc.RetainedCreditEstimate(industry, increment, six, grade);
            return Results.Json(new
            {
                period, endingCredit = ending, baseCredit, increment, industry, grade, sixMonthsContinuous = six,
                refundable = est.Amount,
                rows = est.Rows.Select(r => new { r.Step, r.Formula, r.Value, r.Policy }).ToArray(),
                note = "测算口径：增量留抵＝本期期末留抵−2019年3月底留抵（baseCredit 填列）；制造业等4行业按月全额、房地产60%、其他连续6个月且第6个月≥50万按60%/30%分段；须纳税信用A/B级且36个月无骗退虚开偷税记录。申请走决议＋税务机关办理，系统只测算与留痕。"
            });
        });
        app.MapGet("/api/tax-regions", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT region_code,capital_city,policy_ref FROM proj.tax_region_rates ORDER BY region_code")));
        });
        app.MapGet("/api/compliance-calendar", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var r = (await conn.Rows("SELECT company_type,vat_taxpayer_type,established_date,contribution_deadline,dormant_until FROM proj.company WHERE id=1")).FirstOrDefault();
            if (r is null) return Results.Json(new { founded = false, items = Array.Empty<object>() });
            DateOnly? Dt(object? o) => o is DateTime dt ? DateOnly.FromDateTime(dt) : null;
            var bo = Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.compliance_filings WHERE kind='BeneficialOwner'")) > 0 ? "Filed" : "Unknown";
            var snap = new Engine.ComplianceCalendar.CompanySnapshot(Pg.S(r["company_type"]), Pg.S(r["vat_taxpayer_type"]), Dt(r["established_date"]), Dt(r["contribution_deadline"]), bo, Dt(r["dormant_until"]));
            var at = DateOnly.FromDateTime(DateTime.UtcNow);
            var items = Engine.ComplianceCalendar.Items(at, snap).Select(i => new { i.Kind, i.Title, due = i.Due.ToString("yyyy-MM-dd"), i.Basis, i.Level, overdue = i.Due < at }).ToArray();
            var todos = JRows(await conn.Rows("SELECT todo_id,kind,title,detail,status,due_at FROM proj.todos WHERE kind IN ('TaxFiling','MonthlyFiling','InputApportionSettle','AnnualReport','BizIncomeSettle','IitAnnualSettle','CitAnnualSettle','SiBaseAdjust','DisabilityFund','ContributionDeadline','ContributionTransition','BeneficialOwner','PolicyCliff','LocalSurchargeWatch','DormancyExpiry') ORDER BY due_at NULLS LAST"));
            return Results.Json(new { founded = true, at = at.ToString("yyyy-MM-dd"), items, todos });
        });
        // ---------- 2.3.1 发票中心 ----------
        app.MapGet("/api/invoices", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var dir = req.Query["direction"].ToString();
            var period = req.Query["period"].ToString();
            var sql = "SELECT invoice_id,invoice_no,direction,kind,counterparty,item_name,amount,tax_rate,tax_amount,total,issued_on,period,status,use_confirmed,book_confirmed,verify_status,verify_ref,red_of,confirm_no,confirm_status,confirm_deadline,match_status,links,file_name FROM proj.invoices WHERE 1=1";
            var ps = new List<(string, object?)>();
            if (dir != "") { sql += " AND direction=@dir"; ps.Add(("dir", dir)); }
            if (period != "") { sql += " AND period=@pe"; ps.Add(("pe", period)); }
            sql += " ORDER BY issued_on DESC, invoice_id";
            var rows = await conn.Rows(sql, ps.ToArray());
            var outTax = Pg.D(await conn.Scalar("SELECT COALESCE(SUM(tax_amount),0) FROM proj.invoices WHERE direction='Output' AND status<>'RedFlushed'" + (period != "" ? " AND period=@pe" : ""), ps.ToArray()));
            var inTax = Pg.D(await conn.Scalar("SELECT COALESCE(SUM(tax_amount),0) FROM proj.invoices WHERE direction='Input' AND use_confirmed=TRUE AND status NOT IN ('RedFlushed','TransferredOut')" + (period != "" ? " AND period=@pe" : ""), ps.ToArray()));
            var waiting = Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.invoices WHERE confirm_status='WaitingConfirm'"));
            return Results.Json(new { rows = JRows(rows), outputTax = outTax, confirmedInputTax = inTax, waitingConfirm = waiting });
        });
        app.MapGet("/api/invoice/verify", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            if (!Engine.InvoiceProvider.Configured)
                return Results.Json(new { configured = false, guide = "未配置查验服务商（EQUI_INVOICE_API_URL）。可在全国增值税发票查验平台手工查验后，以 InvoiceVerified 事件录入结论与查验截图依据；配置后本接口自动调用服务商四要素查验。" });
            await using var conn = db.App();
            var id = req.Query["invoiceId"].ToString();
            var r = (await conn.Rows("SELECT invoice_no,issued_on,total FROM proj.invoices WHERE invoice_id=@i", ("i", id))).FirstOrDefault();
            if (r is null) return Deny("发票不存在");
            var res = await Engine.InvoiceProvider.Verify(Pg.S(r["invoice_no"]), "", Pg.Date(r["issued_on"]), Pg.D(r["total"]));
            return Results.Json(new { configured = true, status = res?.status ?? "Unavailable", reference = res?.reference ?? "" });
        });
        // 开票试通道：配置服务商后向电子发票服务平台申请号码；号码回传后仍须提交 InvoiceRegistered 事件入链（治理不断链）
        app.MapPost("/api/invoice/issue", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可申请开票");
            if (!Engine.InvoiceProvider.Configured)
                return Results.Json(new { configured = false, guide = "未配置开票服务商（EQUI_INVOICE_API_URL/KEY）。请在电子发票服务平台或乐企/百望/诺诺等服务商处开具后，用「登记发票」把 20 位数电票号码与原件哈希登记入链；配置凭证后本接口可直接申请号码。" });
            var invoiceNo = await Engine.InvoiceProvider.Issue(body);
            return Results.Json(new { configured = true, invoiceNo });
        });
        // ---------- 2.3.2/2.3.3/2.3.4 只读面板 ----------
        app.MapGet("/api/contract-templates", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT template_id,version,name,category,status,legal_notes,variables,created_at FROM proj.contract_templates ORDER BY template_id, version DESC")));
        });
        app.MapGet("/api/contract-template-body", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var r = (await conn.Rows("SELECT body,variables,legal_notes,version FROM proj.contract_templates WHERE template_id=@t AND version=@v",
                ("t", req.Query["templateId"].ToString()), ("v", int.TryParse(req.Query["version"].ToString(), out var v) ? v : 0))).FirstOrDefault();
            if (r is null) return Deny("模板版本不存在");
            return Results.Json(new { body = Pg.S(r["body"]), variables = Pg.J(r["variables"]), legalNotes = Pg.S(r["legal_notes"]), version = Convert.ToInt32(r["version"]) });
        });
        app.MapGet("/api/retention-rules", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT rule_id,category,retention,basis FROM proj.archive_retention_rules ORDER BY rule_id")));
        });
        app.MapGet("/api/compliance-filings", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT filing_id,kind,ref_year,ref_id,status,detail,filed_on FROM proj.compliance_filings ORDER BY filed_on DESC")));
        });
        app.MapGet("/api/capital-calls", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT call_id,party_id,amount,called_on,grace_deadline,status FROM proj.capital_calls ORDER BY called_on DESC");
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            return Results.Json(rows.Select(r => new Dictionary<string, object?>(r)
            {
                ["graceLeft"] = Math.Max(0, Pg.Date(r["grace_deadline"]).DayNumber - today.DayNumber)
            }));
        });
        app.MapGet("/api/dilution", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT d.party_id,p.name,d.before_ratio,d.after_ratio,d.subscribed,d.paid_in,d.source_event_id FROM proj.dilution_impacts d LEFT JOIN proj.parties p ON p.party_id=d.party_id ORDER BY d.id DESC")));
        });
        app.MapGet("/api/hr-policy", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            if (!DateOnly.TryParse(req.Query["birth"].ToString(), out var birth)) return Deny("birth 必填 YYYY-MM-DD");
            var gender = req.Query["gender"].ToString(); if (gender == "") gender = "Male";
            var cadre = req.Query["femaleCadre"].ToString() == "1";
            var plan = Engine.HrPolicy.Estimate(birth, gender, cadre);
            int.TryParse(req.Query["year"].ToString(), out var year); if (year == 0) year = DateTime.UtcNow.Year;
            decimal.TryParse(req.Query["declaredBase"].ToString(), out var dbase);
            decimal.TryParse(req.Query["baseMin"].ToString(), out var bmin);
            decimal.TryParse(req.Query["baseMax"].ToString(), out var bmax);
            var (clamped, flag) = Engine.HrPolicy.CheckBase(dbase, bmin, bmax);
            return Results.Json(new
            {
                retirement = new { category = plan.Category, originalAge = plan.OriginalAge, delayMonths = plan.DelayMonths, retirementDate = plan.RetirementDate.ToString("yyyy-MM-dd"), minContributionYears = plan.MinContributionYears, note = plan.Note },
                minContribution = Engine.HrPolicy.MinContributionText(year),
                baseCheck = new { declared = dbase, clamped, flag }
            });
        });
        app.MapGet("/api/equity-mode", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var r = (await conn.Rows("SELECT equity_mode,equity_absolute FROM proj.company WHERE id=1")).FirstOrDefault();
            return Results.Json(new { mode = r is null ? "Percent" : Pg.S(r["equity_mode"]), absolute = r is null ? new JsonObject() : Pg.J(r["equity_absolute"]) });
        });
        app.MapGet("/api/donations", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT donation_id,recipient,channel,amount,donated_on,receipt_no,purpose FROM proj.donations ORDER BY donated_on");
            return Results.Json(rows.Select(r => new Dictionary<string, object?>(r)
            {
                ["deductible"] = Engine.DonationPolicy.IsDeductible(Pg.S(r["channel"]), Pg.S(r["receipt_no"]))
            }).ToList());
        });
        app.MapGet("/api/tax-policies", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT policy_id,kind,title,source_url,params,status,version,effective_from,fetched_at FROM proj.tax_policies ORDER BY kind,version DESC")));
        });
        app.MapGet("/api/analytics", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var series = (await conn.Rows("SELECT l.period, COALESCE(SUM(CASE WHEN ch.category='pl_revenue' THEN l.credit-l.debit ELSE 0 END),0) AS rev, COALESCE(SUM(CASE WHEN ch.category='pl_expense' AND l.account<>'IncomeTaxExpense' THEN l.debit-l.credit ELSE 0 END),0) AS exp FROM proj.ledger l JOIN proj.chart_of_accounts ch ON ch.account_key=l.account GROUP BY l.period ORDER BY l.period DESC LIMIT 12")).OrderBy(r => Pg.S(r["period"])).Select(r => new Dictionary<string, object?>(r) { ["net"] = Pg.D(r["rev"]) - Pg.D(r["exp"]) }).ToList();
            var alerts = new JsonArray();
            var loss = 0;
            foreach (var s in series.AsEnumerable().Reverse()) { if (Pg.D(s["net"]) < 0) loss++; else break; }
            if (loss >= 3) alerts.Add(new JsonObject { ["kind"] = "连续亏损", ["level"] = "warn", ["msg"] = $"最近 {loss} 个期间连续亏损，建议核查成本与定价（追溯：利润表/凭证）" });
            var arOld = Convert.ToDecimal(await conn.Scalar("SELECT COALESCE(SUM(amount-collected),0) FROM proj.sales_orders WHERE amount>collected AND confirmed_at < NOW() - INTERVAL '180 days'"));
            if (arOld > 0) alerts.Add(new JsonObject { ["kind"] = "应收超180天", ["level"] = "warn", ["msg"] = $"超180天未收应收合计 {arOld}，催收或坏账评估（追溯：应收账龄）" });
            var below = Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.stock_balances sb JOIN proj.materials m ON m.material_id=sb.material_id WHERE m.safety_stock>0 AND sb.qty<m.safety_stock"));
            if (below > 0) alerts.Add(new JsonObject { ["kind"] = "低于安全库存", ["level"] = "warn", ["msg"] = $"{below} 项物料低于安全库存，补料或调整安全线（追溯：库存余额/MRP）" });
            var expiring = Convert.ToInt64(await conn.Scalar("SELECT COUNT(*) FROM proj.contracts WHERE status='Signed' AND expires_on IS NOT NULL AND expires_on <= CURRENT_DATE + 30"));
            if (expiring > 0) alerts.Add(new JsonObject { ["kind"] = "合同30天内到期", ["level"] = "warn", ["msg"] = $"{expiring} 份生效合同30天内到期，续签或解除归档（追溯：合同中心）" });
            if (alerts.Count == 0) alerts.Add(new JsonObject { ["kind"] = "无", ["level"] = "ok", ["msg"] = "当前无经营预警" });
            return Results.Json(new { series = JRows(series), alerts });
        });

        // ---------- 群通知治理 ----------
        app.MapGet("/api/notify-groups", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var gs = await conn.Rows("SELECT group_id,name,kind,department,webhook,enabled FROM proj.notify_groups ORDER BY group_id");
            var bs = await conn.Rows("SELECT group_id,event_type FROM proj.notify_bindings ORDER BY group_id,event_type");
            var supEmail = Pg.S(await conn.Scalar("SELECT supervision_email FROM proj.company WHERE id=1"));
            var arr = gs.Select(g => new JsonObject
            {
                ["groupId"] = Pg.S(g["group_id"]), ["name"] = Pg.S(g["name"]), ["kind"] = Pg.S(g["kind"]),
                ["department"] = Pg.S(g["department"]), ["enabled"] = (bool)g["enabled"]!,
                ["webhookMasked"] = Pg.S(g["webhook"]).Length > 24 ? Pg.S(g["webhook"])[..24] + "…" : Pg.S(g["webhook"]),
                ["platform"] = Pg.S(g["webhook"]).Contains("qyapi.weixin.qq.com") ? "企业微信" : Pg.S(g["webhook"]).Contains("oapi.dingtalk.com") ? "钉钉" : Pg.S(g["webhook"]).Contains("open.feishu.cn") ? "飞书" : "自定义",
                ["intro"] = $"本群为{EquiLedger.Engine.NotifyPolicy.KindCn[Array.IndexOf(EquiLedger.Engine.NotifyPolicy.GroupKinds, Pg.S(g["kind"]))]}，仅接收绑定事件的通知；高敏感事项仅摘要，明细授权登录 EquiLedger 查看。监管举报邮箱：{(supEmail == "" ? "（未设置）" : supEmail)}（多个高层共同监督登录；被举报不等于违规，须调查取证）。",
                ["bindings"] = new JsonArray(bs.Where(b => Pg.S(b["group_id"]) == Pg.S(g["group_id"])).Select(b => (JsonNode)Pg.S(b["event_type"])).ToArray())
            }).ToArray();
            return Results.Json(new { groups = arr, kinds = EquiLedger.Engine.NotifyPolicy.GroupKinds, supervisionEmail = supEmail, warning = "群消息撤回不等于数据收回；高敏感事件仅推送摘要，明细授权登录系统查看；任何群不接收完整工资账本。群设置由操作员直接完成，无需决议。" });
        });
        app.MapGet("/api/notify-logs", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT log_id,group_id,event_type,level,digest,status,sent_at FROM proj.notify_logs ORDER BY sent_at DESC LIMIT 100")));
        });

        // ---------- 举报处理（监管邮箱转来→操作员登记→调查取证→决议认定→严重群通告） ----------
        app.MapGet("/api/complaints", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT report_id,category,target,description,reporter,source,severity,findings,investigated_by,outcome,action,status FROM proj.reports ORDER BY report_id")));
        });
        app.MapGet("/api/my-complaints", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT report_id,category,target,status,outcome FROM proj.reports WHERE reporter_actor=@u ORDER BY report_id", ("u", c.UserId))));
        });

        // ---------- 扫码自动采集网关 ----------
        app.MapGet("/api/devices", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT device_id,name,adapter,department,enabled FROM proj.devices ORDER BY device_id")));
        });
        app.MapGet("/api/device-secret", async (HttpRequest req, string deviceId) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("设备密钥仅操作员可领取（配置桥接器用）");
            await using var conn = db.App();
            var r = (await conn.Rows("SELECT secret,claimed_at FROM proj.device_secrets WHERE device_id=@d", ("d", deviceId))).FirstOrDefault();
            if (r is null) return Deny("设备不存在");
            if (r["claimed_at"] is not null and not DBNull) return Deny("密钥已领取；如需重新配置桥接器请走轮换（旧密钥即刻作废）");
            await conn.Exec("UPDATE proj.device_secrets SET claimed_at=now() WHERE device_id=@d", ("d", deviceId));
            return Results.Json(new { deviceId, secret = Pg.S(r["secret"]) });
        });
        // 1.8.0 设备密钥轮换：CSPRNG 新密钥、旧密钥即刻作废、领取态重置（可再一次性领取）
        app.MapPost("/api/device-secret/rotate", async (HttpRequest req, string deviceId) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("设备密钥轮换仅操作员");
            await using var conn = db.App();
            var n = await conn.ExecCount("UPDATE proj.device_secrets SET secret=@s, claimed_at=NULL, rotated_at=now() WHERE device_id=@d",
                ("s", Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant()), ("d", deviceId));
            if (n == 0) return Deny("设备不存在");
            var s = await conn.Scalar("SELECT secret FROM proj.device_secrets WHERE device_id=@d", ("d", deviceId));
            return Results.Json(new { ok = true, deviceId, secret = Pg.S(s) });
        });
        app.MapGet("/api/scan-packets", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT packet_id,kind,ref_id,barcode,status,payload FROM proj.scan_packets ORDER BY packet_id")));
        });
        app.MapGet("/api/scan-logs", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT log_id,device_id,barcode,result,detail,at FROM proj.scan_logs ORDER BY at DESC LIMIT 200")));
        });
        app.MapGet("/api/scan-reviews", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT review_id,packet_id,kind,reason,status,result,reviewer FROM proj.scan_reviews ORDER BY review_id")));
        });
        app.MapGet("/api/quality", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT qc_id,batch,product,inspector,standard,result,qty,order_no FROM proj.quality_records ORDER BY qc_id")));
        });
        app.MapGet("/api/logistics", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT id,tracking,stage,batch,status FROM proj.logistics_scans ORDER BY id")));
        });
        app.MapGet("/api/piece-records", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT id,employee_id,process,qty,period,order_no,packet_id FROM proj.piece_records ORDER BY id")));
        });
        app.MapPost("/api/scan", async (HttpRequest req, JsonObject body) =>
        {
            // 设备适配器统一入口：HMAC 认证，不依赖登录会话；企业现场桥接器（USB/串口/网络/SDK/摄像头）调用
            var deviceId = req.Headers["X-Device-Id"].ToString();
            var ts = req.Headers["X-Device-Ts"].ToString();
            var sign = req.Headers["X-Device-Sign"].ToString();
            var barcode = body["barcode"]?.GetValue<string>() ?? "";
            await using var conn = db.App();
            var actor = await conn.Scalar("SELECT username FROM proj.accounts WHERE role='Operator' AND enabled=TRUE AND frozen=FALSE ORDER BY username LIMIT 1") as string;
            if (actor is null) return Results.Json(new { error = "无可用操作员" }, statusCode: 503);
            var outc = await EquiLedger.Engine.ScanGateway.Process(db, store, deviceId, ts, sign, barcode, actor, offline: req.Headers["X-Device-Offline"].ToString() == "1");
            return Results.Json(new { result = outc.Result, logId = outc.LogId, eventIds = outc.EventIds, error = outc.Error },
                statusCode: outc.Result == "Accepted" ? 200 : 403);
        });
        // 2.2.1 断网补传批量入口：桥接器本地队列恢复网络后逐包补传（offline 语义），逐包返回结果供设备销账
        app.MapPost("/api/scan/batch", async (HttpRequest req, JsonObject body) =>
        {
            var deviceId = req.Headers["X-Device-Id"].ToString();
            await using var conn = db.App();
            var actor = await conn.Scalar("SELECT username FROM proj.accounts WHERE role='Operator' AND enabled=TRUE AND frozen=FALSE ORDER BY username LIMIT 1") as string;
            if (actor is null) return Results.Json(new { error = "无可用操作员" }, statusCode: 503);
            var res = new JsonArray();
            foreach (var p in body["packets"] as JsonArray ?? new JsonArray())
            {
                var ts = p?["ts"]?.ToString() ?? ""; var sign = p?["sign"]?.ToString() ?? ""; var barcode = p?["barcode"]?.ToString() ?? "";
                var o = await EquiLedger.Engine.ScanGateway.Process(db, store, deviceId, ts, sign, barcode, actor, offline: true);
                res.Add(new JsonObject { ["barcode"] = barcode, ["result"] = o.Result, ["logId"] = o.LogId, ["eventIds"] = new JsonArray(o.EventIds.Select(x => (JsonNode)x).ToArray()), ["error"] = o.Error });
            }
            return Results.Json(new { results = res });
        });
        app.MapPost("/api/scan-reviews/resolve", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("扫码复核仅操作员可处理");
            var outc = await EquiLedger.Engine.ScanGateway.ResolveReview(db, store, body["reviewId"]?.GetValue<string>() ?? "", body["result"]?.GetValue<string>() ?? "", c.UserId);
            return Results.Json(new { result = outc.Result, eventIds = outc.EventIds, error = outc.Error }, statusCode: outc.Error is null ? 200 : 403);
        });

        // ---------- 知识产权双账簿 ----------
        app.MapGet("/api/ip-rights", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows(@"SELECT i.ip_id,i.name,i.category,i.reg_no,i.owner_party,i.controller,i.acquire_mode,to_char(i.acquire_date,'YYYY-MM-DD') AS acquire_date,i.cost,i.fees,
                i.appraised_value,i.appraisal_report,to_char(i.valid_until,'YYYY-MM-DD') AS valid_until,to_char(i.renew_date,'YYYY-MM-DD') AS renew_date,i.status,i.linked_asset_id,
                a.cost AS book_cost,a.accumulated_amort,a.impairment,(a.cost-a.accumulated_amort-a.impairment) AS book_value
                FROM proj.ip_rights i LEFT JOIN proj.intangible_assets a ON a.asset_id=i.linked_asset_id ORDER BY i.ip_id")));
        });
        app.MapGet("/api/ip-detail", async (HttpRequest req, string id) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var ip = await conn.Rows("SELECT * FROM proj.ip_rights WHERE ip_id=@i", ("i", id));
            if (ip.Count == 0) return Deny("产权不存在");
            var logs = await conn.Rows("SELECT log_id,kind,detail,memo FROM proj.ip_events_log WHERE ip_id=@i ORDER BY log_id", ("i", id));
            return Results.Json(new { ip = JRows(ip)[0], logs = JRows(logs) });
        });
        app.MapGet("/api/intangibles", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows(@"SELECT asset_id,ip_id,name,cost,life_months,accumulated_amort,impairment,
                (cost-accumulated_amort-impairment) AS book_value,recognized_date,status FROM proj.intangible_assets ORDER BY asset_id")));
        });

        // ---------- 员工持股与股权激励中心 ----------
        app.MapGet("/api/esop-plans", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT plan_id,employee_id,form,status,quantity,ratio,price,platform_party,vesting,review,granted_qty,vested_qty,exercised_qty,sbc_expense FROM proj.esop_plans ORDER BY plan_id")));
        });
        app.MapGet("/api/esop-dividends", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT id,plan_id,period,amount,status FROM proj.esop_virtual_dividends ORDER BY id")));
        });
        app.MapGet("/api/esop-positions", async (HttpRequest req, string employeeId) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var em = await conn.Rows("SELECT party_id,name,is_shareholder FROM proj.employees WHERE employee_id=@i", ("i", employeeId));
            if (em.Count == 0) return Deny("员工不存在");
            var partyId = Pg.S(em[0]["party_id"]);
            var cap = await conn.Rows("SELECT subscribed,paid_in,status FROM proj.cap_positions WHERE party_id=@p AND cap_version=(SELECT MAX(version) FROM proj.cap_versions)", ("p", partyId));
            var plans = await conn.Rows("SELECT plan_id,form,status,quantity,ratio,granted_qty,vested_qty,exercised_qty,platform_party FROM proj.esop_plans WHERE employee_id=@i ORDER BY plan_id", ("i", employeeId));
            return Results.Json(new
            {
                employeeId, name = Pg.S(em[0]["name"]), isShareholder = (bool)em[0]["is_shareholder"]!,
                direct = JRows(cap), plans = JRows(plans),
                note = "股权权利、员工岗位权限、系统操作权限分别管理：入股不自动获得系统权限；股东知情查阅凭股东角色账号依法保障。虚拟分红权仅经济权益，不当然成为股东。"
            });
        });

        app.MapGet("/api/employees", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var rows = JRows(await conn.Rows(@"SELECT e.*, (SELECT MAX(period) FROM proj.payroll_lines pl WHERE pl.employee_id=e.employee_id) AS last_paid_period
                FROM proj.employees e ORDER BY e.employee_id"));
            // 1.8.2 敏感个人信息脱敏：非操作员/监事仅见掩码（银行/社保/身份证）
            if (c.Role is not ("Operator" or "Supervisor"))
                foreach (var r in rows)
                    foreach (var k in new[] { "bank_account", "social_account", "id_number" })
                        if (r.TryGetValue(k, out var v) && v is string s && s.Length > 8) r[k] = s[..4] + "****" + s[^4..];
            return Results.Json(rows);
        });

        // ---------- 法务库（关键词检索；条目=系统预置+事件新增，均可验真） ----------
        app.MapGet("/api/legal", async (HttpRequest req, string? q) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var rows = string.IsNullOrWhiteSpace(q)
                ? await conn.Rows("SELECT * FROM proj.legal_library ORDER BY entry_id")
                : await conn.Rows(@"SELECT * FROM proj.legal_library
                    WHERE title ILIKE @q OR keywords ILIKE @q OR scenario ILIKE @q OR options::text ILIKE @q OR clause_template ILIKE @q
                    ORDER BY entry_id", ("q", $"%{q.Trim()}%"));
            return Results.Json(JRows(rows));
        });

        // 薪酬密级=受限：明细仅本人与授权角色（操作员/监事），股东只见汇总
        app.MapGet("/api/payroll", async (HttpRequest req, string? period) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            if (c.Role is "Operator" or "Supervisor")
            {
                var lines = period is null
                    ? await conn.Rows("SELECT * FROM proj.payroll_lines ORDER BY id DESC LIMIT 200")
                    : await conn.Rows("SELECT * FROM proj.payroll_lines WHERE period=@p ORDER BY employee_id", ("p", period));
                var runsOp = await conn.Rows("SELECT run_id,period,totals,status,auto,receipt_hash,paid_event_id,source_event_id FROM proj.payroll_runs ORDER BY period DESC LIMIT 24");
                return Results.Json(new { detail = true, lines = JRows(lines), runs = JRows(runsOp) });
            }
            if (c.Role == "Employee")
            {
                var lines = await conn.Rows(@"SELECT pl.* FROM proj.payroll_lines pl JOIN proj.employees e ON e.employee_id=pl.employee_id
                    WHERE e.party_id=@p ORDER BY pl.period", ("p", (object?)c.PartyId ?? DBNull.Value));
                return Results.Json(new { detail = true, lines = JRows(lines) });
            }
            var runs = await conn.Rows("SELECT run_id,period,totals,status,auto,receipt_hash,source_event_id FROM proj.payroll_runs ORDER BY period DESC LIMIT 24");
            return Results.Json(new { detail = false, runs = JRows(runs) });
        });

        // ---------- 商业授权状态（只读展示，不含密钥） ----------
        app.MapGet("/api/license-status", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var s = LicenseGate.Current;
            return Results.Json(new { status = s.Status, enforce = LicenseGate.Enforce, expiresAt = s.ExpiresAt, lastOkAt = s.LastOkAt, message = s.Message, domain = LicenseGate.Domain, warningDays = LicenseOS.LicenseOSMeta.WarningDays, renewUrl = LicenseOS.LicenseOSMeta.RenewUrl, daysLeft = LicenseOS.LicenseOSMeta.DaysLeft(s.ExpiresAt) });
        });

        // ---------- 授权公开阶段（无需登录：未激活时整个后台含登录都不出现，只留激活页） ----------
        app.MapGet("/api/license-public", async () =>
        {
            var s = LicenseGate.Current;
            string? activatedAt = null; string? dbDomain = null;
            try
            {
                await using var conn = db.App();
                var rows = await conn.Rows("SELECT domain,activated_at FROM proj.license_state WHERE id=1");
                if (rows.Count > 0) { dbDomain = Pg.S(rows[0]["domain"]); activatedAt = rows[0]["activated_at"] as DateTime? is { } t ? t.ToString("o") : null; }
            }
            catch { }
            return Results.Json(new
            {
                injected = LicenseGate.Injected,
                status = s.Status,
                tampered = LicenseGate.TamperedLocal || s.Status == "tampered",
                uiLocked = LicenseGate.UiLocked,
                domain = dbDomain ?? LicenseGate.Domain,
                activatedAt,
                expiresAt = s.ExpiresAt,
                warningDays = LicenseOS.LicenseOSMeta.WarningDays,
                daysLeft = LicenseOS.LicenseOSMeta.DaysLeft(s.ExpiresAt),
                renewUrl = LicenseOS.LicenseOSMeta.RenewUrl,
                message = s.Message,
            });
        });

        // ---------- 授权激活（无需登录：输入证书→平台激活+验权→落库→解锁后台） ----------
        app.MapPost("/api/license-activate", async (HttpRequest req, JsonObject body) =>
        {
            var key = body["key"]?.GetValue<string>()?.Trim() ?? "";
            if (key == "") return Results.Json(new { error = "请输入授权证书密钥" }, statusCode: 400);
            var meta = LicenseOS.LicenseOSMeta.Parse();
            var server = Environment.GetEnvironmentVariable("EQUI_LICENSE_SERVER");
            if (string.IsNullOrEmpty(server)) { var au = meta["api_url"]?.GetValue<string>() ?? ""; server = au != "" ? (au.EndsWith("/api/v2") ? au[..^7] : au) : "https://sz.djkz.top"; }
            var apiKey = Environment.GetEnvironmentVariable("EQUI_LICENSE_API_KEY") ?? (meta["api_key"]?.GetValue<string>() ?? "");
            if (apiKey == "") return Results.Json(new { error = "本包未注入授权配置，无法激活" }, statusCode: 400);
            var domain = req.Host.Host ?? "localhost";
            var client = new LicenseClient();
            var (st, exp) = await client.ActivateAsync(server, apiKey, key, domain);
            if (st is not ("valid" or "active"))
                return Results.Json(new { error = "激活失败：密钥无效或已被平台暂停" }, statusCode: 403);
            var (cst, cexp) = await client.CheckAsync(server, apiKey, key, domain);
            exp = cexp ?? exp;
            await using var conn = db.App();
            await conn.Exec(@"INSERT INTO proj.license_state(id,license_key,domain,activated_at,updated_at) VALUES(1,@k,@d,@now,@now)
                ON CONFLICT (id) DO UPDATE SET license_key=@k,domain=@d,updated_at=@now", ("k", key), ("d", domain), ("now", DateTime.UtcNow));
            LicenseGate.Domain = domain;
            LicenseGate.Current = LicensePolicy.Evaluate(cst == "valid" ? "valid" : st, exp, DateTime.UtcNow, DateTimeOffset.UtcNow, 7);
            return Results.Json(new { ok = true, status = LicenseGate.Current.Status, expiresAt = exp, domain });
        });

        // ---------- 银行代发批量文件（CSV，UTF-8 BOM，主流企业网银代发格式） ----------
        app.MapGet("/api/payroll-batch", async (HttpRequest req, string period) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可下载代发文件");
            await using var conn = db.App();
            var rows = await conn.Rows(@"SELECT pl.employee_id, pl.net, e.name, e.profile FROM proj.payroll_lines pl
                JOIN proj.employees e ON e.employee_id=pl.employee_id WHERE pl.period=@p ORDER BY pl.employee_id", ("p", period));
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("序号,收款账号,户名,金额(元),用途");
            var i = 0;
            foreach (var r in rows)
            {
                var prof = r["profile"] is null ? new JsonObject() : Pg.J(r["profile"]);
                var acc = prof["bankAccount"]?.GetValue<string>() ?? "";
                sb.AppendLine($"{++i},{acc},{Pg.S(r["name"])},{Pg.D(r["net"]):0.00},工资");
            }
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return Results.File(bytes, "text/csv", $"payroll-batch-{period}.csv");
        });

        app.MapGet("/api/contracts", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT contract_id,category,contract_type,secrecy,status,signed_at,expires_on,parties FROM proj.contracts ORDER BY signed_at DESC");
            // 私密合同对非当事人隐藏条目内容
            var filtered = rows.Where(r =>
            {
                if (Pg.S(r["secrecy"]) != "Private") return true;
                return c.PartyId != null && Pg.S(r["parties"]).Contains(c.PartyId);
            });
            var employees = await conn.Rows("SELECT e.employee_id,e.name FROM proj.employees e WHERE e.leave_date IS NULL AND NOT EXISTS (SELECT 1 FROM proj.contracts ct WHERE ct.contract_type='劳动合同' AND ct.status='Signed' AND ct.parties::text LIKE '%'||e.party_id||'%')");
            // 2.1.0 合同全生命周期：剩余天数＋履约里程碑（只读）
            var ms = await conn.Rows("SELECT contract_id,milestone,performed_on,amount FROM proj.contract_milestones ORDER BY id");
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var enriched = filtered.Select(r =>
            {
                var d = new Dictionary<string, object?>(r);
                d["daysLeft"] = r["expires_on"] is DateTime exd ? (int?)(DateOnly.FromDateTime(exd).DayNumber - today.DayNumber) : null;
                d["milestones"] = ms.Where(m => Pg.S(m["contract_id"]) == Pg.S(r["contract_id"]))
                    .Select(m => new Dictionary<string, object?>
                    {
                        ["milestone"] = Pg.S(m["milestone"]),
                        ["performedOn"] = DateOnly.FromDateTime((DateTime)m["performed_on"]!).ToString(),
                        ["amount"] = Pg.D(m["amount"])
                    }).ToList();
                return d;
            });
            return Results.Json(new { contracts = JRows(enriched), missingLaborContract = JRows(employees) });
        });

        app.MapPost("/api/contracts/{id}/access", async (HttpRequest req, string id, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var draft = new EventStore.Draft("ContractAccessed", c.UserId, null, new JsonArray(),
                new JsonObject { ["contractId"] = id, ["purpose"] = body["purpose"]?.GetValue<string>() ?? "", ["dualAuthorized"] = body["dualAuthorized"]?.GetValue<bool>() ?? false });
            try
            {
                await using var conn = db.App();
                await Guard.Validate(conn, draft, c);
                await store.Append(draft);
                await using var conn2 = db.App();
                var rows = await conn2.Rows("SELECT * FROM proj.contracts WHERE contract_id=@c", ("c", id));
                return Results.Json(JRow(rows.FirstOrDefault()));
            }
            catch (GuardException g)
            {
                await store.Append(new EventStore.Draft("SecurityAlert", c.UserId, null, new JsonArray(),
                    new JsonObject { ["kind"] = g.Kind, ["detail"] = new JsonObject { ["contractId"] = id, ["message"] = g.Message } }));
                return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403);
            }
        });

        // ---------- 依据附件上传 ----------
        app.MapPost("/api/evidence", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            if (!req.HasFormContentType || req.Form.Files.Count == 0) return Results.BadRequest(new { error = "缺少文件" });
            var file = req.Form.Files[0];
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var bytes = ms.ToArray();
            var hash = HashChain.Sha256(Convert.ToBase64String(bytes));
            var dir = Environment.GetEnvironmentVariable("EQUI_EVIDENCE_DIR") ?? "/data/evidence";
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, hash);
            if (!File.Exists(path)) await File.WriteAllBytesAsync(path, bytes);
            var e = await store.Append(new EventStore.Draft("EvidenceUploaded", c.UserId, null, new JsonArray(),
                new JsonObject { ["fileHash"] = hash, ["fileName"] = file.FileName, ["storedPath"] = path }));
            return Results.Json(new { hash, fileName = file.FileName, eventId = e.EventId });
        }).DisableAntiforgery();
        app.MapGet("/api/evidence-file", async (string hash, HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            if (hash.Length != 64 || hash.Any(ch => !Uri.IsHexDigit(ch))) return Results.BadRequest(new { error = "哈希格式无效" });
            var dir = Environment.GetEnvironmentVariable("EQUI_EVIDENCE_DIR") ?? "/data/evidence";
            var path = Path.Combine(dir, hash);
            if (!File.Exists(path)) return Results.Json(new { error = "依据文件不存在" }, statusCode: 404);
            return Results.File(await File.ReadAllBytesAsync(path), "application/octet-stream");
        });

        // ---------- 验真 / 证据包 / 锚定 ----------
        app.MapGet("/api/verify", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            var report = await verifier.Verify();
            if (!report.Ok)
                await store.Append(new EventStore.Draft("SecurityAlert", c.UserId, null, new JsonArray(),
                    new JsonObject { ["kind"] = "VerifyFailed", ["detail"] = new JsonObject { ["chainErrors"] = new JsonArray(report.ChainErrors.Select(x => (JsonNode)x).ToArray()), ["diffs"] = new JsonArray(report.Diffs.Select(d => (JsonNode)new JsonObject { ["table"] = d.Table, ["missing"] = d.Missing, ["extra"] = d.Extra }).ToArray()) } }));
            return Results.Json(report);
        });
        // 1.8.0 显式修复：操作员确认 confirm=true 后单事务原子重放重建正式投影；日常验真只读不改数据
        app.MapPost("/api/verify/repair", async (HttpRequest req, bool confirm) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("重放修复仅操作员");
            if (!confirm) return Deny("须 confirm=true（修复将按事件流重建正式投影）");
            var ok = await verifier.Repair();
            await store.Append(new EventStore.Draft("SecurityAlert", c.UserId, null, new JsonArray(),
                new JsonObject { ["kind"] = "VerifyRepaired", ["detail"] = new JsonObject { ["ok"] = ok } }));
            return Results.Json(new { ok });
        });

        app.MapGet("/api/evidence-package", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role is not ("Shareholder" or "Supervisor" or "Operator")) return Deny("无权导出");
            var pkg = await verifier.EvidencePackage();
            return Results.Json(pkg);
        });

        app.MapPost("/api/anchor", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role is not ("Operator" or "Supervisor")) return Deny("无权锚定");
            await store.Anchor($"{HashChain.Attribution} | local-anchor:{DateTime.UtcNow:O}");
            return Results.Json(new { ok = true, note = "MVP 本地锚定记录；生产环境替换为可信时间戳/司法存证 API" });
        });

        app.MapPost("/api/accounts/{id}/status", async (HttpRequest req, string id, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var draft = new EventStore.Draft("AccountStatusChanged", c.UserId, null,
                new JsonArray(new JsonObject { ["name"] = "账号管理操作记录", ["hash"] = HashChain.Sha256(id + body.ToJsonString()) }),
                new JsonObject { ["userId"] = id, ["enabled"] = body["enabled"]?.GetValue<bool>() ?? true });
            try
            {
                await using var conn = db.App();
                await Guard.Validate(conn, draft, c);
                var e = await store.Append(draft);
                return Results.Json(new { ok = true, eventId = e.EventId });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });

        // ---------- 开发者赞助墙（独立于公司业务：不入事件链、不参与验真、公司清空不波及；append-only+哈希链防篡改） ----------
        app.MapGet("/api/sponsors", async () =>
        {
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT name,amount,message,proof_hash,created_at,row_hash FROM dev.sponsorships ORDER BY id DESC LIMIT 200");
            var total = await conn.Scalar("SELECT COALESCE(SUM(amount),0) FROM dev.sponsorships");
            return Results.Json(new
            {
                total = Pg.D(total),
                items = rows.Select(r => new { name = Pg.S(r["name"]), amount = Pg.D(r["amount"]), message = Pg.S(r["message"]), proofHash = r["proof_hash"] as string, at = r["created_at"], hash = Pg.S(r["row_hash"]) })
            });
        });
        app.MapPost("/api/sponsors", async (JsonObject body) =>
        {
            var name = (body["name"]?.GetValue<string>() ?? "").Trim();
            var message = (body["message"]?.GetValue<string>() ?? "").Trim();
            var proof = body["proofHash"]?.GetValue<string>();
            if (name.Length == 0 || name.Length > 40) return Results.BadRequest(new { error = "请填写姓名/习惯名称（40字内）" });
            if (message.Length > 100) return Results.BadRequest(new { error = "留言100字内" });
            var amount = body["amount"] is JsonNode an ? Convert.ToDecimal(an.GetValue<double>()) : 0m;
            if (amount <= 0 || amount > 100000) return Results.BadRequest(new { error = "金额须为赞赏码固定档位正数" });
            await using var conn = db.App();
            var prev = (await conn.Scalar("SELECT row_hash FROM dev.sponsorships ORDER BY id DESC LIMIT 1")) as string ?? HashChain.Genesis;
            var at = DateTimeOffset.UtcNow;
            var rowHash = HashChain.Sha256($"{prev}|{name}|{amount}|{message}|{proof}|{at:O}");
            await conn.Exec("INSERT INTO dev.sponsorships(name,amount,message,proof_hash,prev_hash,row_hash,created_at) VALUES(@n,@a,@m,@p,@ph,@rh,@at)",
                ("n", name), ("a", amount), ("m", message), ("p", (object?)proof ?? DBNull.Value), ("ph", prev), ("rh", rowHash), ("at", at.UtcDateTime));
            return Results.Json(new { ok = true, hash = rowHash });
        });
        app.MapPost("/api/sponsor-proof", async (HttpRequest req) =>
        {
            if (!req.HasFormContentType || req.Form.Files.Count == 0) return Results.BadRequest(new { error = "缺少文件" });
            var file = req.Form.Files[0];
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var bytes = ms.ToArray();
            if (bytes.Length > 5 * 1024 * 1024) return Results.BadRequest(new { error = "截图不超过5MB" });
            var hash = HashChain.Sha256(Convert.ToBase64String(bytes));
            var dir = Path.Combine(Environment.GetEnvironmentVariable("EQUI_EVIDENCE_DIR") ?? "/data/evidence", "dev-sponsor");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, hash);
            if (!File.Exists(path)) await File.WriteAllBytesAsync(path, bytes);
            return Results.Json(new { hash });
        }).DisableAntiforgery();

        // ---------- 外部电商集成：WooCommerce 订单完成 webhook（HMAC 签名+幂等+归属操作员） ----------
        app.MapPost("/api/integrations/woocommerce", async (HttpRequest req) =>
        {
            using var sr = new StreamReader(req.Body);
            var body = await sr.ReadToEndAsync();
            var sig = req.Headers["X-WC-Webhook-Signature"].FirstOrDefault();
            var secret = Environment.GetEnvironmentVariable("EQUI_WOO_SECRET");
            var (ok, msg) = await EquiLedger.Engine.WooCommerce.Ingest(db, store, body, sig, secret);
            return Results.Json(new { ok, msg }, statusCode: ok ? 200 : 400);
        });

        // ---------- 经营业务通用台账（37 菜单：新增领域 + 现有菜单补充内容） ----------
        app.MapGet("/api/biz", async (HttpRequest req, string? kind, string? refId, int limit = 200) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var rows = await conn.Rows(@"SELECT record_id,kind,ref_id,title,data,links,owner,priority,due_at,amount,note,status,source_event_id,at
                FROM proj.biz_records WHERE (@k='' OR kind=@k) AND (@r='' OR ref_id=@r) ORDER BY at DESC LIMIT @l",
                ("k", kind ?? ""), ("r", refId ?? ""), ("l", limit));
            return Results.Json(new { rows = JRows(rows) });
        });

        app.MapPost("/api/biz", async (HttpRequest req, JsonObject body) =>
        {
            var caller = await Auth(req, db);
            if (caller is null) return Deny("未登录");
            if (caller.Role != "Operator") return Deny("仅操作员可登记经营台账");
            var draft = new EventStore.Draft("BizRecorded", caller.UserId, null, body["evidence"] ?? new JsonArray(), body);
            try
            {
                await using (var conn = db.App()) await Guard.Validate(conn, draft, caller);
                var e = await store.Append(draft);
                return Results.Json(new { ok = true, eventId = e.EventId, recordId = body["bizId"]?.GetValue<string>() ?? $"BIZ-{e.EventId}" });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
            catch (Exception ex) { return Results.Json(new { error = ex.Message }, statusCode: 400); }
        });

        app.MapPost("/api/biz-status", async (HttpRequest req, JsonObject body) =>
        {
            var caller = await Auth(req, db);
            if (caller is null) return Deny("未登录");
            if (caller.Role != "Operator") return Deny("仅操作员可变更台账状态");
            var draft = new EventStore.Draft("BizStatusChanged", caller.UserId, null, new JsonArray(), body);
            try
            {
                await using (var conn = db.App()) await Guard.Validate(conn, draft, caller);
                var e = await store.Append(draft);
                return Results.Json(new { ok = true, eventId = e.EventId });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
            catch (Exception ex) { return Results.Json(new { error = ex.Message }, statusCode: 400); }
        });

        app.MapGet("/api/health", () => Results.Json(new { ok = true, service = "EquiLedger", time = DateTime.UtcNow }));

        // ---------- 版本号（公开，免登录）：界面页脚与关于弹窗的唯一版本来源 ----------
        app.MapGet("/api/version", () => Results.Json(new
        {
            version = Core.BuildInfo.Version,
            product = Core.BuildInfo.Product,
            fullName = Core.BuildInfo.FullName
        }));

        // ---------- 设立状态（公开）：已设立则前端不再显示设立向导 ----------
        app.MapGet("/api/setup-status", async () =>
        {
            var foundedAt = await Maintenance.FoundedAt(db);
            return Results.Json(new { founded = foundedAt != null, foundedAt, graceWindow = Maintenance.WithinGraceWindow(foundedAt) });
        });

        // ---------- 冷静期不再提供清空：企业数据永久保留；密码重置/账号恢复/操作员更换/紧急接管均不触发清库 ----------
        app.MapPost("/api/reset", (HttpRequest req) =>
        {
            // 任何调用（含未登录）一律拒绝清空：不存在清库代码路径
            return Results.Json(new
            {
                error = "设立冷静期不提供清空重来：企业数据/决议/事件流/合同永久保留。资料更正走「个人账号」或更正决议；换操作员走「组织权限→操作员交接」；操作员失联/重病/去世走「紧急接管」。",
                kind = "NoWipe"
            }, statusCode: 400);
        });

        // ---------- 1.6.0 人员档案：全员表单（治理+操作员看全部；本人看自己）；敏感雇佣字段须线上决议 ----------
        app.MapGet("/api/archives", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            const string cols = "archive_id,subject_type,user_id,employee_id,name,emp_no,gender,department,position,hire_date,leave_date,status,retained_until,phone,email";
            var rows = c.Role is "Operator" or "Chairman" or "Director" or "Shareholder" or "Supervisor"
                ? await conn.Rows($"SELECT {cols} FROM proj.archives ORDER BY created_at LIMIT 500")
                : await conn.Rows($"SELECT {cols} FROM proj.archives WHERE user_id=@u", ("u", c.UserId));
            return Results.Json(JRows(rows));
        });
        app.MapGet("/api/archives/detail", async (string id, HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT * FROM proj.archives WHERE archive_id=@a", ("a", id));
            if (rows.Count == 0) return Results.Json(new { error = "档案不存在" }, statusCode: 404);
            var ar = rows[0];
            var isSelf = Pg.S(ar["user_id"]) == c.UserId;
            if (!isSelf && c.Role is not ("Operator" or "Chairman" or "Director" or "Shareholder" or "Supervisor")) return Deny("无权查看他人档案");
            var party = Pg.S(ar["subject_type"]) == "Account"
                ? (await conn.Scalar("SELECT party_id FROM proj.accounts WHERE user_id=@u", ("u", Pg.S(ar["user_id"])))) as string ?? ""
                : (await conn.Scalar("SELECT party_id FROM proj.employees WHERE employee_id=@e", ("e", Pg.S(ar["employee_id"])))) as string ?? "";
            var eids = new List<string>();
            if (Pg.S(ar["employee_id"]) != "") eids.Add(Pg.S(ar["employee_id"]));
            if (party != "")
                foreach (var er in await conn.Rows("SELECT employee_id FROM proj.employees WHERE party_id=@p", ("p", party)))
                    if (!eids.Contains(Pg.S(er["employee_id"]))) eids.Add(Pg.S(er["employee_id"]));
            var shares = party == "" ? new List<Dictionary<string, object?>>() : JRows(await conn.Rows(
                "SELECT party_id,subscribed,paid_in,status FROM proj.cap_positions WHERE cap_version=(SELECT COALESCE(MAX(version),0) FROM proj.cap_versions) AND party_id=@p", ("p", party)));
            var payroll = eids.Count == 0 ? new List<Dictionary<string, object?>>() : JRows(await conn.Rows(
                "SELECT period,employee_id,gross,si_personal,iit,net,derivation FROM proj.payroll_lines WHERE employee_id=ANY(@e) ORDER BY period DESC LIMIT 6", ("e", eids.ToArray())));
            var commissions = eids.Count == 0 ? new List<Dictionary<string, object?>>() : JRows(await conn.Rows(
                "SELECT period,order_id,amount,status,rule_ref FROM proj.commissions WHERE employee_id=ANY(@e) ORDER BY period DESC LIMIT 12", ("e", eids.ToArray())));
            var city = eids.Count == 0 ? "" : (await conn.Scalar("SELECT social_insurance_city FROM proj.employees WHERE employee_id=@e", ("e", eids[0]))) as string ?? "";
            var idn = Pg.S(ar["id_number"]);
            var masked = idn.Length >= 10 ? idn[..6] + "********" + idn[^4..] : idn;
            var bank = Pg.S(ar["bank_account"]);
            if (!isSelf && c.Role is not ("Operator" or "Supervisor")) bank = bank.Length > 8 ? bank[..4] + "****" + bank[^4..] : "****";
            return Results.Json(new
            {
                archive = JRow(ar),
                idMasked = masked,
                bankMasked = bank.Length > 8 ? bank[..4] + "********" + bank[^4..] : bank,
                shares, payroll, commissions,
                social = new { city, account = Pg.S(ar["social_account"]), siPersonalLatest = payroll.Count > 0 ? payroll[0]["si_personal"] : null },
                canEditSelf = isSelf,
                isOperator = c.Role == "Operator"
            });
        });
        app.MapPost("/api/archive/create", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可上传建档");
            var draft = new EventStore.Draft("ArchiveCreated", c.UserId, null,
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()), (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject()));
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); var e = await store.Append(draft); return Results.Json(new { ok = true, archiveId = "AR" + e.EventId.ToString("N")[..10], hash = e.Hash }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/archive/contact", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var payload = (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject());
            if (c.Role != "Operator") payload["userId"] = c.UserId;
            var draft = new EventStore.Draft("ArchiveContactUpdated", c.UserId, null, new JsonArray(), payload);
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/archive/identity", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var payload = (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject());
            var self = c.Role != "Operator" || payload["userId"]?.GetValue<string>() == c.UserId;
            if (self)
            {
                await using var oc = db.App();
                var opHash = await oc.Scalar("SELECT op_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)) as string;
                if (opHash == null) return Deny("请先在「个人账号」设置操作密码");
                if (!Crypto.VerifyPassword(body["opSecret"]?.GetValue<string>() ?? "", opHash)) return Deny("操作密码错误：实名相片更新二次认证未通过");
                payload["userId"] = c.UserId;
                payload["opVerified"] = true;
            }
            var draft = new EventStore.Draft("ArchiveIdentityUpdated", c.UserId, body["resolutionNo"]?.GetValue<string>(),
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()), payload);
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/archive/employment", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("雇佣敏感字段变更仅限操作员凭线上决议");
            var draft = new EventStore.Draft("ArchiveEmploymentUpdated", c.UserId, body["resolutionNo"]?.GetValue<string>(),
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()), (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject()));
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapGet("/api/form-templates", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role is not ("Operator" or "Chairman" or "Director" or "Shareholder" or "Supervisor")) return Deny("仅治理身份与操作员可查看模板");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT template_id,name,event_type,fields,status,resolution_no,created_at FROM proj.form_templates ORDER BY created_at DESC LIMIT 100")));
        });
        app.MapPost("/api/form-template/submit", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("模板由操作员设计提交");
            var draft = new EventStore.Draft("FormTemplateSubmitted", c.UserId, null,
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()), (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject()));
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); var e = await store.Append(draft); return Results.Json(new { ok = true, templateId = "FT" + e.EventId.ToString("N")[..10], resolutionNo = "RES-FT-" + e.EventId.ToString("N")[..10] }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/form-template/review", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("模板启用/驳回由操作员凭决议执行");
            var draft = new EventStore.Draft("FormTemplateReviewed", c.UserId, body["resolutionNo"]?.GetValue<string>(),
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()),
                new JsonObject { ["templateId"] = body["templateId"]?.GetValue<string>() ?? "", ["approve"] = body["approve"]?.GetValue<bool>() ?? false, ["name"] = body["name"]?.GetValue<string>() ?? "", ["eventType"] = body["eventType"]?.GetValue<string>() ?? "" });
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });

        // 2.0.0 MRP 净需求测算（只读）：订单剩余×BOM−现有库存→缺料与采购估算
        app.MapGet("/api/mrp", async (HttpRequest req, string orderNo) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            var po = await conn.Rows("SELECT * FROM proj.production_orders WHERE order_no=@o", ("o", orderNo));
            if (po.Count == 0) return Results.Json(new { error = "生产订单不存在" }, statusCode: 404);
            var remain = Pg.D(po[0]["qty"]) - Pg.D(po[0]["completed_qty"]);
            var lines = new List<object>(); var total = 0m;
            foreach (var bl in Pg.J(po[0]["bom"]) as JsonArray ?? new JsonArray())
            {
                var mid = bl!["materialId"]!.GetValue<string>(); var need = Convert.ToDecimal(bl["qtyPer"]!.ToString()) * remain;
                var st = await conn.Rows("SELECT qty,avg_cost FROM proj.stock_balances WHERE material_id=@m", ("m", mid));
                var stock = st.Sum(r => Pg.D(r["qty"]));
                var wavg = stock > 0 ? st.Sum(r => Pg.D(r["qty"]) * Pg.D(r["avg_cost"])) / stock : 0m;
                var shortq = Math.Max(0, need - stock); var est = Math.Round(shortq * wavg, 2); total += est;
                lines.Add(new { materialId = mid, need, stock, shortQty = shortq, avgCost = Math.Round(wavg, 4), estCost = est });
            }
            return Results.Json(new { orderNo, remain, lines, totalEstCost = total });
        });

        // ---------- 1.9.6 集团树只读总览：各公司独立实例；上级持下级签发的只读凭证向下浏览，无任何操作权；下级无向上通道 ----------
        app.MapPost("/api/group/grant", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可签发集团只读浏览凭证");
            var parentName = (body["parentName"]?.GetValue<string>() ?? "").Trim();
            if (parentName == "") return Results.Json(new { error = "请填写上级公司名称" }, statusCode: 400);
            var days = body["days"]?.GetValue<int>() ?? 0;
            var token = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).Replace("+", "-").Replace("/", "_").TrimEnd('=');
            await using var conn = db.App();
            await conn.Exec("INSERT INTO proj.group_grants(token,parent_name,expires_at) VALUES(@t,@p,@e)",
                ("t", token), ("p", parentName), ("e", days > 0 ? (object)DateTime.UtcNow.AddDays(days) : DBNull.Value));
            return Results.Json(new { ok = true, token, note = "凭证仅显示这一次，请交上级公司操作员登记；可随时吊销，吊销后上级立即无法读取" });
        });
        app.MapGet("/api/group/grants", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可查看浏览凭证");
            await using var conn = db.App();
            return Results.Json(await conn.Rows("SELECT id,parent_name,enabled,created_at,expires_at,last_used FROM proj.group_grants ORDER BY id"));
        });
        app.MapPost("/api/group/revoke", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可吊销浏览凭证");
            await using var conn = db.App();
            await conn.Exec("UPDATE proj.group_grants SET enabled=FALSE WHERE id=@i", ("i", body["id"]?.GetValue<long>() ?? 0));
            return Results.Json(new { ok = true });
        });
        // 下级快照：凭证鉴权（非登录会话）、只读、汇总口径，不含身份证/银行账号等个人敏感字段；depth 递归看穿下层（上限4防环）
        app.MapGet("/api/group/snapshot", async (string token, int depth) =>
        {
            await using var conn = db.App();
            var g = await conn.Rows("SELECT id,enabled,expires_at FROM proj.group_grants WHERE token=@t", ("t", token ?? ""));
            if (g.Count == 0 || !(bool)g[0]["enabled"]! || (g[0]["expires_at"] is DateTime exd && exd < DateTime.UtcNow))
                return Results.Json(new { error = "凭证无效或已吊销" }, statusCode: 403);
            await conn.Exec("UPDATE proj.group_grants SET last_used=NOW() WHERE id=@i", ("i", g[0]["id"]));
            return Results.Json(await GroupSnapshot(db, Math.Clamp(depth, 0, 4)));
        });
        app.MapPost("/api/group/children", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可登记下级公司");
            var name = (body["name"]?.GetValue<string>() ?? "").Trim();
            var url = (body["baseUrl"]?.GetValue<string>() ?? "").Trim().TrimEnd('/');
            var kind = body["kind"]?.GetValue<string>() == "third" ? "third" : "equi";
            var tok = body["token"]?.GetValue<string>() ?? "";
            var method = (body["method"]?.GetValue<string>() ?? "GET").ToUpperInvariant() == "POST" ? "POST" : "GET";
            var headers = body["headers"] as JsonObject ?? new JsonObject();
            var reqBody = body["body"]?.GetValue<string>() ?? "";
            var map = body["map"] as JsonObject ?? new JsonObject();
            if (name == "" || !url.StartsWith("http") || (kind == "equi" && tok == "")) return Results.Json(new { error = "请填写公司名与实例地址；EquiLedger 实例还须只读凭证" }, statusCode: 400);
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            try
            {
                var resp = await GroupFetch(http, kind, url, tok, method, headers, reqBody);
                if (!resp.IsSuccessStatusCode) return Results.Json(new { error = $"校验失败：下级接口拒绝（{(int)resp.StatusCode}）" }, statusCode: 400);
            }
            catch (Exception ex) { return Results.Json(new { error = "无法连接下级接口：" + ex.Message }, statusCode: 400); }
            await using var conn = db.App();
            await conn.Exec("INSERT INTO proj.group_children(name,base_url,token,kind,http_method,req_body,auth_headers,map) VALUES(@n,@u,@t,@k,@m,@b,@h::jsonb,@mp::jsonb)",
                ("n", name), ("u", url), ("t", tok), ("k", kind), ("m", method), ("b", reqBody), ("h", headers.ToJsonString()), ("mp", map.ToJsonString()));
            return Results.Json(new { ok = true });
        });
        app.MapGet("/api/group/children", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可查看下级登记");
            await using var conn = db.App();
            return Results.Json(await conn.Rows("SELECT id,name,base_url,kind,enabled,added_at,last_ok FROM proj.group_children ORDER BY id"));
        });
        app.MapPost("/api/group/children/remove", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可移除下级登记");
            await using var conn = db.App();
            await conn.Exec("DELETE FROM proj.group_children WHERE id=@i", ("i", body["id"]?.GetValue<long>() ?? 0));
            return Results.Json(new { ok = true });
        });
        // 上级总览：服务端逐一下拉快照（凭证不出服务端），失败降级为离线卡片；治理角色只读
        app.MapGet("/api/group/overview", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role is not ("Operator" or "Chairman" or "Director" or "Supervisor" or "Shareholder")) return Deny("无权访问");
            await using var conn = db.App();
            var kids = await conn.Rows("SELECT * FROM proj.group_children WHERE enabled=TRUE ORDER BY id");
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var list = new List<object>();
            foreach (var k in kids)
            {
                var id = (long)k["id"]!;
                var kind = Pg.S(k["kind"]);
                try
                {
                    var resp = await GroupFetch(http, kind, Pg.S(k["base_url"]), Pg.S(k["token"]), Pg.S(k["http_method"]),
                        (Pg.J(k["auth_headers"]) as JsonObject) ?? new JsonObject(), Pg.S(k["req_body"]), 3);
                    if (resp.IsSuccessStatusCode)
                    {
                        var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync())!.AsObject();
                        JsonNode snap = kind == "third" ? GroupThirdSnap(doc, (Pg.J(k["map"]) as JsonObject) ?? new JsonObject()) : doc;
                        list.Add(new { id, name = Pg.S(k["name"]), baseUrl = Pg.S(k["base_url"]), kind, ok = true, snapshot = snap });
                        await conn.Exec("UPDATE proj.group_children SET last_ok=NOW() WHERE id=@i", ("i", id));
                    }
                    else list.Add(new { id, name = Pg.S(k["name"]), kind, ok = false, error = $"下级拒绝（{(int)resp.StatusCode}）：凭证可能已被吊销或接口鉴权失败" });
                }
                catch (Exception ex) { list.Add(new { id, name = Pg.S(k["name"]), kind, ok = false, error = "无法连接：" + ex.Message }); }
            }
            return Results.Json(new { children = list });
        });
        // 2.2.3 集团内部往来对象名录（运营配置，操作员维护；各层自管，用于提取内部应收/应付候选）
        app.MapGet("/api/group/internal-parties", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            await using var conn = db.App();
            return Results.Json(await conn.Rows("SELECT id,name,note,added_at FROM proj.group_internal_parties ORDER BY id"));
        });
        app.MapPost("/api/group/internal-parties", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可维护内部往来名录");
            var name = (body["name"]?.GetValue<string>() ?? "").Trim();
            if (name == "") return Results.Json(new { error = "请填写内部公司名（须与对方账面客户/供应商名称一致）" }, statusCode: 400);
            await using var conn = db.App();
            await conn.Exec("INSERT INTO proj.group_internal_parties(name,note) VALUES(@n,@no) ON CONFLICT (name) DO UPDATE SET note=@no",
                ("n", name), ("no", body["note"]?.GetValue<string>() ?? ""));
            return Results.Json(new { ok = true });
        });
        app.MapPost("/api/group/internal-parties/delete", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可维护内部往来名录");
            await using var conn = db.App();
            await conn.Exec("DELETE FROM proj.group_internal_parties WHERE id=@i", ("i", body["id"]?.GetValue<long>() ?? 0));
            return Results.Json(new { ok = true });
        });
        // 2.2.3 抵消分录（操作员凭内部交易凭据登记；合并数=简单加总−已登记分录，系统不自动猜测）
        app.MapPost("/api/group/eliminations", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可登记抵消分录");
            var kind = body["kind"]?.GetValue<string>() ?? "";
            var amount = decimal.TryParse(body["amount"]?.ToString(), out var am) ? am : 0;
            if (!EquiLedger.Engine.ConsolidationPolicy.ValidKind(kind) || amount <= 0)
                return Results.Json(new { error = "抵消种类无效或金额须大于0" }, statusCode: 400);
            await using var conn = db.App();
            await conn.Exec("INSERT INTO proj.group_eliminations(kind,amount,note) VALUES(@k,@a,@n)",
                ("k", kind), ("a", amount), ("n", body["note"]?.GetValue<string>() ?? ""));
            return Results.Json(new { ok = true });
        });
        app.MapPost("/api/group/eliminations/delete", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可删除抵消分录");
            await using var conn = db.App();
            await conn.Exec("DELETE FROM proj.group_eliminations WHERE id=@i", ("i", body["id"]?.GetValue<long>() ?? 0));
            return Results.Json(new { ok = true });
        });
        // 2.2.3 合并工作底稿：本层＋全链快照简单加总，列内部往来候选与已登记抵消，输出合并后四数（只读）
        app.MapGet("/api/group/consolidated", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role is not ("Operator" or "Chairman" or "Director" or "Supervisor" or "Shareholder")) return Deny("无权访问");
            var self = await GroupSnapshot(db, 0);
            var tree = await GroupSnapshot(db, 3);
            var nodes = new List<JsonObject> { self };
            void Walk(JsonNode? n)
            {
                foreach (var k in n?["childrenSummary"] as JsonArray ?? new JsonArray())
                    if (k?["ok"]?.GetValue<bool>() == true && k["snapshot"] is JsonObject s) { nodes.Add(s); Walk(s); }
            }
            Walk(tree);
            decimal Sum(string key) => nodes.Sum(n => n[key] is JsonValue v && v.TryGetValue(out decimal d) ? d : 0m);
            var assets = Sum("totalAssets"); var liab = Sum("totalLiabilities"); var equity = Sum("totalEquity"); var profit = Sum("netProfit");
            await using var conn = db.App();
            var erows = await conn.Rows("SELECT id,kind,amount,note,created_at FROM proj.group_eliminations ORDER BY id");
            var entries = erows.Select(r => (kind: Pg.S(r["kind"]), amount: Pg.D(r["amount"]))).ToList();
            var cons = EquiLedger.Engine.ConsolidationPolicy.Apply(assets, liab, equity, profit, entries);
            return Results.Json(new
            {
                nodeCount = nodes.Count,
                sums = new JsonObject { ["assets"] = assets, ["liabilities"] = liab, ["equity"] = equity, ["netProfit"] = profit },
                candidates = new JsonObject { ["internalReceivable"] = Sum("internalReceivable"), ["internalPayable"] = Sum("internalPayable") },
                entries = erows,
                consolidated = cons,
                kinds = EquiLedger.Engine.ConsolidationPolicy.Kinds.Select(k => new { kind = k.kind, cn = k.cn, effect = k.effect }),
                nodes = nodes.Select(n => new { name = n["company"]?["name"]?.ToString() ?? "本公司", assets = n["totalAssets"], liabilities = n["totalLiabilities"], equity = n["totalEquity"], netProfit = n["netProfit"], internalReceivable = n["internalReceivable"], internalPayable = n["internalPayable"] })
            });
        });

        // ---------- 1.7.0 统一签署体系：印章与电子签章管理 + 签署档案 + Passkey 本地生物验证 ----------
        // 1.8.1 外部签章适配层状态（预留未接入明示）
        app.MapGet("/api/esign/status", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || !ReadRoles.Contains(c.Role)) return Deny("无权访问");
            return Results.Json(EquiLedger.Engine.SignProvider.Status());
        });
        // 2.1.3 配置化正式接入：真实调用服务商 REST（签署流/存证/实名/连接自检）；结果由前端写入 certRef 入链，重放不重复外呼
        app.MapPost("/api/esign/sign", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可发起服务商签署");
            var p = EquiLedger.Engine.SignProvider.Resolve();
            if (p is null) return Results.Json(new { error = "未配置第三方签章服务环境变量" }, statusCode: 400);
            try
            {
                var flow = await p.SignAsync(body["docRef"]?.GetValue<string>() ?? "", body["docHash"]?.GetValue<string>() ?? "", body["signer"]?.GetValue<string>() ?? c.UserId, body["options"] as JsonObject ?? new JsonObject());
                var ev = await p.EvidenceAsync(flow);
                return Results.Json(new { provider = p.Name, flowId = flow, evidence = ev });
            }
            catch (Exception ex) { return Results.Json(new { error = ex.Message }, statusCode: 502); }
        });
        app.MapPost("/api/esign/realname", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可发起服务商实名");
            var p = EquiLedger.Engine.SignProvider.Resolve();
            if (p is null) return Results.Json(new { error = "未配置第三方签章服务环境变量" }, statusCode: 400);
            try { return Results.Json(new { provider = p.Name, subjectId = await p.RealNameAsync(body["subject"]?.GetValue<string>() ?? "", body["materials"] as JsonObject ?? new JsonObject()) }); }
            catch (Exception ex) { return Results.Json(new { error = ex.Message }, statusCode: 502); }
        });
        app.MapGet("/api/esign/test", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可自检");
            var (ok, message) = await EquiLedger.Engine.SignProvider.ProbeAsync();
            return Results.Json(new { ok, message, provider = EquiLedger.Engine.SignProvider.ConfiguredName });
        });
        // 2.2.1 OCR 票据识别：配置驱动第三方 OCR（EQUI_OCR_API_BASE/KEY/PATH）；识别文本供操作员核对后导入，不自动入账
        app.MapPost("/api/ocr/recognize", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("仅操作员可发起 OCR");
            var b = Environment.GetEnvironmentVariable("EQUI_OCR_API_BASE") ?? "";
            if (b == "") return Results.Json(new { error = "未配置 OCR 服务（EQUI_OCR_API_BASE/KEY/PATH）" }, statusCode: 400);
            var path = Environment.GetEnvironmentVariable("EQUI_OCR_PATH");
            if (string.IsNullOrEmpty(path)) path = "/ocr";
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            using var msg = new HttpRequestMessage(HttpMethod.Post, b.TrimEnd('/') + path);
            var key = Environment.GetEnvironmentVariable("EQUI_OCR_KEY") ?? "";
            if (key != "") msg.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
            msg.Content = new StringContent(new JsonObject { ["image"] = body["image"]?.ToString() ?? "", ["name"] = body["name"]?.ToString() ?? "" }.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            try
            {
                using var resp = await http.SendAsync(msg);
                var txt = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode) return Results.Json(new { error = $"OCR 服务 {(int)resp.StatusCode}：{txt[..Math.Min(200, txt.Length)]}" }, statusCode: 502);
                var j = JsonNode.Parse(txt) ?? new JsonObject();
                return Results.Json(new { text = j["text"]?.ToString() ?? j["result"]?.ToString() ?? txt, raw = j });
            }
            catch (Exception ex) { return Results.Json(new { error = ex.Message }, statusCode: 502); }
        });
        app.MapGet("/api/seals", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT * FROM proj.seals ORDER BY created_at LIMIT 200")));
        });
        app.MapPost("/api/seal/register", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("印章登记申请由操作员提交");
            var draft = new EventStore.Draft("SealRegistered", c.UserId, null,
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()), (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject()));
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); var e = await store.Append(draft); return Results.Json(new { ok = true, sealId = "SL" + e.EventId.ToString("N")[..10], resolutionNo = "RES-SEAL-" + e.EventId.ToString("N")[..10] }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/seal/activate", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("印章启用由操作员凭决议执行");
            var draft = new EventStore.Draft("SealActivated", c.UserId, body["resolutionNo"]?.GetValue<string>(),
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()),
                new JsonObject { ["sealId"] = body["sealId"]?.GetValue<string>() ?? "", ["name"] = body["name"]?.GetValue<string>() ?? "", ["kind"] = body["kind"]?.GetValue<string>() ?? "" });
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/seal/suspend", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("印章停用为操作员风控处置");
            var draft = new EventStore.Draft("SealSuspended", c.UserId, null,
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()), (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject()));
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/seal/revoke", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null || c.Role != "Operator") return Deny("印章撤销由操作员凭决议执行");
            var draft = new EventStore.Draft("SealRevoked", c.UserId, body["resolutionNo"]?.GetValue<string>(),
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()),
                new JsonObject { ["sealId"] = body["sealId"]?.GetValue<string>() ?? "", ["name"] = body["name"]?.GetValue<string>() ?? "", ["kind"] = body["kind"]?.GetValue<string>() ?? "", ["reason"] = body["reason"]?.GetValue<string>() ?? "" });
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapPost("/api/seal/stamp", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var payload = (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject());
            payload["role"] = c.Role;
            var draft = new EventStore.Draft("SealStamped", c.UserId, body["resolutionNo"]?.GetValue<string>(),
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()), payload);
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); var e = await store.Append(draft); return Results.Json(new { ok = true, usageId = "SU" + e.EventId.ToString("N")[..10] }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapGet("/api/signed-docs", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT * FROM proj.signed_docs ORDER BY locked_at DESC LIMIT 200")));
        });
        app.MapGet("/api/seal/usages", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var rows = c.Role is "Operator" or "Chairman" or "Director" or "Shareholder" or "Supervisor"
                ? await conn.Rows("SELECT * FROM proj.seal_usages ORDER BY created_at DESC LIMIT 300")
                : await conn.Rows("SELECT * FROM proj.seal_usages WHERE user_id=@u ORDER BY created_at DESC LIMIT 100", ("u", c.UserId));
            return Results.Json(JRows(rows));
        });
        app.MapPost("/api/sign", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var payload = (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject());
            payload["role"] = c.Role;
            if (payload["method"]?.GetValue<string>() == "InternalConfirm")
            {
                await using var oc = db.App();
                var opHash = await oc.Scalar("SELECT op_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)) as string;
                if (opHash == null) return Deny("请先在「个人账号」设置操作密码");
                if (!Crypto.VerifyPassword(body["opSecret"]?.GetValue<string>() ?? "", opHash)) return Deny("操作密码错误：内部确认二次认证未通过");
                payload["opVerified"] = true;
            }
            var draft = new EventStore.Draft("SignatureRecorded", c.UserId, null,
                (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()), payload);
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); var e = await store.Append(draft); return Results.Json(new { ok = true, signId = "SG" + e.EventId.ToString("N")[..10] + c.UserId }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
        app.MapGet("/api/signs", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var rows = c.Role is "Operator" or "Supervisor"
                ? await conn.Rows("SELECT * FROM proj.sign_records ORDER BY created_at DESC LIMIT 300")
                : await conn.Rows("SELECT * FROM proj.sign_records WHERE user_id=@u ORDER BY created_at DESC LIMIT 100", ("u", c.UserId));
            return Results.Json(JRows(rows));
        });
        app.MapGet("/api/sign/verify", async (string hash, HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var rows = await conn.Rows("SELECT sign_id,user_id,role_at_sign,doc_type,doc_ref,doc_version,doc_hash,method,opinion,signature_hash,cert_ref,created_at FROM proj.sign_records WHERE signature_hash=@h OR doc_hash=@h ORDER BY created_at DESC LIMIT 20", ("h", hash));
            return Results.Json(new { ok = rows.Count > 0, records = JRows(rows) });
        });
        app.MapPost("/api/session/verify", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var pwd = await conn.Scalar("SELECT pwd_hash FROM proj.accounts WHERE user_id=@u", ("u", c.UserId)) as string;
            if (pwd == null || !Crypto.VerifyPassword(body["password"]?.GetValue<string>() ?? "", pwd)) return Deny("登录密码核验未通过：签署前须本人再次验证身份");
            return Results.Json(new { ok = true });
        });
        app.MapGet("/api/passkeys", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            return Results.Json(JRows(await conn.Rows("SELECT credential_id,sign_count,created_at FROM proj.passkey_credentials WHERE user_id=@u", ("u", c.UserId))));
        });
        app.MapGet("/api/passkey/register-options", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var (key, ch) = WebAuthn.NewChallenge(c.UserId);
            return Results.Json(new
            {
                challengeKey = key,
                publicKey = new
                {
                    challenge = ch,
                    rp = new { name = "玄铁栈道 EquiLedger", id = req.Host.Host },
                    user = new { id = WebAuthn.B64Url(System.Text.Encoding.UTF8.GetBytes(c.UserId)), name = c.UserId, displayName = c.UserId },
                    pubKeyCredParams = new[] { new { type = "public-key", alg = -7 } },
                    authenticatorSelection = new { authenticatorAttachment = "platform", userVerification = "required", residentKey = "preferred" },
                    attestation = "none",
                    timeout = 60000
                }
            });
        });
        app.MapPost("/api/passkey/register", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            try
            {
                var chKey = body["challengeKey"]?.GetValue<string>() ?? "";
                var cd = WebAuthn.FromB64Url(body["clientDataJSON"]?.GetValue<string>() ?? "");
                var cdj = (JsonObject)System.Text.Json.Nodes.JsonNode.Parse(System.Text.Encoding.UTF8.GetString(cd))!;
                if (!WebAuthn.TakeChallenge(chKey, cdj["challenge"]?.GetValue<string>() ?? "", c.UserId)) return Deny("challenge 失效或不符");
                var (credId, pub) = WebAuthn.ParseRegistration(WebAuthn.FromB64Url(body["attestationObject"]?.GetValue<string>() ?? ""), cd, cdj["challenge"]?.GetValue<string>() ?? "", $"{req.Scheme}://{req.Host}", req.Host.Host);
                var draft = new EventStore.Draft("PasskeyRegistered", c.UserId, null, new JsonArray(),
                    new JsonObject { ["credentialId"] = credId, ["publicKey"] = pub, ["userId"] = c.UserId });
                await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft);
                return Results.Json(new { ok = true, credentialId = credId });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
            catch (Exception ex) { return Results.Json(new { error = "Passkey 注册解析失败：" + ex.Message }, statusCode: 400); }
        });
        app.MapGet("/api/passkey/auth-options", async (HttpRequest req) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            await using var conn = db.App();
            var ids = (await conn.Rows("SELECT credential_id FROM proj.passkey_credentials WHERE user_id=@u", ("u", c.UserId))).Select(r => Pg.S(r["credential_id"])).ToArray();
            if (ids.Length == 0) return Results.Json(new { error = "尚未登记 Passkey：请先在本机登记（系统指纹/面容）" }, statusCode: 400);
            var (key, ch) = WebAuthn.NewChallenge(c.UserId);
            return Results.Json(new { challengeKey = key, publicKey = new { challenge = ch, rpId = req.Host.Host, allowCredentials = ids.Select(i => new { type = "public-key", id = i }), userVerification = "required", timeout = 60000 } });
        });
        app.MapPost("/api/sign/localbio", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            try
            {
                var credId = body["credentialId"]?.GetValue<string>() ?? "";
                await using var conn = db.App();
                var cr = await conn.Rows("SELECT public_key FROM proj.passkey_credentials WHERE credential_id=@c AND user_id=@u", ("c", credId), ("u", c.UserId));
                if (cr.Count == 0) return Deny("Passkey 凭据不存在或非本人");
                var cd = WebAuthn.FromB64Url(body["clientDataJSON"]?.GetValue<string>() ?? "");
                var cdj = (JsonObject)System.Text.Json.Nodes.JsonNode.Parse(System.Text.Encoding.UTF8.GetString(cd))!;
                var ch = cdj["challenge"]?.GetValue<string>() ?? "";
                if (!WebAuthn.TakeChallenge(body["challengeKey"]?.GetValue<string>() ?? "", ch, c.UserId)) return Deny("challenge 失效或不符");
                var ok = WebAuthn.VerifyAssertion(WebAuthn.FromB64Url(body["authenticatorData"]?.GetValue<string>() ?? ""), cd,
                    WebAuthn.FromB64Url(body["signature"]?.GetValue<string>() ?? ""), Pg.S(cr[0]["public_key"]), ch, $"{req.Scheme}://{req.Host}", req.Host.Host);
                if (!ok) return Deny("本地生物验证断言验签未通过");
                var payload = (JsonObject)(body["payload"]?.DeepClone() ?? new JsonObject());
                payload["method"] = "LocalBio"; payload["bioVerified"] = true; payload["credentialId"] = credId; payload["role"] = c.Role;
                // 1.8.1 断言证据入链：三件套+challenge+公钥+rpId 随事件保存，验真可离线复验签
                payload["assertionAuthData"] = body["authenticatorData"]?.GetValue<string>() ?? "";
                payload["assertionClientData"] = body["clientDataJSON"]?.GetValue<string>() ?? "";
                payload["assertionSig"] = body["signature"]?.GetValue<string>() ?? "";
                payload["assertionChallenge"] = ch;
                payload["pubkeyB64"] = Pg.S(cr[0]["public_key"]);
                payload["rpId"] = req.Host.Host;
                if ((payload["signatureHash"]?.GetValue<string>() ?? "") == "")
                    payload["signatureHash"] = EquiLedger.Core.HashChain.Sha256($"{payload["assertionAuthData"]}|{payload["assertionClientData"]}|{payload["assertionSig"]}");
                var et = body["eventType"]?.GetValue<string>() ?? "SignatureRecorded";
                if (et is not ("SignatureRecorded" or "ResolutionVoted")) return Deny("eventType 仅支持 SignatureRecorded/ResolutionVoted");
                var draft = new EventStore.Draft(et, c.UserId, null,
                    (JsonArray)(body["evidence"]?.DeepClone() ?? new JsonArray()), payload);
                await Guard.Validate(conn, draft, c); var e = await store.Append(draft);
                return Results.Json(new { ok = true, signId = "SG" + e.EventId.ToString("N")[..10] + c.UserId });
            }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
            catch (Exception ex) { return Results.Json(new { error = "本地生物验证失败：" + ex.Message }, statusCode: 400); }
        });
        app.MapPost("/api/passkey/remove", async (HttpRequest req, JsonObject body) =>
        {
            var c = await Auth(req, db);
            if (c is null) return Deny("未登录");
            var draft = new EventStore.Draft("PasskeyRemoved", c.UserId, null, new JsonArray(),
                new JsonObject { ["credentialId"] = body["credentialId"]?.GetValue<string>() ?? "", ["userId"] = c.UserId });
            try { await using var conn = db.App(); await Guard.Validate(conn, draft, c); await store.Append(draft); return Results.Json(new { ok = true }); }
            catch (GuardException g) { return Results.Json(new { error = g.Message, kind = g.Kind }, statusCode: 403); }
        });
    }
}