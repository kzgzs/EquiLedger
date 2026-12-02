// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace EquiLedger.Api;

/// <summary>1.7.0 WebAuthn/Passkey 最小实现：仅服务端验签与公钥存储。
/// 生物识别（指纹/面容）全程留在设备本地安全区，系统只接收断言签名与公钥，绝不收集/保存原始生物特征模板。</summary>
public static class WebAuthn
{
    private static readonly ConcurrentDictionary<string, (string Challenge, DateTime Exp, string? User)> Challenges = new();

    public static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static byte[] FromB64Url(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    public static (string Key, string Challenge) NewChallenge(string? userId)
    {
        var ch = B64Url(RandomNumberGenerator.GetBytes(32));
        var key = Guid.NewGuid().ToString("N");
        Challenges[key] = (ch, DateTime.UtcNow.AddMinutes(5), userId);
        foreach (var kv in Challenges) if (kv.Value.Exp < DateTime.UtcNow) Challenges.TryRemove(kv.Key, out _);
        return (key, ch);
    }

    public static bool TakeChallenge(string key, string challenge, string? userId)
        => Challenges.TryRemove(key, out var v) && v.Exp >= DateTime.UtcNow && v.Challenge == challenge && (v.User == null || v.User == userId);

    private static JsonObject ClientData(byte[] clientDataJson, string type, string challenge, string origin)
    {
        var cd = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(clientDataJson))!;
        if (cd["type"]?.GetValue<string>() != type) throw new InvalidOperationException("clientData.type 不符");
        if (cd["challenge"]?.GetValue<string>() != challenge) throw new InvalidOperationException("challenge 不符（防重放）");
        if (cd["origin"]?.GetValue<string>() != origin) throw new InvalidOperationException("origin 不符");
        return cd;
    }

    /// <summary>解析注册 attestationObject（fmt=none/packed 均只取 authData 内公钥），返回 credentialId 与 P-256 公钥(x||y)。</summary>
    public static (string CredentialId, string PublicKey) ParseRegistration(byte[] attObj, byte[] clientDataJson, string challenge, string origin, string rpId)
    {
        ClientData(clientDataJson, "webauthn.create", challenge, origin);
        var pos = 0;
        var map = (Dictionary<object, object>)CborRead(attObj, ref pos);
        var authData = (byte[])map["authData"];
        if (!SHA256.HashData(Encoding.UTF8.GetBytes(rpId)).SequenceEqual(authData[..32])) throw new InvalidOperationException("rpIdHash 不符");
        if ((authData[32] & 0x40) == 0) throw new InvalidOperationException("缺少 attestedCredentialData");
        var idLen = (authData[54] << 8) | authData[55];
        var credId = authData[56..(56 + idLen)];
        var p = 56 + idLen;
        var cose = (Dictionary<object, object>)CborRead(authData, ref p);
        var x = (byte[])cose[-2L]; var y = (byte[])cose[-3L];
        if (x.Length != 32 || y.Length != 32) throw new InvalidOperationException("仅支持 P-256 公钥");
        return (B64Url(credId), Convert.ToBase64String(x.Concat(y).ToArray()));
    }

    /// <summary>验证断言：ES256(authData || SHA256(clientDataJSON))，公钥为注册时存储的 x||y。</summary>
    public static bool VerifyAssertion(byte[] authData, byte[] clientDataJson, byte[] sig, string publicKeyB64, string challenge, string origin, string rpId)
    {
        ClientData(clientDataJson, "webauthn.get", challenge, origin);
        if (!SHA256.HashData(Encoding.UTF8.GetBytes(rpId)).SequenceEqual(authData[..32])) return false;
        if ((authData[32] & 0x01) == 0) return false; // UP 用户在场
        var raw = Convert.FromBase64String(publicKeyB64);
        using var ec = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = raw[..32], Y = raw[32..] }
        });
        var msg = authData.Concat(SHA256.HashData(clientDataJson)).ToArray();
        return ec.VerifyData(msg, sig, HashAlgorithmName.SHA256);
    }

    // ---- 最小 CBOR 解码（仅覆盖 WebAuthn 所需 major type 0/1/2/3/4/5/7） ----
    private static object CborRead(byte[] b, ref int p)
    {
        var dec = new CborDecoder(b) { P = p };
        var v = dec.Read();
        p = dec.P;
        return v;
    }

    private sealed class CborDecoder(byte[] b)
    {
        public int P;
        private long Arg()
        {
            var ib = b[P - 1];
            int ai = ib & 31;
            if (ai < 24) return ai;
            if (ai == 24) return b[P++];
            if (ai == 25) { var v = (long)((b[P] << 8) | b[P + 1]); P += 2; return v; }
            if (ai == 26) { var v = (long)((b[P] << 24) | (b[P + 1] << 16) | (b[P + 2] << 8) | b[P + 3]); P += 4; return v; }
            if (ai == 27) { long v = 0; for (var i = 0; i < 8; i++) v = (v << 8) | b[P++]; return v; }
            throw new InvalidOperationException("CBOR 保留附加信息");
        }
        public object Read()
        {
            var ib = b[P++];
            int mt = ib >> 5;
            switch (mt)
            {
                case 0: return Arg();
                case 1: return -1L - Arg();
                case 2: { var n = (int)Arg(); var r = b[P..(P + n)]; P += n; return r; }
                case 3: { var n = (int)Arg(); var r = System.Text.Encoding.UTF8.GetString(b, P, n); P += n; return r; }
                case 4: { var n = (int)Arg(); var l = new List<object>(); for (var i = 0; i < n; i++) l.Add(Read()); return l; }
                case 5:
                    {
                        var n = (int)Arg(); var d = new Dictionary<object, object>();
                        for (var i = 0; i < n; i++) { var k = Read(); var v = Read(); d[k] = v; }
                        return d;
                    }
                case 7: return (ib & 31) switch { 20 => false, 21 => true, 22 => null!, _ => throw new InvalidOperationException("CBOR simple 不支持") };
                default: throw new InvalidOperationException("CBOR major type 不支持");
            }
        }
    }
}