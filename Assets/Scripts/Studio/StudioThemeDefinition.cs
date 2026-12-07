using UnityEngine;

namespace ShotField.Studio
{
    /// <summary>
    /// 可替换工作室主题的定义（2026-12-06 空间艺术指导专项）。
    ///
    /// 主题只描述「用户所在的工作室」这一层：墙、地、窗、天空、雾、环境光、主光。
    /// 它不触碰演员、道具、走位、摄影机、镜头快照与时间轴——那些属于作品世界（Miniature / Stage）。
    /// 六套主题共用同一套 <see cref="StudioRoomBuilder"/> 与同一套业务系统，换肤不换架构。
    /// </summary>
    public sealed class StudioThemeDefinition
    {
        public string Id;
        public string DisplayName;
        public string Tagline;

        // 建筑与材质
        public Color Wall;        // 墙体
        public Color Floor;       // 地面
        public Color Trim;        // 窗框 / 构件 / 踢脚
        public Color Accent;      // 品牌点缀（香槟金等），只允许少量
        public float FloorSmoothness;

        // 天空与空气
        public Color SkyTint;
        public Color GroundTint;
        public Color FogColor;
        public float FogDensity;
        public Color Ambient;
        public float SkyExposure;

        // 主光
        public Color SunColor;
        public float SunIntensity;
        public float SunElevation; // 度
        public float SunAzimuth;   // 度

        // 远景
        public Color RidgeNear;
        public Color RidgeFar;
        public bool UseBakedRoom;
        public bool HasWindows;
        public bool IsDark;        // 暗主题：UI 走深色玻璃，灯光偏冷

