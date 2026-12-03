// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;

namespace EquiLedger.Engine;

/// <summary>1.8.1 外部电子签章适配层（预留）：实名认证/签署/存证交给依法设立的第三方服务（e签宝/法大大/契约锁），
/// 本系统不自研 CA 与印章底层。EQUI_ESIGN_PROVIDER=esignbao|fadada|qiyuesuo 启用对应适配器；未配置时 ReliableESign 被 Guard 拒绝。</summary>
public interface IEsignProvider
{
    string Name { get; }
    Task<string> RealNameAsync(string subject, JsonObject materials);
    Task<string> SignAsync(string docRef, string docHash, string signer, JsonObject options);
    Task<string> EvidenceAsync(string signFlowId);
}

public static class SignProvider
{
    public static string ConfiguredName => Environment.GetEnvironmentVariable("EQUI_ESIGN_PROVIDER") ?? "none";
    public static bool Configured => ConfiguredName is "esignbao" or "fadada" or "qiyuesuo";
    public static IEsignProvider? Resolve() => ConfiguredName switch
    {
        "esignbao" => new EsignBao(),
        "fadada" => new FaDaDa(),
        "qiyuesuo" => new QiYueSuo(),
        _ => null
    };
    public static JsonObject Status() => new()
    {
        ["configured"] = Configured,
        ["provider"] = ConfiguredName,
        ["providers"] = new JsonArray("esignbao", "fadada", "qiyuesuo"),
        ["note"] = "适配层预留：实名认证/可靠电子签名/司法存证由第三方服务完成；未接入时系统提供托管代签＋本人签署意愿证据（手写/Passkey/指印）＋哈希链存证，不构成司法存证或可靠电子签名。"
    };

    private sealed class EsignBao : IEsignProvider
    {
        public string Name => "esignbao";
        public Task<string> RealNameAsync(string subject, JsonObject materials) => throw new NotSupportedException("e签宝适配器预留未接入：按官方开放平台 API 实现实名/签署/存证并配置密钥后启用");
        public Task<string> SignAsync(string docRef, string docHash, string signer, JsonObject options) => throw new NotSupportedException("e签宝适配器预留未接入");
        public Task<string> EvidenceAsync(string signFlowId) => throw new NotSupportedException("e签宝适配器预留未接入");
    }
    private sealed class FaDaDa : IEsignProvider
    {
        public string Name => "fadada";
        public Task<string> RealNameAsync(string subject, JsonObject materials) => throw new NotSupportedException("法大大适配器预留未接入：按官方开放平台 API 实现实名/签署/存证并配置密钥后启用");
        public Task<string> SignAsync(string docRef, string docHash, string signer, JsonObject options) => throw new NotSupportedException("法大大适配器预留未接入");
        public Task<string> EvidenceAsync(string signFlowId) => throw new NotSupportedException("法大大适配器预留未接入");
    }
    private sealed class QiYueSuo : IEsignProvider
    {
        public string Name => "qiyuesuo";
        public Task<string> RealNameAsync(string subject, JsonObject materials) => throw new NotSupportedException("契约锁适配器预留未接入：按官方开放平台 API 实现实名/签署/存证并配置密钥后启用");
        public Task<string> SignAsync(string docRef, string docHash, string signer, JsonObject options) => throw new NotSupportedException("契约锁适配器预留未接入");
        public Task<string> EvidenceAsync(string signFlowId) => throw new NotSupportedException("契约锁适配器预留未接入");
    }
}