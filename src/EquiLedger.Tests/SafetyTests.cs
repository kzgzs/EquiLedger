// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using EquiLedger.Storage;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>1.8.0 生产安全专项：验真隔离（正式表只读）、设备密钥 CSPRNG 运营态、扫码 DB 原子消费。</summary>
public class SafetyTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    private Task Dev(string id) => _f.Submit("DeviceRegistered", "op", null, new JsonObject
    { ["deviceId"] = id, ["name"] = "扫码枪" + id, ["adapter"] = "usb", ["department"] = "生产部" }, Fixture.Ev("设备登记"));

    [Fact]
    public async Task DeviceSecret_Csprng_Operational_SurvivesVerify()
    {
        await _f.Found();
        await Dev("D1"); await Dev("D2");
        var s1 = (string)(await _f.Rows("SELECT secret FROM proj.device_secrets WHERE device_id='D1'"))[0]["secret"]!;
        var s2 = (string)(await _f.Rows("SELECT secret FROM proj.device_secrets WHERE device_id='D2'"))[0]["secret"]!;
        Assert.Matches("^[0-9a-f]{64}$", s1);
        Assert.NotEqual(s1, s2);
        Assert.NotEqual(EquiLedger.Core.HashChain.Sha256($"D1|{s1}|device-secret")[..32], s1);
        Assert.Equal("", (string)(await _f.Rows("SELECT secret FROM proj.devices WHERE device_id='D1'"))[0]["secret"]!);
        var rep = await _f.Verifier.Verify();
        Assert.True(rep.Ok, string.Join(";", rep.ChainErrors) + " " + string.Join(";", rep.Diffs.Select(d => $"{d.Table}:{d.Missing}/{d.Extra}")));
        Assert.Equal(2m, await _f.ScalarD("SELECT COUNT(*) FROM proj.device_secrets"));
    }

    [Fact]
    public async Task ScanAccepted_AtomicClaim_DuplicateRejected()
    {
        await _f.Found();
        await Dev("D1");
        await _f.Submit("ScanPacketCreated", "op", null, new JsonObject
        { ["packetId"] = "PK1", ["kind"] = "ProductionPack", ["refId"] = "O1", ["payload"] = new JsonObject { ["employeeId"] = "e1", ["process"] = "组装", ["completedQty"] = 5, ["orderNo"] = "O1" } }, Fixture.Ev("贴码依据"));
        var payload = new JsonObject { ["packetId"] = "PK1", ["deviceId"] = "D1" };
        await _f.Submit("ScanAccepted", "op", null, payload, Fixture.Ev("扫码"));
        var ex = await _f.SubmitFails("ScanAccepted", "op", null, payload, Fixture.Ev("扫码"));
        Assert.Equal("DuplicateScan", ex.Kind);
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.piece_records WHERE packet_id='PK1'"));
        Assert.True((await _f.Verifier.Verify()).Ok);
    }

    [Fact]
    public async Task Verify_Isolated_ProdTablesAndSessionsUntouched()
    {
        await _f.Found();
        await using (var c = _f.Db.Owner())
            await c.Exec("INSERT INTO proj.sessions(token,user_id,created_at,last_seen) VALUES('safety1','op',now(),now())");
        var parties = await _f.ScalarD("SELECT COUNT(*) FROM proj.parties");
        var ledger = await _f.ScalarD("SELECT COUNT(*) FROM proj.ledger");
        var rep = await _f.Verifier.Verify();
        Assert.True(rep.Ok, string.Join(";", rep.ChainErrors) + " " + string.Join(";", rep.Diffs.Select(d => $"{d.Table}:{d.Missing}/{d.Extra}")));
        Assert.Equal(parties, await _f.ScalarD("SELECT COUNT(*) FROM proj.parties"));
        Assert.Equal(ledger, await _f.ScalarD("SELECT COUNT(*) FROM proj.ledger"));
        Assert.Equal(1m, await _f.ScalarD("SELECT COUNT(*) FROM proj.sessions WHERE token='safety1'"));
    }
}