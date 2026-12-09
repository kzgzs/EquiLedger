// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Net;
using System.Text.Json.Nodes;
using EquiLedger.Api;
using EquiLedger.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>2.2.2 集团递归看穿：顶层→控股→子公司三层链只读贯通；depth 上限防环；无效/向上凭证拒绝；吊销立即失效。</summary>
public class GroupRecursionTests : IAsyncLifetime
{
    private readonly Fixture _top = new();
    private readonly Fixture _mid = new();
    public async Task InitializeAsync() { await _top.InitializeAsync(); await _mid.InitializeAsync(); }
    public async Task DisposeAsync() { await _top.DisposeAsync(); await _mid.DisposeAsync(); }

    [Fact]
    public async Task 三层链_顶层只读看穿_向上与无效凭证拒绝()
    {
        await _top.Found(); await _mid.Found();
        var portL = 21100 + Random.Shared.Next(400);
        var portM = 21600 + Random.Shared.Next(400);
        var leafUrl = $"http://127.0.0.1:{portL}";
        var midUrl = $"http://127.0.0.1:{portM}";
        // 孙公司C：回环 mock 实例（标准快照形状）
        var leaf = new HttpListener();
        leaf.Prefixes.Add(leafUrl + "/");
        leaf.Start();
        var leafPump = Task.Run(async () =>
        {
            while (leaf.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await leaf.GetContextAsync(); } catch { break; }
                var buf = System.Text.Encoding.UTF8.GetBytes("{\"company\":{\"name\":\"孙公司C\",\"registeredCapital\":100},\"period\":\"2026-12\",\"totalAssets\":100,\"totalLiabilities\":40,\"totalEquity\":60,\"netProfit\":5,\"balanced\":true,\"employeeCount\":3,\"openTodos\":0,\"eventCount\":9,\"shareholders\":[],\"recentEvents\":[]}");
                ctx.Response.StatusCode = 200; ctx.Response.ContentType = "application/json";
                await ctx.Response.OutputStream.WriteAsync(buf); ctx.Response.Close();
            }
        });
        // 控股B：真实 API 实例（独立库），登记孙公司C＋自环（验 depth 上限防环）
        await using (var c = _mid.Db.App())
        {
            await c.Exec("INSERT INTO proj.group_grants(token,parent_name,expires_at) VALUES('MT','顶层A',NULL)");
            await c.Exec("INSERT INTO proj.group_children(name,base_url,token,kind,http_method,req_body,auth_headers,map) VALUES('孙公司C',@u,'LT','equi','GET','','{}'::jsonb,'{}'::jsonb)", ("u", leafUrl));
            await c.Exec("INSERT INTO proj.group_children(name,base_url,token,kind,http_method,req_body,auth_headers,map) VALUES('自环防环',@u,'MT','equi','GET','','{}'::jsonb,'{}'::jsonb)", ("u", midUrl));
        }
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls(midUrl);
        builder.Logging.ClearProviders();
        var app = builder.Build();
        Endpoints.Map(app, _mid.Db, _mid.Store, _mid.Verifier);
        await app.StartAsync();
        await using (var c = _top.Db.App())
            await c.Exec("INSERT INTO proj.group_children(name,base_url,token,kind,http_method,req_body,auth_headers,map) VALUES('控股B',@u,'MT','equi','GET','','{}'::jsonb,'{}'::jsonb)", ("u", midUrl));
        var midName = (await _mid.Rows("SELECT name FROM proj.company WHERE id=1"))[0]["name"]!.ToString();
        // 顶层 depth=2：看穿控股B＋孙公司C；自环在 depth 耗尽处终止
        var snap = await Endpoints.GroupSnapshot(_top.Db, 2);
        var kids = snap["childrenSummary"]!.AsArray();
        Assert.Single(kids);
        Assert.True(kids[0]!["ok"]!.GetValue<bool>());
        var midSnap = kids[0]!["snapshot"]!;
        Assert.Equal(midName, midSnap["company"]!["name"]!.GetValue<string>());
        var midKids = midSnap["childrenSummary"]!.AsArray();
        Assert.Equal(2, midKids.Count);
        var leafEntry = midKids.First(x => x!["name"]!.GetValue<string>() == "孙公司C")!;
        Assert.Equal("孙公司C", leafEntry["snapshot"]!["company"]!["name"]!.GetValue<string>());
        var selfEntry = midKids.First(x => x!["name"]!.GetValue<string>() == "自环防环")!;
        Assert.True(selfEntry["ok"]!.GetValue<bool>());
        Assert.Null(selfEntry["snapshot"]!["childrenSummary"]); // depth 耗尽不再下钻
        // depth=0 保持旧形状（不带 childrenSummary）
        var s0 = await Endpoints.GroupSnapshot(_top.Db, 0);
        Assert.Null(s0["childrenSummary"]);
        // 向上/无效凭证：控股实例只认自己签发的 MT，其余一律 403
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var bad = await http.GetAsync(midUrl + "/api/group/snapshot?token=UP-ATTEMPT&depth=1");
        Assert.Equal(HttpStatusCode.Forbidden, bad.StatusCode);
        var good = await http.GetAsync(midUrl + "/api/group/snapshot?token=MT&depth=1");
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
        // 吊销立即失效：顶层再拉控股B 应为拒绝卡片
        await using (var c = _mid.Db.App())
            await c.Exec("UPDATE proj.group_grants SET enabled=FALSE WHERE token='MT'");
        var snap2 = await Endpoints.GroupSnapshot(_top.Db, 2);
        Assert.False(snap2["childrenSummary"]!.AsArray()[0]!["ok"]!.GetValue<bool>());
        await app.StopAsync();
        leaf.Stop();
        await leafPump;
        Assert.True((await _top.Verifier.Verify()).Ok);
        Assert.True((await _mid.Verifier.Verify()).Ok);
    }
}