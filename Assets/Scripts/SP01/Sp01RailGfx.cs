// SP01 世界空间 UI 的唯一图元出口：云晶玻璃表面 + 贴图面 + 文字 + 统一按钮。
//
// 设计系统与 SpatialUiKit 同源，不另立一套：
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
            int queue = z > 0.003f ? 3100 : (z > 0.001f ? 3105 : 3110);
            mr.sharedMaterial = GlassMaterial(size, color, radiusMm, queue);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
        }
        /// <summary>改玻璃面尺寸：缩放与 shader 的 _RectSize / _CornerRadius 必须一起改，否则圆角会被拉伸。</summary>
        public static void Resize(Transform plate, Vector2 size, float radiusMm = -1f)
        {
            if (plate == null) return;
            float zScale = plate.localScale.z > 1e-4f ? plate.localScale.z : 1f;
            plate.localScale = new Vector3(size.x, size.y, zScale);
            var mr = plate.GetComponent<MeshRenderer>();
            var m = mr != null ? mr.sharedMaterial : null;
            if (m != null && m.HasProperty("_RectSize"))
                m.SetVector("_RectSize", new Vector4(size.x * 1000f, size.y * 1000f, 0f, 0f));
            if (m != null && radiusMm >= 0f && m.HasProperty("_CornerRadius"))
                m.SetFloat("_CornerRadius", radiusMm);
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
            int queue = z <= -0.0015f ? 3115 : (z > 0.001f ? 3105 : 3110);
            mr.sharedMaterial = MakeMaterial(color, queue);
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
            // Register the transform while active. An inactive first child leaves a text-only
            // holder at its parent's origin on SpatialAdapter. TMP is data only on the device.
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshPro));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshPro>();
            if (!Application.isMobilePlatform)
            {
                var font = Resources.Load<TMP_FontAsset>("Fonts/ShotFieldSansSC SDF");
                tmp.font = font;
                var lm = LabelMaterial(font);
                if (lm != null) tmp.fontSharedMaterial = lm;
            }
            tmp.text = text;
            tmp.fontSize = fontMm;
            tmp.color = color ?? SpatialUiKit.TextPrimary;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMax = fontMm;
            tmp.fontSizeMin = Mathf.Max(9f, fontMm * 0.50f);
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            float padX = Mathf.Min(0.018f, w * 0.12f);
            float padY = Mathf.Min(0.008f, h * 0.14f);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(Mathf.Max(0.02f, w - padX) * 100f, Mathf.Max(0.016f, h - padY) * 100f);
            var p = parent.localScale;
            go.transform.localScale = new Vector3(
                0.01f / Mathf.Max(1e-4f, p.x), 0.01f / Mathf.Max(1e-4f, p.y), 1f);
            go.transform.localPosition = new Vector3(0f, 0f, -0.006f);
            if (Application.isMobilePlatform)
            {
                bool dock = parent.parent && parent.parent.name == "[V5HighFreqBar]";
                // 原生文字必须挂在父节点本身：AddLabel 会先建文字再移动 holder，
                // 若挂到新建子节点，holder 移动时设备端文字不会跟随，标题与按钮标签会错位。
                var host = parent;
                if (dock)
                {
                    host = new GameObject("DockCaption").transform;
                    host.gameObject.layer = parent.gameObject.layer;
                    host.SetParent(parent, false);
                    host.localPosition = new Vector3(0, -.021f, -.004f);
                }
                host.gameObject.AddComponent<Sp01NativeLabel>().Bind(tmp, w, dock ? .031f : h, fontMm);
            }
        }
        /// <summary>统一按钮：玻璃面 + 文字 + 热区 + 三态。Primary 全页只应有一个（金色只给重点）。</summary>
        public static Transform Chip(Transform parent, string name, Vector3 pos, Vector2 size, string text,
            string id, Role role = Role.Control, Emphasis emphasis = Emphasis.Secondary, bool selected = false,
            float radiusMm = -1f, bool syncPad = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            // 设备端不能先失活再补子物体：SDK 只在父级 tracker 的 OnTransformChildrenChanged 里登记新子物体，
            // 失活父级下建出来的垫片与文字不会再被补登记（v03 实测按钮整块消失）。全程保持激活。
            if (Application.isMobilePlatform)
            {
                Color background = Sp01NativeLabel.BackgroundFor(emphasis == Emphasis.Primary ? 1 : selected ? 2 : 0);
                var hit = syncPad ? MonitorFace("Hit_" + name, go.transform, size, background, .006f, true) : null;
                if (hit) hit.gameObject.AddComponent<ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterHoverEffect>();
                else SpawnPad(go.transform, name, size, background);
            }
            else Plate("Face", go.transform, size, EmphasisColor(emphasis, selected), 0f,
                       radiusMm >= 0f ? radiusMm : SpatialUiKit.CornerControl);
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
            return go.transform;
        }

        // 设备端垫片：热区 + 预导出 UI 底板。压在原生文字之后（本地 +z），文字背景正常时它被完全盖住；
        // 原生文字万一没登记上，至少按钮本体还看得见、点得到。用 Unlit UI 底板池，不受设备端灯光曝光影响。
        internal static Transform MonitorFace(string name, Transform parent, Vector2 size,
            Color color, float z, bool hit = false)
        {
            // A late-created monitor can reuse a mapped Unlit material and the same unit mesh
            // for every line/face. No prefab instance or custom shader needs to be resolved.
            var material = UiPlateMaterial(color);
            if (!material || !Sp01DeviceMaterial.EnsureAssetMapped(material)) return null;
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.layer = 5;
            go.GetComponent<MeshFilter>().sharedMesh = QuadMesh();
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (hit)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0f, -3f);
                box.size = new Vector3(1f, 1f, 7.5f);
            }
            go.transform.localScale = new Vector3(size.x, size.y, hit ? .002f : .004f);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            go.transform.SetParent(parent, false);
            Sp01DeviceMesh.Attach(go);
            return go.transform;
        }

        internal static void SpawnPad(Transform chip, string name, Vector2 size, Color background)
        {
            string hex = NearestUiPlateHex(background);
            var padPrefab = Resources.Load<GameObject>("UI/UIPlate" + hex)
                ?? Resources.Load<GameObject>("UI/UIPlate1C1C1E")
                ?? Resources.Load<GameObject>("UI/ModelBlock173C43");
            if (padPrefab == null)
            {
                var box = chip.gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(size.x, size.y, 0.012f);
                return;
            }
            var pad = Object.Instantiate(padPrefab, chip, false);
            pad.name = "Hit_" + name;
            pad.transform.localPosition = Vector3.forward * .006f; // Keep the hit mesh behind native text.
            pad.transform.localScale = new Vector3(size.x, size.y, .002f);
            var pcol = pad.GetComponent<BoxCollider>();
            if (pcol != null)
            {
                pcol.enabled = true;
                pcol.center = new Vector3(0f, 0f, -3f);
                pcol.size = new Vector3(1f, 1f, 7.5f);
            }
            var mr = pad.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                var mat = UiPlateMaterial(background);
                if (mat != null) mr.sharedMaterial = mat;
                if (mr.sharedMaterial != null) Sp01DeviceMaterial.EnsureAssetMapped(mr.sharedMaterial);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            pad.AddComponent<ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterHoverEffect>();
        }
        public static Color EmphasisColor(Emphasis emphasis, bool selected)
        {
            if (selected) return GlassColor(SpatialUiKit.SelectedFill);
            switch (emphasis)
            {
                case Emphasis.Primary: return SpatialUiKit.Gold;
                case Emphasis.Ghost: return SpatialUiKit.IsDark
                    ? new Color(1f, 1f, 1f, 0.08f)
                    : new Color(0.18f, 0.20f, 0.23f, 0.08f);
                default: return GlassColor(SpatialUiKit.Control);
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
