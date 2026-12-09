// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;

namespace EquiLedger.Engine;

/// <summary>1.8.1 适配层 / 2.1.3 配置化正式接入：实名认证/签署/存证交给依法设立的第三方服务（e签宝/法大大/契约锁），
/// 本系统不自研 CA 与印章底层。环境变量 EQUI_ESIGN_PROVIDER + EQUI_ESIGN_API_BASE + EQUI_ESIGN_APP_ID + EQUI_ESIGN_APP_SECRET
/// 齐备即启用配置化 REST 调用路径；各接口路径可用 EQUI_ESIGN_PATH_TOKEN/REALNAME/SIGN/EVIDENCE 按所签开放平台版本文档覆盖。
/// 未配置时 ReliableESign 被 Guard 拒绝；/api/esign/test 提供真实连接自检（换取令牌）。</summary>
public interface IEsignProvider
{
    string Name { get; }
    Task<string> RealNameAsync(string subject, JsonObject materials);
    Task<string> SignAsync(string docRef, string docHash, string signer, JsonObject options);
    Task<string> EvidenceAsync(string signFlowId);
}

public static class SignProvider
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    public static string ConfiguredName => Environment.GetEnvironmentVariable("EQUI_ESIGN_PROVIDER") ?? "none";
    public static string ApiBase => (Environment.GetEnvironmentVariable("EQUI_ESIGN_API_BASE") ?? "").TrimEnd('/');
    public static string AppId => Environment.GetEnvironmentVariable("EQUI_ESIGN_APP_ID") ?? "";
    public static string AppSecret => Environment.GetEnvironmentVariable("EQUI_ESIGN_APP_SECRET") ?? "";
    public static bool Configured => ConfiguredName is "esignbao" or "fadada" or "qiyuesuo" && ApiBase != "" && AppId != "" && AppSecret != "";

    private static string Path(string key, string def)
    {
        var v = Environment.GetEnvironmentVariable("EQUI_ESIGN_PATH_" + key);
        return string.IsNullOrEmpty(v) ? def : v;
    }
    private static string TokenPath => ConfiguredName switch
    {
        "esignbao" => Path("TOKEN", "/v1/oauth2/access_token"),
        "fadada" => Path("TOKEN", "/oauth2/token"),
        _ => Path("TOKEN", "/v1/oauth/token")
    };
    private static string RealNamePath => ConfiguredName switch
    {
        "esignbao" => Path("REALNAME", "/v1/identity/realname"),
        "fadada" => Path("REALNAME", "/v2/identity/realname"),
        _ => Path("REALNAME", "/v1/identity/realname")
    };
    private static string SignPath => ConfiguredName switch
    {
        "esignbao" => Path("SIGN", "/v1/signFlow/create"),
        "fadada" => Path("SIGN", "/v2/sign-task/create"),
        _ => Path("SIGN", "/v1/sign-flow/create")
    };
    private static string EvidencePath => ConfiguredName switch
    {
        "esignbao" => Path("EVIDENCE", "/v1/signFlow/evidence"),
        "fadada" => Path("EVIDENCE", "/v2/sign-task/evidence"),
        _ => Path("EVIDENCE", "/v1/sign-flow/evidence")
    };

    public static IEsignProvider? Resolve() => Configured ? new RestProvider() : null;

    public static JsonObject Status() => new()
    {
        ["configured"] = Configured,
        ["provider"] = ConfiguredName,
        ["apiBase"] = ApiBase,
        ["providers"] = new JsonArray("esignbao", "fadada", "qiyuesuo"),
        ["paths"] = new JsonObject { ["token"] = TokenPath, ["realname"] = RealNamePath, ["sign"] = SignPath, ["evidence"] = EvidencePath },
        ["note"] = Configured
            ? "已配置第三方签章服务：实名/签署/存证走服务商 REST 接口（路径以所签开放平台版本文档为准，可用环境变量覆盖）；连接自检见 /api/esign/test。"
            : "未接入：配置 EQUI_ESIGN_PROVIDER/API_BASE/APP_ID/APP_SECRET 后启用正式调用路径；未接入时系统提供托管代签＋本人签署意愿证据（手写/Passkey/指印）＋哈希链存证，不构成司法存证或可靠电子签名。"
    };

    /// <summary>连接自检：向服务商换取访问令牌（真实 HTTP）。</summary>
    public static async Task<(bool ok, string message)> ProbeAsync()
    {
        if (!Configured) return (false, "未配置服务商环境变量");
        try
        {
            var t = await TokenAsync();
            return (true, "令牌换取成功：" + (t.Length > 8 ? t[..8] + "…" : t));
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    private static async Task<string> TokenAsync()
    {
        var body = new JsonObject { ["appId"] = AppId, ["secret"] = AppSecret };
        using var resp = await Http.PostAsync(ApiBase + TokenPath, new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json"));
        var txt = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"签章服务令牌接口 {(int)resp.StatusCode}：{txt[..Math.Min(200, txt.Length)]}");
        var j = JsonNode.Parse(txt);
        return j?["access_token"]?.GetValue<string>() ?? j?["token"]?.GetValue<string>() ?? throw new InvalidOperationException("令牌响应缺 access_token/token 字段");
    }

    private static async Task<JsonNode> CallAsync(string path, JsonObject body, bool get = false)
    {
        var token = await TokenAsync();
        using var req = new HttpRequestMessage(get ? HttpMethod.Get : HttpMethod.Post, ApiBase + path);
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        if (!get) req.Content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        using var resp = await Http.SendAsync(req);
        var txt = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"签章服务接口 {(int)resp.StatusCode}：{txt[..Math.Min(200, txt.Length)]}");
        return JsonNode.Parse(txt) ?? new JsonObject();
    }

    private sealed class RestProvider : IEsignProvider
    {
        public string Name => ConfiguredName;
        public async Task<string> RealNameAsync(string subject, JsonObject materials)
        {
            var j = await CallAsync(RealNamePath, new JsonObject { ["subject"] = subject, ["materials"] = materials });
            return j["subjectId"]?.GetValue<string>() ?? j["id"]?.GetValue<string>() ?? throw new InvalidOperationException("实名响应缺 subjectId/id");
        }
        public async Task<string> SignAsync(string docRef, string docHash, string signer, JsonObject options)
        {
            var j = await CallAsync(SignPath, new JsonObject { ["docRef"] = docRef, ["docHash"] = docHash, ["signer"] = signer, ["options"] = options });
            return j["signFlowId"]?.GetValue<string>() ?? j["flowId"]?.GetValue<string>() ?? j["id"]?.GetValue<string>() ?? throw new InvalidOperationException("签署响应缺 signFlowId/flowId/id");
        }
        public async Task<string> EvidenceAsync(string signFlowId)
        {
            var j = await CallAsync(EvidencePath + "?flowId=" + Uri.EscapeDataString(signFlowId), new JsonObject(), get: true);
            return j["evidenceId"]?.GetValue<string>() ?? j["id"]?.GetValue<string>() ?? j["url"]?.GetValue<string>() ?? throw new InvalidOperationException("存证响应缺 evidenceId/id/url");
        }
    }
}