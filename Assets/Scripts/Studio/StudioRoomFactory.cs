using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Studio
{
    /// <summary>
    /// 主题房间的搭建（2026-12-06）。六套主题共用同一套空间骨架：
    /// 26×26m 方形工作室、5.3m 层高、中央工作台（r &lt; 1.2m）外留出 r = 1.2m..5.2m
    /// ≥4.0m 多人围桌通行环；所有外围陈设置于 r ≥ 5.5m。
    /// 静态分缝/窗框/梁柱按材质合批为单 Mesh，柔边渐变光斑与接触阴影取代硬框与硬圆盘。
    /// </summary>
    public static partial class StudioRoomFactory
    {
        private const float Half = 13f;
        private const float Height = 5.3f;
        private const float Back = 11f;
        private const float Dark = 0.92f;
        private const float Light = 0.86f;
        private static readonly Vector3 TableCenter = new Vector3(0f, 0f, 1.1f);

        public static void Build(StudioThemeDefinition t, Transform root,
            StudioThemeAssets assets = default, List<Object> tracked = null, bool shellOnly = false)
        {
            StudioRoomBuilder.BeginSession(tracked);
            try
            {
                if (!shellOnly && t.UseBakedRoom && StudioEnvironment.TryInstantiateDaylight(root))
                {
                    BuildRidges(root, t);
                    BuildWindowGlass(root, t);
                    BuildDecor(root, t, assets);
                    return;
                }
                var wall = StudioRoomBuilder.Unlit(t.Wall);
                Color ceilColor = t.IsDark
                    ? StudioRoomBuilder.Shade(t.Wall, Dark)
                    : Color.Lerp(StudioRoomBuilder.Shade(t.Wall, Light), t.SkyTint, 0.14f);
                var wallShade = StudioRoomBuilder.Unlit(ceilColor);
                var floor = StudioRoomBuilder.Unlit(t.Floor);
                var seam = StudioRoomBuilder.Unlit(StudioRoomBuilder.Shade(t.Floor, t.IsDark ? 0.84f : 0.93f));
                var trim = StudioRoomBuilder.Unlit(t.Trim);
                BuildShell(root, t, wall, wallShade, floor, seam, trim);
                if (t.HasWindows) BuildWindowsAndSkylight(root, t, wall, trim);
                if (shellOnly) return;
                if (t.HasWindows) { BuildRidges(root, t); BuildSunPatches(root, t); }
                else { BuildPanelWalls(root, t, wallShade, trim); BuildLightPanels(root, t); }
                BuildSoftTableShadow(root, t);
                BuildDecor(root, t, assets);
            }
            finally { StudioRoomBuilder.EndSession(); }
        }

        private static void BuildShell(Transform root, StudioThemeDefinition t, Material wall,
            Material ceiling, Material floor, Material seam, Material trim)
        {
            StudioRoomBuilder.Box(root, "Floor", new Vector3(0f, -0.05f, 1f), new Vector3(Half * 2f, 0.1f, Half * 2f), floor);

            var floorSeams = new List<(Vector3, Vector3)>();
            for (int i = -3; i <= 3; i++)
            {
                floorSeams.Add((new Vector3(i * 3f, 0.002f, 1f), new Vector3(0.03f, 0.004f, Half * 2f)));
                floorSeams.Add((new Vector3(0f, 0.002f, 1f + i * 3f), new Vector3(Half * 2f, 0.004f, 0.03f)));
            }
            StudioRoomBuilder.BatchBoxes(root, "FloorSeams", seam, floorSeams);

            StudioRoomBuilder.Box(root, "Ceiling", new Vector3(0f, Height + 0.1f, 1f), new Vector3(Half * 2f, 0.2f, Half * 2f), ceiling);
            StudioRoomBuilder.Box(root, "WallLeft", new Vector3(-Half, Height * 0.5f, 1f), new Vector3(0.3f, Height, Half * 2f), wall);
            StudioRoomBuilder.Box(root, "SkirtLeft", new Vector3(-Half + 0.17f, 0.08f, 1f), new Vector3(0.04f, 0.16f, Half * 2f), trim);

            var wallSeams = new List<(Vector3, Vector3)>();
            for (int i = -3; i <= 3; i++)
                wallSeams.Add((new Vector3(-Half + 0.16f, Height * 0.5f, 1f + i * 3f), new Vector3(0.02f, Height, 0.03f)));
            if (!t.IsDark)
            {
                wallSeams.Add((new Vector3(-Half + 0.16f, 2.4f, 1f), new Vector3(0.025f, 0.04f, Half * 2f)));
                wallSeams.Add((new Vector3(-Half + 0.16f, 4.1f, 1f), new Vector3(0.025f, 0.04f, Half * 2f)));
            }
            StudioRoomBuilder.BatchBoxes(root, "WallSeams", seam, wallSeams);

            if (t.Id == "daylight")
            {
                var accent = StudioRoomBuilder.Unlit(t.Accent);
                var alcoves = new List<(Vector3, Vector3)>
                {
                    (new Vector3(-Half + 0.17f, 2.45f, -3.5f), new Vector3(0.03f, 2.2f, 0.05f)),
                    (new Vector3(-Half + 0.17f, 2.45f, 5.5f), new Vector3(0.03f, 2.2f, 0.05f))
                };
                StudioRoomBuilder.BatchBoxes(root, "GalleryTrim", accent, alcoves);
            }
        }

        private static void BuildWindowsAndSkylight(Transform root, StudioThemeDefinition t, Material wall, Material trim)
        {
            StudioRoomBuilder.Box(root, "Back_Beam", new Vector3(0f, Height - 0.35f, Back), new Vector3(Half * 2f, 0.7f, 0.3f), wall);
            StudioRoomBuilder.Box(root, "Right_Beam", new Vector3(Half, Height - 0.35f, 1f), new Vector3(0.3f, 0.7f, Half * 2f), wall);

            var mullions = new List<(Vector3, Vector3)>
            {
                (new Vector3(0f, 0.12f, Back), new Vector3(Half * 2f, 0.24f, 0.3f)),
                (new Vector3(Half, 0.12f, 1f), new Vector3(0.3f, 0.24f, Half * 2f)),
                (new Vector3(-0.85f, Height - 0.04f, 1f), new Vector3(0.06f, 0.08f, 18.2f)),
                (new Vector3(0.85f, Height - 0.04f, 1f), new Vector3(0.06f, 0.08f, 18.2f))
            };
            const int count = 8;
            for (int i = 0; i <= count; i++)
            {
                float off = -Half + i * (Half * 2f / count);
                mullions.Add((new Vector3(off, Height * 0.5f, Back), new Vector3(0.1f, Height, 0.16f)));
                mullions.Add((new Vector3(Half, Height * 0.5f, 1f + off), new Vector3(0.16f, Height, 0.1f)));
            }
            for (int z = -7; z <= 9; z += 4)
                mullions.Add((new Vector3(0f, Height - 0.04f, z), new Vector3(1.66f, 0.07f, 0.07f)));
            StudioRoomBuilder.BatchBoxes(root, "WindowMullions", trim, mullions);

            var sky = StudioRoomBuilder.Unlit(t.SkyTint);
            StudioRoomBuilder.Box(root, "Skylight", new Vector3(0f, Height - 0.02f, 1f), new Vector3(1.6f, 0.04f, 18f), sky);
        }

        private static void BuildRidges(Transform root, StudioThemeDefinition t)
        {
            var horizon = StudioRoomBuilder.Unlit(Color.Lerp(t.FogColor, Color.white, 0.5f), doubleSided: true);
            StudioRoomBuilder.Ridge(root, "Horizon", 260f, 20f, 0f, 1, horizon);
            var farMat = StudioRoomBuilder.Unlit(t.RidgeFar, doubleSided: true);
            StudioRoomBuilder.Ridge(root, "RidgeFar", 170f, 22f, 16f, 23, farMat);
            StudioRoomBuilder.Ridge(root, "RidgeMid", 110f, 13f, 10f, 11, farMat);
            StudioRoomBuilder.Ridge(root, "RidgeNear", 70f, 7f, 6f, 3, StudioRoomBuilder.Unlit(t.RidgeNear, doubleSided: true));
        }

        private static void BuildSunPatches(Transform root, StudioThemeDefinition t)
        {
            var tex = StudioRoomBuilder.CreateSoftGradientTex(64, 1.8f);
            Color c = Color.Lerp(t.Floor, t.SunColor, 0.65f);
            c.a = 0.34f;
            var mat = StudioRoomBuilder.SoftDecalMat(c, tex);
            for (int i = 0; i < 4; i++)
                StudioRoomBuilder.SoftQuad(root, "SunPatch" + i,
                    new Vector3(3.2f + i * 2.2f, 0.004f, 4.2f + i * 0.5f),
                    new Vector2(2.6f, 10.5f), mat, t.SunAzimuth);
        }

        private static void BuildPanelWalls(Transform root, StudioThemeDefinition t, Material wall, Material trim)
        {
            StudioRoomBuilder.Box(root, "WallBack", new Vector3(0f, Height * 0.5f, Back), new Vector3(Half * 2f, Height, 0.3f), wall);
            StudioRoomBuilder.Box(root, "WallRight", new Vector3(Half, Height * 0.5f, 1f), new Vector3(0.3f, Height, Half * 2f), wall);

            var trims = new List<(Vector3, Vector3)>
            {
                (new Vector3(0f, 0.08f, Back - 0.17f), new Vector3(Half * 2f, 0.16f, 0.04f)),
                (new Vector3(Half - 0.17f, 0.08f, 1f), new Vector3(0.04f, 0.16f, Half * 2f))
            };
            for (int i = -4; i <= 4; i++)
            {
                trims.Add((new Vector3(i * 2.6f, Height * 0.5f, Back - 0.17f), new Vector3(0.04f, Height, 0.02f)));
                trims.Add((new Vector3(Half - 0.17f, Height * 0.5f, 1f + i * 2.6f), new Vector3(0.02f, Height, 0.04f)));
            }
            for (int i = -1; i <= 1; i += 2)
            {
                trims.Add((new Vector3(i * 2.5f, Height - 0.2f, 1f), new Vector3(0.25f, 0.3f, Half * 2f)));
                trims.Add((new Vector3(i * 6.5f, 0.003f, 1f), new Vector3(0.08f, 0.006f, Half * 2f)));
            }
            StudioRoomBuilder.BatchBoxes(root, "PanelTrims", trim, trims);

            var slot = StudioRoomBuilder.Unlit(Color.Lerp(t.SunColor, Color.white, 0.4f));
            var strips = new List<(Vector3, Vector3)>
            {
                (new Vector3(0f, Height - 0.28f, Back - 0.18f), new Vector3(24f, 0.05f, 0.03f)),
                (new Vector3(Half - 0.18f, Height - 0.28f, 1f), new Vector3(0.03f, 0.05f, 24f)),
                (new Vector3(-Half + 0.18f, Height - 0.28f, 1f), new Vector3(0.03f, 0.05f, 24f))
            };
            for (int i = -1; i <= 1; i++)
                strips.Add((new Vector3(i * 5f, Height - 0.03f, 1f), new Vector3(0.22f, 0.04f, 20f)));
            StudioRoomBuilder.BatchBoxes(root, "CeilingStrips", slot, strips);
        }

        private static void BuildLightPanels(Transform root, StudioThemeDefinition t)
        {
            var glow = StudioRoomBuilder.Unlit(t.Accent);
            var panels = new List<(Vector3, Vector3)>();
            foreach (float y in new[] { Height * 0.66f, Height * 0.3f })
            {
                panels.Add((new Vector3(0f, y, Back - 0.2f), new Vector3(18f, 0.22f, 0.06f)));
                panels.Add((new Vector3(-Half + 0.2f, y, 1f), new Vector3(0.06f, 0.22f, 16f)));
                panels.Add((new Vector3(Half - 0.2f, y, 1f), new Vector3(0.06f, 0.22f, 16f)));
            }
            StudioRoomBuilder.BatchBoxes(root, "LightPanels", glow, panels);
        }

        private static void BuildSoftTableShadow(Transform root, StudioThemeDefinition t)
        {
            var tex = StudioRoomBuilder.CreateSoftGradientTex(64, 2.2f);
            Color c = t.IsDark ? new Color(0.04f, 0.05f, 0.07f, 0.42f) : new Color(0.16f, 0.20f, 0.24f, 0.26f);
            var mat = StudioRoomBuilder.SoftDecalMat(c, tex);
            StudioRoomBuilder.SoftQuad(root, "TableShadow", TableCenter + Vector3.up * 0.005f,
                new Vector2(2.45f, 2.45f), mat);
        }
    }
}
