using System.Collections.Generic;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    internal static partial class Sp01RailGfx
    {
        static GameObject s_BlockPrefab;
        static Material s_BlockBase;
        static Material s_LabelMat;
        static TMPro.TMP_FontAsset s_LabelFont;
        static readonly Dictionary<Color32, Material> s_BlockMats = new Dictionary<Color32, Material>();

        // SpatialAdapter 6.3 设备端运行时材质实例的颜色回写不可靠（实测全部回落为基材质的奶油白，
        // 导致沙盘台面与场景道具整套变白过曝）。移动端把任意请求色吸附到 5 份已预导出 prefab 里最近的一份，
        // 直接实例化对应颜色的 prefab（材质烘焙在导出 GLB 里），不新建实例；编辑器仍走原有自由配色。
        static readonly string[] s_PresetHex = { "173C43", "276F77", "E26E36", "F9E6BC", "80B9AE" };
        static readonly Material[] s_PresetMats = new Material[5];

        // 设备端 UI 专用「冷银石墨 + 语义色」预导出底板池：深石墨 / 卡片灰 / 控件灰 / 选中纯白 / 星河蓝主按钮 / 影院红。
        // 材质为 URP/Unlit（不参与设备端动态灯光），因此不会被场景曝光冲成白板；编辑器仍走云晶玻璃 shader。
        internal static readonly string[] UiPlateHex = { "1C1C1E", "2C2C2E", "3A3A3C", "F5F5F7", "0A84FF", "FF3B30" };
        static readonly Material[] s_UiPlateMats = new Material[UiPlateHex.Length];
        static readonly HashSet<string> s_UiLogged = new HashSet<string>();
        // 设备端 SDK 会把材质 BaseColor 做一次 gamma 编码后再送给后端（后端按线性解读）；
        // 因此给 5 份 Lit 彩色块各建一份「线性化 BaseColor」的运行时登记实例，让后端拿到原本的 sRGB 色值，
        // 既保住沙盘的道具本色，也避免颜色被抬亮后再叠加灯光直接冲成白块。
        static readonly Dictionary<Material, Material> s_DeviceLinear = new Dictionary<Material, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetBlockCache()
        {
            s_BlockPrefab = null;
            s_BlockBase = null;
            s_LabelMat = null;
            s_LabelFont = null;
            s_BlockMats.Clear();
            s_PresetLogged.Clear();
            s_UiLogged.Clear();
            s_DeviceLinear.Clear();
            for (int i = 0; i < s_PresetMats.Length; i++) s_PresetMats[i] = null;
            for (int i = 0; i < s_UiPlateMats.Length; i++) s_UiPlateMats[i] = null;
        }

        /// <summary>把设备端预导出彩色块的材质换成线性化 BaseColor 的登记实例；编辑器返回原材质不变。</summary>
        internal static Material DeviceLinearMaterial(Material src)
        {
            if (!Application.isMobilePlatform || src == null) return src;
            if (s_DeviceLinear.TryGetValue(src, out var cached) && cached != null) return cached;
            var mat = new Material(src) { name = src.name + "_Linear" };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", src.GetColor("_BaseColor").linear);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", src.GetColor("_Color").linear);
            Sp01DeviceMaterial.Register(mat, src);
            s_DeviceLinear[src] = mat;
            return mat;
        }

        /// <summary>把任意 UI 请求色吸附到 6 色 UI 底板池；半透发丝线归中性控件灰，防止在设备端变成刺眼白块。</summary>
        internal static string NearestUiPlateHex(Color c)
        {
            if (c.a < 0.35f) return "3A3A3C";
            string bestHex = UiPlateHex[0];
            float bestD = float.MaxValue;
            for (int i = 0; i < UiPlateHex.Length; i++)
            {
                if (!ColorUtility.TryParseHtmlString("#" + UiPlateHex[i], out var pc)) continue;
                float dr = c.r - pc.r, dg = c.g - pc.g, db = c.b - pc.b;
                float d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; bestHex = UiPlateHex[i]; }
            }
            return bestHex;
        }

        internal static Material UiPlateMaterial(Color c)
        {
            string hex = NearestUiPlateHex(c);
            int idx = System.Array.IndexOf(UiPlateHex, hex);
            if (idx < 0) return null;
            if (s_UiPlateMats[idx] == null)
            {
                var go = Resources.Load<GameObject>("UI/UIPlate" + hex);
                s_UiPlateMats[idx] = go != null && go.GetComponent<MeshRenderer>() != null
                    ? go.GetComponent<MeshRenderer>().sharedMaterial
                    : Resources.Load<Material>("UI/UIPlate" + hex);
            }
            return s_UiPlateMats[idx];
        }

        /// <summary>移动端 UI 底板：实例化预导出 Unlit 底板（颜色烘焙在 GLB 材质里，不依赖运行时改色与场景灯光）。</summary>
        internal static GameObject SpawnUiPlate(string name, Transform parent, Color color)
        {
            string hex = NearestUiPlateHex(color);
            var src = Resources.Load<GameObject>("UI/UIPlate" + hex);
            if (src == null) src = Resources.Load<GameObject>("UI/UIPlate1C1C1E");
            if (src == null) return null;
            var go = Object.Instantiate(src, parent, false);
            go.name = name;
            go.layer = 2;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            Sp01DeviceMaterial.MapHierarchyMaterials(go);
            if (s_UiLogged.Add(hex) && mr != null)
                Debug.Log("[SP01IP] uiplate " + go.name + " #" + hex + " req=" + ColorUtility.ToHtmlStringRGBA(color)
                    + " mat=" + (mr.sharedMaterial != null ? mr.sharedMaterial.name : "NULL")
                    + " shader=" + (mr.sharedMaterial != null && mr.sharedMaterial.shader != null ? mr.sharedMaterial.shader.name : "NULL"));
            return go;
        }

        internal static string NearestMobilePresetHex(Color c)
        {
            string bestHex = s_PresetHex[0];
            float bestD = float.MaxValue;
            for (int i = 0; i < s_PresetHex.Length; i++)
            {
                if (!ColorUtility.TryParseHtmlString("#" + s_PresetHex[i], out var pc)) continue;
                float dr = c.r - pc.r, dg = c.g - pc.g, db = c.b - pc.b;
                float d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; bestHex = s_PresetHex[i]; }
            }
            return bestHex;
        }

        internal static Material NearestMobilePreset(Color c)
        {
            string hex = NearestMobilePresetHex(c);
            int idx = System.Array.IndexOf(s_PresetHex, hex);
            if (idx < 0) return null;
            if (s_PresetMats[idx] == null)
            {
                var go = Resources.Load<GameObject>("UI/ModelBlock" + hex);
                s_PresetMats[idx] = go != null && go.GetComponent<MeshRenderer>() != null
                    ? go.GetComponent<MeshRenderer>().sharedMaterial
                    : Resources.Load<Material>("UI/ModelBlock" + hex);
            }
            return s_PresetMats[idx];
        }

        /// <summary>移动端专用：按最近预设色直接实例化预导出彩色块（材质随 GLB 烘焙，不依赖运行时改色）。</summary>
        internal static GameObject SpawnPresetBlock(string name, Transform parent, Color color)
        {
            var src = Resources.Load<GameObject>("UI/ModelBlock" + NearestMobilePresetHex(color));
            if (src == null) src = Resources.Load<GameObject>("UI/ModelBlock173C43") ?? Resources.Load<GameObject>("UI/ModelBlockF9E6BC");
            if (src == null) return null;
            var go = Object.Instantiate(src, parent, false);
            go.name = name;
            go.layer = 2;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                if (mr.sharedMaterial != null) mr.sharedMaterial = DeviceLinearMaterial(mr.sharedMaterial);
            }
            Sp01DeviceMaterial.MapHierarchyMaterials(go);
            if (Application.isMobilePlatform && s_PresetLogged.Add(src.name))
                Debug.Log("[SP01IP] preset " + src.name + " mat=" + (mr != null && mr.sharedMaterial != null ? mr.sharedMaterial.name : "NULL"));
            return go;
        }

        static readonly HashSet<string> s_PresetLogged = new HashSet<string>();

        // Device SpatialAdapter only syncs pre-exported prefabs and URP/Lit/Unlit materials;
        // runtime QuadMesh + custom SpatialGlass shaders produce INVALID_OBJECT and vanish.
        internal static Transform SpawnBlock(string name, Transform parent, Vector2 size, Color color, float z, float depth = 0.004f)
        {
            if (Application.isMobilePlatform)
            {
                var ui = SpawnUiPlate(name, parent, color);
                if (ui != null)
                {
                    ui.transform.localScale = new Vector3(Mathf.Max(0.002f, size.x), Mathf.Max(0.002f, size.y), depth);
                    ui.transform.localPosition = new Vector3(0f, 0f, z);
                    return ui.transform;
                }
                var preset = SpawnPresetBlock(name, parent, color);
                if (preset != null)
                {
                    preset.transform.localScale = new Vector3(Mathf.Max(0.002f, size.x), Mathf.Max(0.002f, size.y), depth);
                    preset.transform.localPosition = new Vector3(0f, 0f, z);
                    return preset.transform;
                }
            }
            if (s_BlockPrefab == null) s_BlockPrefab = Resources.Load<GameObject>("UI/ModelBlock173C43") ?? Resources.Load<GameObject>("UI/ModelBlockF9E6BC");
            if (s_BlockPrefab == null) return null;
            var go = Object.Instantiate(s_BlockPrefab, parent, false);
            go.name = name;
            go.layer = 2;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (s_BlockBase == null) s_BlockBase = mr.sharedMaterial;
                mr.sharedMaterial = BlockMaterial(color);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            go.transform.localScale = new Vector3(Mathf.Max(0.002f, size.x), Mathf.Max(0.002f, size.y), depth);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
        }

        internal static Material BlockMaterial(Color c)
        {
            if (Application.isMobilePlatform)
            {
                var preset = NearestMobilePreset(c);
                if (preset != null) return DeviceLinearMaterial(preset);
            }
            var key = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
                                  (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f),
                                  (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f), 255);
            if (s_BlockMats.TryGetValue(key, out var cached) && cached != null) return cached;
            if (s_BlockBase == null)
            {
                var p = Resources.Load<GameObject>("UI/ModelBlock173C43") ?? Resources.Load<GameObject>("UI/ModelBlockF9E6BC");
                var pmr = p != null ? p.GetComponent<MeshRenderer>() : null;
                if (pmr != null) s_BlockBase = pmr.sharedMaterial;
            }
            var mat = s_BlockBase != null ? new Material(s_BlockBase) : MakeMaterial(c);
            mat.name = $"M_Sp01Block_{key.r:X2}{key.g:X2}{key.b:X2}";
            var solid = new Color(c.r, c.g, c.b, 1f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", solid);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", solid);
            // 设备端后端只认导出过的材质资产：运行时实例不登记就是一块棋盘格占位。
            Sp01DeviceMaterial.Register(mat, s_BlockBase);
            s_BlockMats[key] = mat;
            return mat;
        }

        static Material GlassMaterial(Vector2 size, Color color, float radiusMm, int queue)
        {
            // 只缓存源材质，不缓存实例：实例是引擎对象，域重载后引用会失效变成品红。
            if (s_Glass == null) s_Glass = Resources.Load<Material>("UI/SpatialGlass");
            if (s_Glass == null) return MakeMaterial(color, queue);   // 缺材质时退回纯色面，不留粉红
            var m = new Material(s_Glass) { name = "M_Sp01Glass" };
            m.SetColor("_BaseColor", GlassColor(color));
            m.SetFloat("_CornerRadius", radiusMm);
            m.SetFloat("_BorderWidth", 1f);
            m.SetColor("_BorderColor", SpatialUiKit.GlassBorderColor);
            m.SetColor("_HighlightColor", SpatialUiKit.GlassHighlightColor);
            m.SetFloat("_HighlightHeight", 7f);
            m.SetFloat("_InnerGlow", SpatialUiKit.IsDark ? 0.12f : 0.16f);
            m.SetVector("_RectSize", new Vector4(size.x * 1000f, size.y * 1000f, 0f, 0f));
            m.renderQueue = queue;
            return m;
        }

        // 分级恢复 Cloud Crystal / Liquid Glass 空间通透感：
        // - Ghost 按钮保留低透明轻透态；
        // - 标准 Window / Control / Card 在暗场 ~0.86、亮场 ~0.88（保 WCAG ≥ 4.5:1 对比度）；
        // - 显式指定更高不透明度（如剪辑台高干扰区 0.93–0.94）时按调用方保留。
        internal static Color GlassColor(Color c)
        {
            if (c.a < 0.25f) return c;
            float target = c.a >= 0.929f ? c.a : (SpatialUiKit.IsDark ? Mathf.Min(c.a, 0.87f) : Mathf.Min(c.a, 0.89f));
            return new Color(c.r, c.g, c.b, Mathf.Clamp(target, 0.84f, 0.96f));
        }

        static Material LabelMaterial(TMPro.TMP_FontAsset font)
        {
            if (font == null || font.material == null) return null;
            if (s_LabelMat == null || s_LabelFont != font)
            {
                s_LabelFont = font;
                s_LabelMat = new Material(font.material) { name = "M_Sp01LabelSDF" };
                // 与 SpatialGlass (ZTest Always) 对齐：防止远景卡片落在 3D 道具后方时面板还在、文字却被深度剔除。
                var overlay = Shader.Find("TextMeshPro/Mobile/Distance Field Overlay");
                if (overlay != null) s_LabelMat.shader = overlay;
                s_LabelMat.renderQueue = 3120;
            }
            return s_LabelMat;
        }

        static Material MakeMaterial(Color color, int queue = 3110)
        {
            if (s_Shader == null)
            {
                s_Shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (s_Shader == null) s_Shader = Shader.Find("Unlit/Color");
            }
            var m = new Material(s_Shader) { name = "M_Sp01Rail" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            m.renderQueue = queue;
            return m;
        }

        static Mesh TriMesh()
        {
            if (s_Tri != null) return s_Tri;
            s_Tri = new Mesh { name = "Sp01RailTri" };
            s_Tri.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            s_Tri.uv = new[] { new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(0, 1) };
            s_Tri.triangles = new[] { 0, 2, 1 };
            s_Tri.RecalculateNormals();
            return s_Tri;
        }

        static Mesh QuadMesh()
        {
            if (s_Quad != null) return s_Quad;
            s_Quad = new Mesh { name = "Sp01RailQuad" };
            s_Quad.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            s_Quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            // 玻璃 shader 会乘顶点色；没有顶点色的网格会拿到默认色，显式给白最稳。
            s_Quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            s_Quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            s_Quad.RecalculateNormals();
            return s_Quad;
        }
    }
}
