using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.Studio
{
    public struct StudioThemeAssets
    {
        public GameObject DaylightTable;
        public GameObject ForgeTable;
        public GameObject CommandTable;
        public GameObject LoungeChair;
        public GameObject SculptureVase;
    }

    public static partial class StudioRoomFactory
    {
        private const string SgsLodDir = "Assets/Models/Furniture/SGS_20261206/Prefabs/LOD/";
        private const float WorkbenchTopY = 0.865f;

        private static void BuildDecor(Transform root, StudioThemeDefinition t, StudioThemeAssets assets)
        {
            BuildReflectionProbe(root, t);
            BuildStudioFillLight(root, t);
            BuildWorkbench(root, t, assets);
            BuildPeripheralBays(root, t, assets);
        }

        private static void BuildReflectionProbe(Transform root, StudioThemeDefinition t)
        {
            var go = new GameObject("StudioReflectionProbe", typeof(ReflectionProbe));
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(0f, 1.8f, 1.1f);
            var probe = go.GetComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Custom;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.size = new Vector3(26f, 6f, 26f);
            probe.boxProjection = true;
            probe.intensity = t.Id == "daylight" ? 1.15f : (t.IsDark ? 0.85f : 1.0f);

            var cube = new Cubemap(64, TextureFormat.RGBA32, true) { name = "Studio_EnvCube_" + t.Id };
            // 天顶加一档亮带，让玻璃斜视时能反出高光变化（配合 URP/Lit PreserveSpecular）。
            Color top = Color.Lerp(t.SkyTint, t.SunColor, t.Id == "daylight" ? 0.30f : 0.15f);
            Color mid = t.Wall;
            Color bot = t.Floor;
            FillFace(cube, CubemapFace.PositiveY, top, top);
            FillFace(cube, CubemapFace.NegativeY, bot, bot);
            FillFace(cube, CubemapFace.PositiveX, mid, bot);
            FillFace(cube, CubemapFace.NegativeX, mid, bot);
            FillFace(cube, CubemapFace.PositiveZ, t.HasWindows ? top : mid, bot);
            FillFace(cube, CubemapFace.NegativeZ, mid, bot);
            cube.Apply(true, true);
            StudioRoomBuilder.Track(cube);
            probe.customBakedTexture = cube;
        }

        private static void FillFace(Cubemap cube, CubemapFace face, Color upper, Color lower)
        {
            int n = cube.width;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                Color c = Color.Lerp(upper, lower, y / (float)(n - 1));
                for (int x = 0; x < n; x++) px[y * n + x] = c;
            }
            cube.SetPixels(px, face);
        }

        private static void BuildStudioFillLight(Transform root, StudioThemeDefinition t)
        {
            var go = new GameObject("StudioPropFillLight", typeof(Light));
            go.transform.SetParent(root, false);
            go.transform.rotation = Quaternion.Euler(t.SunElevation, t.SunAzimuth, 0f);
            var light = go.GetComponent<Light>();
            light.type = LightType.Directional;
            light.color = t.SunColor;
            // Daylight 烘焙房 ambient 系数 0.65 且 lightmap 为 NonDirectional，室内偏暗；
            // 仅对 daylight 提补光，不新增灯、不开阴影（移动档性能红线）。
            light.intensity = t.Id == "daylight" ? 0.70f : (t.IsDark ? 0.35f : 0.45f);
            light.shadows = LightShadows.None;
        }

        private static void BuildWorkbench(Transform root, StudioThemeDefinition t, StudioThemeAssets assets)
        {
            GameObject prefab = null;
            if (t.Id == "daylight") prefab = ResolvePrefab(assets.DaylightTable, "daylight_table_LOD.prefab");
            else if (t.Id == "forge") prefab = ResolvePrefab(assets.ForgeTable, "forge_table_LOD.prefab");
            else if (t.Id == "command") prefab = ResolvePrefab(assets.CommandTable, "command_table_LOD.prefab");

            if (prefab != null)
            {
                var inst = SpawnProp(root, "Workbench_" + t.Id, prefab, TableCenter, 0f, WorkbenchTopY, 2.0f);
                if (inst != null) return;
            }

            // 备用建筑工作台（dune / grove / horizon 或未绑定资产时）：半径 < 1.1m，保留 ≥4m 绕行环
            var baseMat = StudioRoomBuilder.Unlit(StudioRoomBuilder.Shade(t.Wall, t.IsDark ? 1.15f : 0.94f));
            var trimMat = StudioRoomBuilder.Unlit(t.Trim);
            StudioRoomBuilder.Box(root, "WorkbenchPlinth", new Vector3(0f, 0.40f, 1.1f), new Vector3(0.88f, 0.80f, 0.64f), trimMat);
            StudioRoomBuilder.Box(root, "WorkbenchTop", new Vector3(0f, 0.832f, 1.1f), new Vector3(1.86f, 0.065f, 1.06f), baseMat);
        }

        private static void BuildPeripheralBays(Transform root, StudioThemeDefinition t, StudioThemeAssets assets)
        {
            // 所有外围家具均放置在 r >= 6.0m，确保中央工作台外围 r = 1.2m..5.2m 完全畅通。
            if (t.Id == "daylight")
            {
                var chair = ResolvePrefab(assets.LoungeChair, "lounge_chair_LOD.prefab");
                if (chair != null)
                {
                    SpawnProp(root, "LoungeChair_A", chair, new Vector3(-6.2f, 0f, 5.4f), 132f, 0.82f, 1.1f);
                    SpawnProp(root, "LoungeChair_B", chair, new Vector3(-4.8f, 0f, 6.8f), 152f, 0.82f, 1.1f);
                }
                var vase = ResolvePrefab(assets.SculptureVase, "sculpture_vase_LOD.prefab");
                if (vase != null)
                {
                    var plinthMat = StudioRoomBuilder.Unlit(StudioRoomBuilder.Shade(t.Wall, 0.95f));
                    StudioRoomBuilder.Box(root, "SculpturePlinth", new Vector3(-8.5f, 0.36f, -2.5f), new Vector3(0.75f, 0.72f, 0.75f), plinthMat);
                    SpawnProp(root, "SculptureVase", vase, new Vector3(-8.5f, 0.72f, -2.5f), 25f, 0.95f, 0.65f);
                }
                return;
            }
            if (t.Id == "forge" || t.Id == "command")
            {
                var consoleMat = StudioRoomBuilder.Unlit(StudioRoomBuilder.Shade(t.Wall, 1.12f));
                StudioRoomBuilder.Box(root, "OuterBay_Left", new Vector3(-8.8f, 0.48f, 6.5f), new Vector3(2.2f, 0.96f, 0.75f), consoleMat);
                StudioRoomBuilder.Box(root, "OuterBay_Right", new Vector3(8.8f, 0.48f, 6.5f), new Vector3(2.2f, 0.96f, 0.75f), consoleMat);
            }
        }

        private static GameObject ResolvePrefab(GameObject direct, string lodFileName)
        {
            if (direct != null) return direct;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(SgsLodDir + lodFileName);
#else
            return null;
#endif
        }

        private static GameObject SpawnProp(Transform root, string name, GameObject prefab,
            Vector3 floorPos, float yawDeg, float targetHeight, float maxPlanarSpan)
        {
            var go = Object.Instantiate(prefab, root, false);
            go.name = name;
            go.transform.SetPositionAndRotation(floorPos, Quaternion.Euler(0f, yawDeg, 0f));

            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.Destroy(col);
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return go;

            Bounds bounds = renderers[0].bounds;
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
                bounds.Encapsulate(renderers[i].bounds);
            }

            float h = Mathf.Max(0.05f, bounds.size.y);
            float span = Mathf.Max(0.05f, bounds.size.x, bounds.size.z);
            float scale = Mathf.Min(targetHeight / h, maxPlanarSpan / span);
            go.transform.localScale *= scale;

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            Vector3 offset = new Vector3(floorPos.x - bounds.center.x, floorPos.y - bounds.min.y, floorPos.z - bounds.center.z);
            go.transform.position += offset;
            return go;
        }
    }
}
