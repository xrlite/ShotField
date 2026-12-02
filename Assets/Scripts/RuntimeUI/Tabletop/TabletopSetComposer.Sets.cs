using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 两套主题白模（2026-12-01 美术定版，纯 Box/Cylinder，0 贴图 0 Collider）：
    ///   MiniSet_Space 太空舱（最高点 1.200 本地 = 60.0 mm）
    ///   MiniSet_Cloud 云海山巅（最高点 1.180 本地 = 59.0 mm）
    /// 单位纪律：本地单位 = 5 cm（TabletopDirector.miniScale = 0.05），美术表的「本地尺寸」原样写进 localScale。
    /// Cylinder：Unity 原始体是「直径 1、高 2」，要「直径 D、厚 T」必须 localScale=(D, T/2, D) + rotX90，
    /// 漏掉 /2 厚度就翻倍。
    /// </summary>
    public sealed partial class TabletopSetComposer
    {
        // 2026-12-01 技术美术定版：原来三档 #23262B/#2E3238/#3A3E43 的 L* 只有 15.3/20.6/26.0，
        // 相邻对比 1.61:1 / 1.51:1，在 150 px 上就是同一块黑 —— 这是两轮白模"读不出面"的真正原因。
        // 现改为 5 档，相邻 L* 差 16.6 / 19.0 / 24.1 / 20.6（全部 ≥12，即 ≥2:1）。
        private static readonly Color C_Ink = new Color32(28, 26, 24, 255);      // #1C1A18  L*=9.4
        private static readonly Color C_Slate = new Color32(58, 62, 67, 255);    // #3A3E43  L*=26.0
        private static readonly Color C_Hull = new Color32(110, 106, 99, 255);   // #6E6A63  L*=45.0
        private static readonly Color C_Mid = new Color32(165, 169, 175, 255);   // #A5A9AF  L*=69.1
        private static readonly Color C_Paper = new Color32(232, 225, 210, 255); // #E8E1D2  L*=89.7
        private static readonly Color C_Gold = new Color32(201, 169, 97, 255);   // #C9A961  L*=70.6

        /// <summary>按需生成/取回主题套件根节点；首次生成后只切 SetActive。</summary>
        private GameObject EnsureSet(TabletopScope scope)
        {
            if (_root == null || scope == TabletopScope.Neutral || scope == TabletopScope.Interior
                || scope == TabletopScope.Street) return null;
            string setName = scope == TabletopScope.Space ? "MiniSet_Space" : "MiniSet_Cloud";
            var existing = _root.Find(setName);
            if (existing != null) return existing.gameObject;
            var go = new GameObject(setName);
            go.transform.SetParent(_root, false);
            // 与八角网格同一台面中心：美术那 20 件的表是相对「套件原点」的，所以只移套件根，不动每件 local。
            go.transform.localPosition = new Vector3(GridCenterX, 0f, GridCenterZ);
            go.SetActive(false);
            if (scope == TabletopScope.Space) BuildSpaceSet(go.transform);
            else BuildCloudSet(go.transform);
            BuiltCount++;
            return go;
        }

        private static void BuildSpaceSet(Transform s)
        {
            Box(s, "Space_FloorGrate", new Vector3(2.400f, 0.040f, 2.400f), new Vector3(0f, -0.020f, 0f), C_Ink);
            Cyl(s, "Space_HullRing_Front", 1.20f, 0.10f, new Vector3(0f, 0.600f, -0.720f), C_Hull, 0f, 0.40f, 0.50f);
            Cyl(s, "Space_HullRing_Rear", 1.00f, 0.10f, new Vector3(0f, 0.560f, 0.720f), C_Hull, 0f, 0.40f, 0.50f);
            // 原 0.060 厚是"纸墙"（投影面积≈0，侧看几乎不可见）→ 加厚到 0.180（本地，= 9 mm），仍是舱壁但读得出厚度。
            Box(s, "Space_Bulkhead", new Vector3(2.400f, 1.140f, 0.180f), new Vector3(0f, 0.570f, 1.170f), C_Slate);
            Cyl(s, "Space_Porthole", 0.46f, 0.05f, new Vector3(0.560f, 0.740f, 1.140f), C_Paper, 1.40f);
            Box(s, "Space_Console", new Vector3(0.900f, 0.260f, 0.400f), new Vector3(-0.700f, 0.130f, -0.100f), C_Slate);
            Box(s, "Space_ConsoleScreen", new Vector3(0.720f, 0.020f, 0.280f), new Vector3(-0.700f, 0.270f, -0.100f), C_Mid, 0.70f);
            Box(s, "Space_Locker", new Vector3(0.320f, 1.060f, 0.760f), new Vector3(1.020f, 0.530f, 0.180f), C_Hull);
            Box(s, "Space_FloorStrip", new Vector3(0.060f, 0.008f, 2.340f), new Vector3(0.620f, 0.004f, 0f), C_Paper, 0.80f);
            // Core 必须悬空（离地 0.420−0.075），这是"失重"的唯一暗示，不加台座。
            Box(s, "Space_EnergyCore", new Vector3(0.150f, 0.150f, 0.150f), new Vector3(0f, 0.420f, 0.050f), C_Gold, 1.60f, 0.40f, 0.60f, 45f);
        }

        private static void BuildCloudSet(Transform s)
        {
            // 主峰三段全同色 #23262B（纯剪影）；三档灰只给两侧山脊做纵深，不许给主峰分层。
            Box(s, "Cloud_PeakBase", new Vector3(0.860f, 0.400f, 0.860f), new Vector3(0f, 0.200f, 0.050f), C_Ink, 0f, 0f, 0.30f, 15f);
            Box(s, "Cloud_PeakMid", new Vector3(0.560f, 0.340f, 0.560f), new Vector3(0f, 0.530f, 0.050f), C_Ink, 0f, 0f, 0.30f, 33f);
            Box(s, "Cloud_PeakTip", new Vector3(0.300f, 0.320f, 0.300f), new Vector3(0f, 0.840f, 0.050f), C_Ink, 0f, 0f, 0.30f, 45f);
            Box(s, "Cloud_RidgeLeft", new Vector3(0.520f, 0.340f, 0.520f), new Vector3(-0.820f, 0.170f, -0.180f), C_Slate, 0f, 0f, 0.30f, 22f);
            Box(s, "Cloud_RidgeRight", new Vector3(0.460f, 0.260f, 0.460f), new Vector3(0.840f, 0.130f, 0.240f), C_Hull, 0f, 0f, 0.30f, 38f);
            // 2026-12-01 裁决：top 降到 ×0.22 会把云压暗，而"云海水平亮带"是这套场景三个认脸形之一。
            // → 两片云各挂**独立材质**（不与 MiniSet_Cloud 其它件共用），自发光只给 ×0.10：
            //   够把云从背景托出来，又不会做成"面片自发光顶爆"（上一轮 1.00:1 的病）。
            // 两片云的 20 L* 差（#E8E1D2 / #A5A9AF）必须保住——它比自发光有用。
            // 注意：这两件是**运行时材质实例**（`new Material` + 改名），不落盘、不生成 .mat 资产，
            // 各自只被 1 个 Renderer 引用。切态重建（EnsureSet 重新生成套件）时必须重新生成并重新赋名，
            // 将来若有人把它们改成静态资产引用，这里的按名回读会直接踩空。
            var seaNear = Box(s, "Cloud_SeaNear", new Vector3(1.720f, 0.160f, 1.060f), new Vector3(0f, 0.300f, -0.340f), C_Paper, 0.10f);
            var seaFar = Box(s, "Cloud_SeaFar", new Vector3(1.400f, 0.120f, 0.820f), new Vector3(0.080f, 0.440f, 0.520f), C_Mid, 0.10f);
            NameMaterial(seaNear, "MAT_TabletopSet_CloudSeaNear");
            NameMaterial(seaFar, "MAT_TabletopSet_CloudSeaFar");
            // 小件门槛：原 0.09 本地 = 4.5 mm ≈ 5.6 px，用户看不见 → 放大到 0.12 并挪到峰顶两侧保留"对峙"语义。
            Box(s, "Cloud_DuelistA", new Vector3(0.120f, 0.200f, 0.120f), new Vector3(-0.140f, 1.100f, 0.060f), C_Ink);
            Box(s, "Cloud_DuelistB", new Vector3(0.120f, 0.200f, 0.120f), new Vector3(0.140f, 1.100f, 0.060f), C_Ink);
            // 金日原来在 x=0.28，正落在主峰 ±0.43 的剪影里被自己挡死（2026-12-01 美术定位）。
            // 移到主峰右肩外侧：x 0.28→0.620、z 0.960→1.100、直径 0.62→0.40（顶部 0.880+0.02=0.90 本地方向不破 1.2 上限）。
            // ★ 金日的约束是**面积**（≤ 套件投影面积 8%，C6 光点专项），**不是亮度**。
            //   它是这套场景唯一的金色锚点，比云亮是对的（点比面亮）。下一个改它的人不要一看"比云亮"就去压亮度。
            Cyl(s, "Cloud_Sun", 0.40f, 0.06f, new Vector3(0.620f, 0.880f, 1.100f), C_Gold, 1.20f);
        }

        /// <summary>本地尺寸即 localScale；rotY 只给方形体用（云海山体靠转 15/22/33/38/45° 打散剪影）。</summary>
        private static GameObject Box(Transform root, string name, Vector3 size, Vector3 pos, Color color,
            float emission = 0f, float metallic = 0f, float smooth = 0.30f, float rotY = 0f)
            => CreatePiece(root, name, PrimitiveType.Cube, size, pos, color, emission, metallic, smooth,
                rotY == 0f ? Quaternion.identity : Quaternion.Euler(0f, rotY, 0f));

        /// <summary>Cylinder 原始体「直径 1、高 2」→ localScale=(D, T/2, D) + rotX90 才是「直径 D、厚 T、轴向 ±Z」。</summary>
        private static GameObject Cyl(Transform root, string name, float diameter, float thickness, Vector3 pos, Color color,
            float emission = 0f, float metallic = 0f, float smooth = 0.30f)
            => CreatePiece(root, name, PrimitiveType.Cylinder,
                new Vector3(diameter, thickness * 0.5f, diameter), pos, color, emission, metallic, smooth,
                Quaternion.Euler(90f, 0f, 0f));

        /// <summary>给运行时材质起可读名（每个 piece 本来就是独立实例，这里只是让它在回读里认得出）。</summary>
        private static void NameMaterial(GameObject go, string matName)
        {
            var r = go != null ? go.GetComponent<Renderer>() : null;
            if (r != null && r.sharedMaterial != null) r.sharedMaterial.name = matName;
        }

        private static GameObject CreatePiece(Transform root, string name, PrimitiveType type, Vector3 scale, Vector3 pos,
            Color color, float emission, float metallic, float smooth, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smooth);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (emission > 0f)
            {
                material.EnableKeyword("_EMISSION");
                if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", color * emission);
            }
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }
    }
}
