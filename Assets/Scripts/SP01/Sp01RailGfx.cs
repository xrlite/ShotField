// SP01 世界空间 UI 的唯一图元出口：云晶玻璃表面 + 贴图面 + 文字 + 统一按钮。
//
// 设计系统与 SpatialUiKit 同源，不另立一套：
//   · 表面用同一支 SpatialGlass shader（圆角 / 描边 / 顶高光 / 内发光一次完成）；
//   · 颜色与字号直接取 SpatialUiKit 令牌（Window / Card / Control / Gold / TextPrimary / 语义色）；
//   · 按钮三态（静息 / 悬停浮起 / 按下沉下）由 Sp01ChipState 驱动，与 Canvas 侧同一套口径。
//
// 尺寸口径：世界单位是米，令牌里的 px 当毫米用（1px = 1mm），字号与圆角可以直接传令牌值。
// 玻璃 shader 不采样贴图，所以缩略图与预览仍走 URP Unlit 的 Quad。

using TMPro;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    internal static partial class Sp01RailGfx
    {
        static Mesh s_Quad;
        static Mesh s_Tri;
        static Shader s_Shader;
        static Material s_Glass;

        public enum Role { Title, Section, Body, Subtitle, Control, Caption }
        public enum Emphasis { Primary, Secondary, Ghost }

        /// <summary>令牌字号（px = mm）。</summary>
        public static float Font(Role role)
        {
            switch (role)
            {
                case Role.Title: return SpatialUiKit.Title;
                case Role.Section: return SpatialUiKit.Section;
                case Role.Body: return SpatialUiKit.Body;
                case Role.Subtitle: return SpatialUiKit.Subtitle;
                case Role.Control: return SpatialUiKit.Control22;
                default: return SpatialUiKit.Caption;
            }
        }

        /// <summary>云晶玻璃表面：圆角、描边、顶高光、内发光由 shader 一次完成。radiusMm 取令牌圆角。</summary>
        public static Transform Plate(string name, Transform parent, Vector2 size, Color color, float z, float radiusMm)
        {
            if (Application.isMobilePlatform)
            {
                var block = SpawnBlock(name, parent, size, color, z, 0.004f);
                if (block != null) return block;
            }
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = QuadMesh();
            var mr = go.GetComponent<MeshRenderer>();
            // 底板（z>0，在内容后面）排到 2800，内容面 2900，TMP 字 3000：
            // 透明队列同序号时按「到相机的距离」排序，大底板的中心比偏在一侧的缩略图更近，
            // 底板会把缩略图盖掉——所以底板必须靠序号保证先画。
            mr.sharedMaterial = GlassMaterial(size, color, radiusMm, z > 0.001f ? 2800 : 2900);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
        }

        /// <summary>改玻璃面尺寸：缩放与 shader 的 _RectSize 必须一起改，否则圆角会被拉伸。</summary>
        public static void Resize(Transform plate, Vector2 size)
        {
            if (plate == null) return;
            float zScale = plate.localScale.z > 1e-4f ? plate.localScale.z : 1f;
            plate.localScale = new Vector3(size.x, size.y, zScale);
            var mr = plate.GetComponent<MeshRenderer>();
            var m = mr != null ? mr.sharedMaterial : null;
            if (m != null && m.HasProperty("_RectSize"))
                m.SetVector("_RectSize", new Vector4(size.x * 1000f, size.y * 1000f, 0f, 0f));
        }

        /// <summary>纯色面（缩略图槽位、进度条底等不需要玻璃的地方）。</summary>
        public static Transform Quad(string name, Transform parent, Vector2 size, Color color, float z)
        {
            if (Application.isMobilePlatform)
            {
                var block = SpawnBlock(name, parent, size, color, z, 0.004f);
                if (block != null) return block;
            }
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = QuadMesh();
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = MakeMaterial(color);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
        }

        public static Transform Quad(string name, Transform parent, Vector2 size, Texture tex, float z)
        {
            var t = Quad(name, parent, size, Color.white, z);
            var m = t.GetComponent<MeshRenderer>().sharedMaterial;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            return t;
        }

        /// <summary>文字：按令牌档位给字号（也可以直接给毫米数）。</summary>
        public static void Label(Transform parent, string text, float w, float h, Role role, Color? color = null)
            => Label(parent, text, w, h, Font(role), color);

        public static void Label(Transform parent, string text, float w, float h, float fontMm, Color? color = null)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshPro));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshPro>();
            tmp.font = Resources.Load<TMP_FontAsset>("Fonts/ShotFieldSansSC SDF");
            tmp.text = text;
            tmp.fontSize = fontMm;
            tmp.color = color ?? SpatialUiKit.TextPrimary;
            tmp.alignment = TextAlignmentOptions.Center;
            // 字号直接按 rect 单位给（调用方按面板高度的比例传），
            // 不用 autoSizing：它在世界空间 TMP 上会把字压到看不清。
            tmp.enableAutoSizing = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(w * 100f, h * 100f);
            // 父级 Quad 的 localScale 就是它的世界尺寸，这里必须把它除掉，
            // 否则字跟着缩到几毫米——之前审片条不可读就是这么来的。
            var p = parent.localScale;
            go.transform.localScale = new Vector3(
                0.01f / Mathf.Max(1e-4f, p.x), 0.01f / Mathf.Max(1e-4f, p.y), 1f);
            go.transform.localPosition = new Vector3(0f, 0f, -0.006f);
            if (Application.isMobilePlatform)
                parent.gameObject.AddComponent<Sp01NativeLabel>().Bind(tmp, w, h, fontMm);
        }

        /// <summary>统一按钮：玻璃面 + 文字 + 热区 + 三态。Primary 全页只应有一个（金色只给重点）。</summary>
        public static Transform Chip(Transform parent, string name, Vector3 pos, Vector2 size, string text,
            string id, Role role = Role.Control, Emphasis emphasis = Emphasis.Secondary, bool selected = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            if (Application.isMobilePlatform) go.SetActive(false);
            else Plate("Face", go.transform, size, EmphasisColor(emphasis, selected), 0f, SpatialUiKit.CornerControl);
            Label(go.transform, text, size.x, size.y, role,
                  emphasis == Emphasis.Primary ? SpatialUiKit.GoldText
                  : selected ? SpatialUiKit.SelectedAccent : SpatialUiKit.TextPrimary);
            if (!Application.isMobilePlatform)
            {
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(size.x, size.y, 0.012f);
            }
            if (!string.IsNullOrEmpty(id)) go.AddComponent<Sp01Piece>().pieceId = id;
            var state = go.AddComponent<Sp01ChipState>();
            state.emphasis = emphasis;
            state.selected = selected;
            if (Application.isMobilePlatform)
            {
                var padPrefab = Resources.Load<GameObject>("UI/ModelBlock173C43");
                if (padPrefab != null)
                {
                    var pad = Object.Instantiate(padPrefab, go.transform, false);
                    pad.name = "Hit_" + name;
                    pad.transform.localPosition = Vector3.forward * .002f;
                    pad.transform.localScale = new Vector3(size.x, size.y, .006f);
                    var pcol = pad.GetComponent<BoxCollider>();
                    if (pcol != null)
                    {
                        pcol.enabled = true;
                        pcol.size = new Vector3(1f, 1f, 2.5f);
                    }
                    pad.AddComponent<ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterHoverEffect>();
                }
                else
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.size = new Vector3(size.x, size.y, 0.012f);
                }
                go.SetActive(true);
            }
            return go.transform;
        }

        public static Color EmphasisColor(Emphasis emphasis, bool selected)
        {
            if (selected) return SpatialUiKit.SelectedFill;
            switch (emphasis)
            {
                case Emphasis.Primary: return SpatialUiKit.Gold;
                case Emphasis.Ghost: return new Color(1f, 1f, 1f, 0.05f);
                default: return SpatialUiKit.Control;
            }
        }

        public static Transform Triangle(string name, Transform parent, float w, float h, Color color, float z)
        {
            if (Application.isMobilePlatform)
            {
                var block = SpawnBlock(name, parent, new Vector2(w, h), color, z, 0.004f);
                if (block != null) return block;
            }
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = TriMesh();
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = MakeMaterial(color);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.localScale = new Vector3(w, h, 1f);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
        }
    }
}

