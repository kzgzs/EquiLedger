// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using System.Text.Json.Nodes;
using Xunit;

namespace EquiLedger.Tests;

/// <summary>1.9.1 用户裁定：员工/部门主管无账号无登录入口；角色授予须董事/股东线上决议＋操作员执行。</summary>
public class RolePolicyTests : IAsyncLifetime
{
    private readonly Fixture _f = new();
    public Task InitializeAsync() => _f.InitializeAsync();
    public Task DisposeAsync() => _f.DisposeAsync();

    [Fact]
    public async Task AccountAdded_EmployeeRole_Forbidden()
    {
        await _f.Found();
        var ex = await _f.SubmitFails("AccountAdded", "op", "RES-X", new JsonObject
        {
            ["username"] = "emp1", ["displayName"] = "员工一", ["role"] = "Employee",
            ["realName"] = "员工一", ["idNumber"] = "110101199001011234"
        });
        Assert.Equal("RoleForbidden", ex.Kind);
    }

    [Fact]
    public async Task AccountRoleGranted_RequiresResolution_ThenUpdatesRole()
    {
        await _f.Found();
        var payload = new JsonObject { ["userId"] = "bob", ["role"] = "Director", ["basis"] = "公司邀请" };
        var ex = await _f.SubmitFails("AccountRoleGranted", "op", null, payload);
        Assert.Equal("NoResolution", ex.Kind);
        await _f.RecordResolution("RES-R1", "HR");
        await _f.Submit("AccountRoleGranted", "op", "RES-R1", payload);
        Assert.Equal("Director", (string)(await _f.Rows("SELECT role FROM proj.accounts WHERE user_id='bob'"))[0]["role"]!);
        // 一次决议一次执行
        var ex2 = await _f.SubmitFails("AccountRoleGranted", "op", "RES-R1", payload);
        Assert.Equal("NoResolution", ex2.Kind);
        Assert.True((await _f.Verifier.Verify()).Ok);
    }
}