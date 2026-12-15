// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace EquiLedger.Engine;

/// <summary>
/// 发票服务商适配器（2.3.1，与 SignProvider/OcrProvider 同模式）：
/// 配置 EQUI_INVOICE_API_URL + EQUI_INVOICE_API_KEY 后走服务商 REST（乐企/百望/诺诺等税务数字账户通道）；
/// 未配置时为登记模式——操作员在电子发票服务平台开具/查验后，将号码与结果登记入链（全程可验真）。
/// 诚实边界：本系统不代替税务机关开票，不开具无真实业务的发票。
/// </summary>
public static class InvoiceProvider
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static bool Configured => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EQUI_INVOICE_API_URL"));

    /// <summary>开具：返回服务商发票号码；未配置返回 null（登记模式由操作员录入号码）。</summary>
    public static async Task<string?> Issue(JsonObject request)
    {
        var url = Environment.GetEnvironmentVariable("EQUI_INVOICE_API_URL");
        if (string.IsNullOrEmpty(url)) return null;
        var key = Environment.GetEnvironmentVariable("EQUI_INVOICE_API_KEY") ?? "";
        using var msg = new HttpRequestMessage(HttpMethod.Post, url.TrimEnd('/') + "/issue");
        msg.Headers.TryAddWithoutValidation("X-Api-Key", key);
        msg.Content = JsonContent.Create(request);
        using var resp = await Http.SendAsync(msg);
        resp.EnsureSuccessStatusCode();
        var j = await resp.Content.ReadFromJsonAsync<JsonObject>();
        return j?["invoiceNo"]?.GetValue<string>();
    }

    /// <summary>查验：返回 (status, ref)；未配置返回 null（登记模式）。</summary>
    public static async Task<(string status, string reference)?> Verify(string invoiceNo, string invoiceCode, DateOnly issuedOn, decimal total)
    {
        var url = Environment.GetEnvironmentVariable("EQUI_INVOICE_API_URL");
        if (string.IsNullOrEmpty(url)) return null;
        var key = Environment.GetEnvironmentVariable("EQUI_INVOICE_API_KEY") ?? "";
        using var msg = new HttpRequestMessage(HttpMethod.Post, url.TrimEnd('/') + "/verify");
        msg.Headers.TryAddWithoutValidation("X-Api-Key", key);
        msg.Content = JsonContent.Create(new JsonObject
        { ["invoiceNo"] = invoiceNo, ["invoiceCode"] = invoiceCode, ["issuedOn"] = issuedOn.ToString("yyyy-MM-dd"), ["total"] = total });
        using var resp = await Http.SendAsync(msg);
        resp.EnsureSuccessStatusCode();
        var j = await resp.Content.ReadFromJsonAsync<JsonObject>();
        return (j?["status"]?.GetValue<string>() ?? "Failed", j?["reference"]?.GetValue<string>() ?? "");
    }
}