        public static readonly StudioThemeDefinition[] All =
        {
            new StudioThemeDefinition
            {
                Id = "daylight", DisplayName = "白昼建筑工作室", Tagline = "明亮 · 通透 · 建筑展厅",
                Wall = new Color32(244, 245, 242, 255), Floor = new Color32(220, 227, 229, 255),
                Trim = new Color32(53, 67, 76, 255), Accent = new Color32(201, 169, 97, 255),
                FloorSmoothness = 0.35f, UseBakedRoom = true,
                SkyTint = new Color32(0xA8, 0xCB, 0xE4, 255), GroundTint = new Color32(0xE8, 0xEE, 0xF2, 255),
                FogColor = new Color32(0xE6, 0xED, 0xF2, 255), FogDensity = 0.0045f,
                Ambient = new Color32(0xC9, 0xD2, 0xD8, 255), SkyExposure = 1.15f,
                SunColor = new Color32(0xFF, 0xF6, 0xE8, 255), SunIntensity = 1.5f,
                SunElevation = 38f, SunAzimuth = 125f,
                RidgeNear = new Color32(0x9E, 0xAE, 0xB8, 255), RidgeFar = new Color32(0xCD, 0xD8, 0xE0, 255),
                HasWindows = true, IsDark = false
            },
            new StudioThemeDefinition
            {
                Id = "forge", DisplayName = "未来工业实验室", Tagline = "深石墨 · 拉丝金属 · 冷白",
                Wall = new Color32(0x2E, 0x32, 0x38, 255), Floor = new Color32(0x26, 0x2A, 0x30, 255),
                Trim = new Color32(0x6E, 0x76, 0x81, 255), Accent = new Color32(0x7F, 0xB6, 0xD9, 255),
                FloorSmoothness = 0.55f,
                SkyTint = new Color32(0x1A, 0x20, 0x28, 255), GroundTint = new Color32(0x11, 0x14, 0x18, 255),
                FogColor = new Color32(0x1C, 0x22, 0x2A, 255), FogDensity = 0.0065f,
                Ambient = new Color32(0x6E, 0x78, 0x84, 255), SkyExposure = 0.8f,
                SunColor = new Color32(0xE8, 0xEE, 0xF2, 255), SunIntensity = 0.9f,
                SunElevation = 55f, SunAzimuth = 200f,
                RidgeNear = new Color32(0x2A, 0x30, 0x38, 255), RidgeFar = new Color32(0x1A, 0x1F, 0x26, 255),
                HasWindows = false, IsDark = true
            },
            new StudioThemeDefinition
            {
                Id = "command", DisplayName = "战略指挥室", Tagline = "石墨灰 · 灰绿 · 克制照明",
                Wall = new Color32(0x33, 0x38, 0x3C, 255), Floor = new Color32(0x2A, 0x2E, 0x31, 255),
                Trim = new Color32(0x7C, 0x83, 0x8A, 255), Accent = new Color32(0x5A, 0x6B, 0x62, 255),
                FloorSmoothness = 0.4f,
                SkyTint = new Color32(0x30, 0x38, 0x3A, 255), GroundTint = new Color32(0x1E, 0x22, 0x24, 255),
                FogColor = new Color32(0x28, 0x2E, 0x30, 255), FogDensity = 0.006f,
                Ambient = new Color32(0x7A, 0x85, 0x82, 255), SkyExposure = 0.9f,
                SunColor = new Color32(0xE6, 0xE3, 0xDA, 255), SunIntensity = 1.0f,
                SunElevation = 60f, SunAzimuth = 160f,
                RidgeNear = new Color32(0x35, 0x3D, 0x3C, 255), RidgeFar = new Color32(0x24, 0x2A, 0x2B, 255),
                HasWindows = false, IsDark = true
            },
            new StudioThemeDefinition
            {
                Id = "dune", DisplayName = "沙漠之境", Tagline = "浅砂岩 · 开阔天空 · 长阴影",
                Wall = new Color32(0xF1, 0xE8, 0xD8, 255), Floor = new Color32(0xDB, 0xC5, 0xA4, 255),
                Trim = new Color32(0x8C, 0x74, 0x61, 255), Accent = new Color32(0xBA, 0x9A, 0x75, 255),
                FloorSmoothness = 0.2f,
                SkyTint = new Color32(0xC2, 0xDB, 0xE6, 255), GroundTint = new Color32(0xE4, 0xD3, 0xB8, 255),
                FogColor = new Color32(0xEA, 0xE0, 0xD0, 255), FogDensity = 0.006f,
                Ambient = new Color32(0xD8, 0xCB, 0xB8, 255), SkyExposure = 1.2f,
                SunColor = new Color32(0xFF, 0xEC, 0xD2, 255), SunIntensity = 1.8f,
                SunElevation = 24f, SunAzimuth = 140f,
                RidgeNear = new Color32(0xBA, 0x9A, 0x75, 255), RidgeFar = new Color32(0xE0, 0xD0, 0xB8, 255),
                HasWindows = true, IsDark = false
            },
            new StudioThemeDefinition
            {
                Id = "grove", DisplayName = "自然会客厅", Tagline = "浅木 · 米白 · 植物色",
                Wall = new Color32(0xF2, 0xEF, 0xE9, 255), Floor = new Color32(0xD9, 0xC3, 0xA3, 255),
                Trim = new Color32(0x6E, 0x8B, 0x6A, 255), Accent = new Color32(0xC9, 0xA9, 0x61, 255),
                FloorSmoothness = 0.25f,
                SkyTint = new Color32(0xB9, 0xD3, 0xDE, 255), GroundTint = new Color32(0xD6, 0xE0, 0xD2, 255),
                FogColor = new Color32(0xE4, 0xEC, 0xE4, 255), FogDensity = 0.006f,
                Ambient = new Color32(0xCF, 0xD8, 0xCE, 255), SkyExposure = 1.1f,
                SunColor = new Color32(0xFF, 0xF4, 0xE0, 255), SunIntensity = 1.4f,
                SunElevation = 34f, SunAzimuth = 110f,
                RidgeNear = new Color32(0x7E, 0x99, 0x7A, 255), RidgeFar = new Color32(0xC4, 0xD6, 0xC6, 255),
                HasWindows = true, IsDark = false
            },
            new StudioThemeDefinition
            {
                Id = "horizon", DisplayName = "星空放映室", Tagline = "深蓝灰 · 星空 · 低亮间接光",
                Wall = new Color32(0x1B, 0x22, 0x30, 255), Floor = new Color32(0x22, 0x2A, 0x36, 255),
                Trim = new Color32(0x2A, 0x34, 0x42, 255), Accent = new Color32(0x8F, 0xA3, 0xB8, 255),
                FloorSmoothness = 0.45f,
                SkyTint = new Color32(0x0E, 0x14, 0x20, 255), GroundTint = new Color32(0x0A, 0x0E, 0x16, 255),
                FogColor = new Color32(0x14, 0x1B, 0x28, 255), FogDensity = 0.005f,
                Ambient = new Color32(0x5A, 0x68, 0x7C, 255), SkyExposure = 0.7f,
                SunColor = new Color32(0xB8, 0xC8, 0xE0, 255), SunIntensity = 0.6f,
                SunElevation = 50f, SunAzimuth = 180f,
                RidgeNear = new Color32(0x1E, 0x27, 0x36, 255), RidgeFar = new Color32(0x14, 0x1B, 0x28, 255),
                HasWindows = false, IsDark = true
            }
        };

        public static StudioThemeDefinition Get(string id)
        {
            foreach (var t in All) if (t.Id == id) return t;
            return All[0];
        }
    }
}
