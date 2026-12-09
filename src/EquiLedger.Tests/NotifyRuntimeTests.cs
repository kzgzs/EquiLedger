// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Net;
using System.Text.Json.Nodes;
using EquiLedger.Engine;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>2.2.1 三平台通知运行时实测：回环 HTTP 真实推送，校验企业微信/钉钉/飞书卡片形状与署名后缀、失败路径。</summary>
public class NotifyRuntimeTests
{
    [Fact]
    public async Task 三平台卡片_真实HTTP回环实测()
    {
        var listener = new HttpListener();
        var port = 18000 + Random.Shared.Next(2000);
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var received = new List<(string path, JsonObject body)>();
        var pump = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync(); } catch { break; }
                using var rd = new StreamReader(ctx.Request.InputStream);
                var txt = await rd.ReadToEndAsync();
                received.Add((ctx.Request.Url!.AbsolutePath, JsonNode.Parse(txt)!.AsObject()));
                ctx.Response.StatusCode = 200;
                var buf = System.Text.Encoding.UTF8.GetBytes("{\"errcode\":0}");
                await ctx.Response.OutputStream.WriteAsync(buf);
                ctx.Response.Close();
            }
        });
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var baseUrl = $"http://127.0.0.1:{port}";
        Assert.True(await NotifyPolicy.SendAsync(http, baseUrl + "/qyapi.weixin.qq.com/cgi-bin/webhook/send?key=k", "企微测试"));
        Assert.True(await NotifyPolicy.SendAsync(http, baseUrl + "/oapi.dingtalk.com/robot/send?access_token=t", "钉钉测试"));
        Assert.True(await NotifyPolicy.SendAsync(http, baseUrl + "/open.feishu.cn/open-apis/bot/v2/hook/h", "飞书测试"));
        Assert.False(await NotifyPolicy.SendAsync(http, "http://127.0.0.1:1/unreachable", "x"));
        listener.Stop();
        await pump;
        Assert.Equal(3, received.Count);
        Assert.Equal("text", received[0].body["msgtype"]!.GetValue<string>());
        Assert.Contains("企微测试", received[0].body["text"]!["content"]!.GetValue<string>());
        Assert.Contains("——", received[0].body["text"]!["content"]!.GetValue<string>());
        Assert.Equal("text", received[1].body["msgtype"]!.GetValue<string>());
        Assert.Contains("钉钉测试", received[1].body["text"]!["content"]!.GetValue<string>());
        Assert.Equal("text", received[2].body["msg_type"]!.GetValue<string>());
        Assert.Contains("飞书测试", received[2].body["content"]!["text"]!.GetValue<string>());
    }
}