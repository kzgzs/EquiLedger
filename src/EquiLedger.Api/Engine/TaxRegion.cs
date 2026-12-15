// 玄铁栈道 EquiLedger · 企业智能计算治理系统
// 版权所有 (c) 2026 XTZDDJ · 微信 XTZDDJ · QQ 248197309/68822685 · admin@djkz.top
// 商业授权条件：保留本署名。移除/篡改署名即授权终止并构成侵权。
using EquiLedger.Storage;

namespace EquiLedger.Engine;

/// <summary>
/// 全国地区税率库（2.3.0）：按营业执照地区自动匹配当地附加税费与费种参数。
/// 城建税按纳税人所在地三档（市区7%/县城·镇5%/其他1%，城建税法第四条全国统一）；
/// 教育费附加3%、地方教育附加2%全国统一；六税两费各省均按50%顶格减征（2023年第12号，至2027底）；
/// 残保金安排比例默认1.5%（省级政府可上调，经政策管道 kind=Region 决议更新）、≤30人免征至2027底（财政部公告2023年第8号）。
/// 确定性参考数据：启动与验真重建后均注入，参与逐表比对；政策管道更新走 TaxPolicyFetched→决议→TaxPolicyActivated。
/// </summary>
public static class TaxRegionSeed
{
    public const string DefaultPolicyRef = "城市维护建设税法第四条；征收教育费附加的暂行规定；国发〔2011〕22号；财政部 税务总局公告2023年第12号；财政部公告2023年第8号";

    // 31 省级行政区（省会/首府用于登记参考；城建税档位由纳税人实际所在地 Urban/CountyTown/Other 决定）
    private static readonly (string province, string capital)[] Provinces =
    {
        ("北京市", "北京"), ("天津市", "天津"), ("河北省", "石家庄"), ("山西省", "太原"), ("内蒙古自治区", "呼和浩特"),
        ("辽宁省", "沈阳"), ("吉林省", "长春"), ("黑龙江省", "哈尔滨"), ("上海市", "上海"), ("江苏省", "南京"),
        ("浙江省", "杭州"), ("安徽省", "合肥"), ("福建省", "福州"), ("江西省", "南昌"), ("山东省", "济南"),
        ("河南省", "郑州"), ("湖北省", "武汉"), ("湖南省", "长沙"), ("广东省", "广州"), ("广西壮族自治区", "南宁"),
        ("海南省", "海口"), ("重庆市", "重庆"), ("四川省", "成都"), ("贵州省", "贵阳"), ("云南省", "昆明"),
        ("西藏自治区", "拉萨"), ("陕西省", "西安"), ("甘肃省", "兰州"), ("青海省", "西宁"), ("宁夏回族自治区", "银川"),
        ("新疆维吾尔自治区", "乌鲁木齐")
    };

    public static async Task EnsureAsync(Db db)
    {
        await using var conn = db.App();
        foreach (var (p, cap) in Provinces)
            await conn.Exec(@"INSERT INTO proj.tax_region_rates(region_code,capital_city,policy_ref,origin)
                VALUES(@r,@c,@p,'Seed') ON CONFLICT (region_code) DO NOTHING",
                ("r", p), ("c", cap), ("p", DefaultPolicyRef));
    }

    /// <summary>城建税地区档位（纯函数，确定性）。</summary>
    public static decimal ZoneRate(string zone) => zone switch
    {
        "CountyTown" => 0.05m,
        "Other" => 0.01m,
        _ => 0.07m
    };

    public static string ZoneName(string zone) => zone switch
    {
        "CountyTown" => "县城、镇",
        "Other" => "其他地区",
        _ => "市区"
    };
}