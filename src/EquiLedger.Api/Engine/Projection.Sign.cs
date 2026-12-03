// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Governance;
using EquiLedger.Storage;

namespace EquiLedger.Engine;

/// <summary>1.7.0 统一签署体系：手写签名/数字指印/纸面手印/本地生物验证/可靠电子签名(服务预留)/公司电子盖章(印章流程)/多人联合签署。
/// 印章登记→决议启用→使用审批决议→盖章留痕；撤销/停用留痕；Passkey 仅存公钥，绝不收集原始生物特征。</summary>
public static partial class Projection
{
    internal static string SealKindCn(string k) => k switch
    {
        "Legal" => "公司法定名称章", "Contract" => "合同专用章", "Finance" => "财务专用章",
        "Business" => "其他业务印章", "Personal" => "个人名章", _ => k
    };
    internal static string SignMethodCn(string m) => m switch
    {
        "InternalConfirm" => "普通内部确认", "Handwrite" => "手机手写签名", "PrintImage" => "数字指印",
        "PaperPrint" => "真实纸面手印", "LocalBio" => "手机本地生物验证(Passkey)", "ReliableESign" => "正式电子签名(认证服务)",
        "CompanySeal" => "公司电子盖章", _ => m
    };

    private static async Task SealRegistered(ApplyCtx c)
    {
        var sid = "SL" + c.Evt.EventId.ToString("N")[..10];
        var rno = "RES-SEAL-" + c.Evt.EventId.ToString("N")[..10];
        var vf = c.Ps("certValidFrom"); var vt = c.Ps("certValidTo");
        await c.ExecJ(@"INSERT INTO proj.seals(seal_id,name,kind,image_hash,cert_issuer,cert_serial,cert_valid_from,cert_valid_to,cert_hash,scope,restrictions,authorized_users,status,resolution_no,created_at,source_event_id)
            VALUES(@s,@n,@k,@ih,@ci,@cs,@vf,@vt,@ch,@sc,@re,@au,'Pending',@r,@at,@e) ON CONFLICT (seal_id) DO NOTHING",
            new[] { ("au", c.P["authorizedUsers"] ?? new JsonArray()) },
            ("s", sid), ("n", c.Ps("name")), ("k", c.Ps("kind")), ("ih", c.Ps("imageHash")),
            ("ci", c.Ps("certIssuer")), ("cs", c.Ps("certSerial")),
            ("vf", (object)(string.IsNullOrEmpty(vf) ? DBNull.Value : DateOnly.Parse(vf))),
            ("vt", (object)(string.IsNullOrEmpty(vt) ? DBNull.Value : DateOnly.Parse(vt))),
            ("ch", c.Ps("certHash")), ("sc", c.Ps("scope")), ("re", c.Ps("restrictions")),
            ("r", rno), ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        await c.ExecJ(@"INSERT INTO proj.resolutions(resolution_no,title,kind,params,votes,passed,evidence,created_at,body,source_event_id)
            VALUES(@no,@t,'Seal',@p,'[]',FALSE,@ev,@at,'Shareholders',@e)",
            new[] { ("p", new JsonObject { ["sealId"] = sid, ["name"] = c.Ps("name"), ["kind"] = c.Ps("kind") }), ("ev", c.Evt.Evidence) },
            ("no", rno), ("t", $"电子印章登记启用：{c.Ps("name")}（{SealKindCn(c.Ps("kind"))}）"), ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        await c.Todo("Resolution", $"印章登记议案公示与表决：{c.Ps("name")}", new JsonObject { ["resolutionNo"] = rno });
        c.Impact($"印章 {sid}（{SealKindCn(c.Ps("kind"))}）登记申请入链，议案 {rno} 进入线上表决；通过前不得盖章使用。印模仅为留痕图像，合规电子印章须具证书与备案");
    }

    private static async Task SealActivated(ApplyCtx c)
    {
        var sid = c.Ps("sealId");
        await c.Exec("UPDATE proj.seals SET status='Active' WHERE seal_id=@s", ("s", sid));
        await c.Exec("UPDATE proj.resolutions SET consumed=TRUE WHERE resolution_no=@r", ("r", c.Evt.ResolutionNo ?? ""));
        c.Impact($"印章 {sid} 经线上决议通过启用：授权人员可在批准范围内申请使用审批后盖章");
    }

    private static async Task SealSuspended(ApplyCtx c)
    {
        var sid = c.Ps("sealId");
        await c.Exec("UPDATE proj.seals SET status='Suspended', suspended_at=@at WHERE seal_id=@s", ("at", c.Evt.OccurredAt.UtcDateTime), ("s", sid));
        c.Impact($"印章 {sid} 停用留痕（{c.Ps("reason")}）：停用期间禁止盖章；恢复须重新决议启用");
    }

    private static async Task SealRevoked(ApplyCtx c)
    {
        var sid = c.Ps("sealId");
        await c.Exec("UPDATE proj.seals SET status='Revoked', revoked_at=@at, revoke_reason=@re WHERE seal_id=@s",
            ("at", c.Evt.OccurredAt.UtcDateTime), ("re", c.Ps("reason")), ("s", sid));
        await c.Exec("UPDATE proj.resolutions SET consumed=TRUE WHERE resolution_no=@r", ("r", c.Evt.ResolutionNo ?? ""));
        c.Impact($"印章 {sid} 撤销留痕（{c.Ps("reason")}）：证书失效登记，历史盖章记录永久保留可查验");
    }

    private static async Task SealStamped(ApplyCtx c)
    {
        var sid = c.Ps("sealId");
        var sr = (await c.Rows("SELECT * FROM proj.seals WHERE seal_id=@s", ("s", sid)))[0];
        var uid = "SU" + c.Evt.EventId.ToString("N")[..10];
        await c.Exec(@"INSERT INTO proj.seal_usages(usage_id,seal_id,doc_ref,doc_hash,doc_version,purpose,user_id,approval_resolution_no,seal_image_hash,cert_serial,created_at,source_event_id)
            VALUES(@u,@s,@d,@h,@v,@p,@usr,@r,@ih,@cs,@at,@e)",
            ("u", uid), ("s", sid), ("d", c.Ps("docRef")), ("h", c.Ps("docHash")), ("v", c.Ps("docVersion")),
            ("p", c.Ps("purpose")), ("usr", c.Evt.ActorId), ("r", c.Evt.ResolutionNo ?? ""),
            ("ih", Pg.S(sr["image_hash"])), ("cs", Pg.S(sr["cert_serial"])), ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        await c.Exec(@"INSERT INTO proj.sign_records(sign_id,user_id,role_at_sign,doc_type,doc_ref,doc_version,doc_hash,method,opinion,signature_hash,cert_ref,consent,route,created_at,source_event_id)
            VALUES(@s,@u,@r,'SealUsage',@d,@v,@h,'CompanySeal','Approve',@ih,@cs,FALSE,'Formal',@at,@e) ON CONFLICT (sign_id) DO NOTHING",
            ("s", "SG" + c.Evt.EventId.ToString("N")[..10] + c.Evt.ActorId), ("u", c.Evt.ActorId),
            ("r", (object?)c.P["role"]?.GetValue<string>() ?? DBNull.Value), ("d", c.Ps("docRef")), ("v", c.Ps("docVersion")),
            ("h", c.Ps("docHash")), ("ih", Pg.S(sr["image_hash"])), ("cs", Pg.S(sr["cert_serial"])),
            ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        await LockSignedDoc(c, "Formal");
        c.Impact($"电子盖章留痕 {uid}：印章 {sid} 盖于 {c.Ps("docRef")}（文件哈希 {c.Ps("docHash")[..Math.Min(12, c.Ps("docHash").Length)]}…），凭使用审批决议 {c.Evt.ResolutionNo}；盖章记录与证书序列号关联可查验");
    }

    private static async Task SignatureRecorded(ApplyCtx c)
    {
        var m = c.Ps("method");
        var dt = c.Ps("docType");
        var route = c.Ps("route") != "" ? c.Ps("route") : (dt is "Resolution" or "SealUsage" ? "Formal" : "Internal");
        await c.Exec(@"INSERT INTO proj.sign_records(sign_id,user_id,role_at_sign,doc_type,doc_ref,doc_version,doc_hash,method,opinion,signature_hash,cert_ref,consent,credential_id,route,assertion_authdata,assertion_clientdata,assertion_sig,assertion_challenge,pubkey_b64,rp_id,created_at,source_event_id)
            VALUES(@s,@u,@r,@dt,@d,@v,@h,@m,@o,@sh,@cr,@co,@ci,@ro,@aa,@ac,@as,@ach,@pk,@rp,@at,@e) ON CONFLICT (sign_id) DO NOTHING",
            ("s", "SG" + c.Evt.EventId.ToString("N")[..10] + c.Evt.ActorId), ("u", c.Evt.ActorId),
            ("r", (object?)c.P["role"]?.GetValue<string>() ?? DBNull.Value), ("dt", dt),
            ("d", c.Ps("docRef")), ("v", c.Ps("docVersion")), ("h", c.Ps("docHash")), ("m", m),
            ("o", c.Ps("opinion")), ("sh", c.Ps("signatureHash")), ("cr", c.Ps("certRef")),
            ("co", c.Pb("consent")), ("ci", (object?)c.P["credentialId"]?.GetValue<string>() ?? DBNull.Value),
            ("aa", c.Ps("assertionAuthData")), ("ac", c.Ps("assertionClientData")), ("as", c.Ps("assertionSig")),
            ("ach", c.Ps("assertionChallenge")), ("pk", c.Ps("pubkeyB64")), ("rp", c.Ps("rpId")),
            ("ro", route), ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        await LockSignedDoc(c, route);
        c.Impact($"签署留痕：{c.Evt.ActorId} 以{SignMethodCn(m)}签署 {dt} {c.Ps("docRef")}（版本 {c.Ps("docVersion")}·路线 {(route == "Formal" ? "正式法律文件" : "内部确认")}）；签名/文件哈希入链，签署身份与时间关联");
    }

    /// <summary>正式路线：签署后文件锁定+版本留存；多人依次/同时签署须同一文件哈希。</summary>
    internal static async Task LockSignedDoc(ApplyCtx c, string route)
    {
        if (route != "Formal") return;
        var dr = c.Ps("docRef"); var dv = c.Ps("docVersion"); var dh = c.Ps("docHash");
        if (dr == "" || dv == "" || dh == "") return;
        await c.Exec(@"INSERT INTO proj.signed_docs(doc_ref,doc_version,doc_hash,route,locked,locked_at,created_at,source_event_id)
            VALUES(@d,@v,@h,'Formal',TRUE,@at,@at,@e) ON CONFLICT (doc_ref,doc_version) DO NOTHING",
            ("d", dr), ("v", dv), ("h", dh), ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
    }

    private static async Task PasskeyRegistered(ApplyCtx c)
    {
        await c.Exec(@"INSERT INTO proj.passkey_credentials(credential_id,user_id,public_key,sign_count,created_at,source_event_id)
            VALUES(@c,@u,@p,0,@at,@e) ON CONFLICT (credential_id) DO NOTHING",
            ("c", c.Ps("credentialId")), ("u", c.Evt.ActorId), ("p", c.Ps("publicKey")),
            ("at", c.Evt.OccurredAt.UtcDateTime), ("e", c.Evt.EventId));
        c.Impact($"Passkey 凭据登记：{c.Evt.ActorId}（仅存公钥，设备本地生物识别完成本人验证；系统不收集/不保存原始指纹或生物模板）");
    }

    private static async Task PasskeyRemoved(ApplyCtx c)
    {
        await c.Exec("DELETE FROM proj.passkey_credentials WHERE credential_id=@c AND user_id=@u", ("c", c.Ps("credentialId")), ("u", c.Evt.ActorId));
        c.Impact($"Passkey 凭据移除：{c.Evt.ActorId} / {c.Ps("credentialId")}");
    }
}