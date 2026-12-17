// V5 空间交互共用图元：暗色影院玻璃卡片 / 标签 / 按钮 / 金色连线 / 颜色与文本工具。
// 全部复用 Sp01RailGfx、Sp01ChipState、Sp01DeviceMaterial 既有预导出与原生文本通道，
// 不新建材质体系、不使用材质属性块 / 全局 Shader 属性，满足 SpatialAdapter 6.3 限制。

using System.Collections.Generic;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public static class V5SpatialKit
    {
        public static readonly Color Gold = new Color32(201, 169, 97, 255);
        public static readonly Color GoldSoft = new Color(0.91f, 0.78f, 0.49f, 1f);
        public static readonly Color Muted = new Color(0.62f, 0.65f, 0.70f, 1f);
        public static readonly Color TextSoft = new Color(0.76f, 0.78f, 0.81f, 1f);
        public static readonly Color CardDark = new Color32(30, 33, 39, 236);
        public static readonly Color CardSelected = new Color32(50, 44, 33, 242);
        public static readonly Color CardWarm = new Color32(41, 37, 31, 236);

        /// <summary>节点类型 → 暗色影院玻璃底色（保持低饱和暗底，让文字与金线清晰）。</summary>
        public static Color KindColor(string kind, bool selected = false)
        {
            if (selected) return CardSelected;
            switch (kind)
            {
                case V5NodeKinds.Idea: return new Color32(44, 38, 29, 236);
                case V5NodeKinds.Script: return new Color32(32, 37, 45, 236);
                case V5NodeKinds.Subject: return new Color32(29, 42, 43, 236);
                case V5NodeKinds.Stage: return new Color32(31, 42, 35, 236);
                case V5NodeKinds.CameraShot: return new Color32(35, 33, 46, 236);
                case V5NodeKinds.RoughCut: return new Color32(45, 36, 31, 236);
                default: return CardDark;
            }
        }

        public static Color KindAccent(string kind)
        {
            switch (kind)
            {
                case V5NodeKinds.Idea: return new Color(0.92f, 0.76f, 0.42f, 1f);
                case V5NodeKinds.Script: return new Color(0.62f, 0.74f, 0.88f, 1f);
                case V5NodeKinds.Subject: return new Color(0.52f, 0.80f, 0.78f, 1f);
                case V5NodeKinds.Stage: return new Color(0.60f, 0.82f, 0.64f, 1f);
                case V5NodeKinds.CameraShot: return new Color(0.74f, 0.68f, 0.92f, 1f);
                case V5NodeKinds.RoughCut: return new Color(0.92f, 0.66f, 0.50f, 1f);
                default: return Gold;
            }
        }

        public static string KindLabel(string kind)
        {
            switch (kind)
            {
                case V5NodeKinds.Idea: return "创意";
                case V5NodeKinds.Script: return "剧本";
                case V5NodeKinds.Subject: return "主体";
                case V5NodeKinds.Stage: return "舞台";
                case V5NodeKinds.CameraShot: return "镜头";
                case V5NodeKinds.RoughCut: return "粗剪";
                default: return "节点";
            }
        }

        public static Color ParseColor(string hex, Color fallback)
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                string s = hex.Trim();
                if (!s.StartsWith("#")) s = "#" + s;
                if (ColorUtility.TryParseHtmlString(s, out var c)) return c;
            }
            return fallback;
        }

        public static string HexOf(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        public static Transform Head(Camera cam)
        {
            if (cam == null) return null;
            var proxy = Sp01UiAnchor.Of(cam);
            return proxy != null ? proxy : cam.transform;
        }

        /// <summary>创建暗色玻璃卡片根 + 面 + 可点击热区（Sp01Piece 走统一命令路由）。</summary>
        public static Transform CreateCard(Transform parent, string name, string pieceId, Vector2 size, Color fill,
            bool clickable = true, float radiusMm = SpatialUiKit.CornerCard)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            // 底板退到卡片子元素后方（局部 +Z 背向眼睛）：避免与按钮面同平面重叠，
            // 否则暗色玻璃底板会盖在亮香槟金主按钮上，把主按钮压成暗棕底导致深色字读不清。
            Sp01RailGfx.Plate("Face", go.transform, size, fill, 0.004f, radiusMm);
            if (clickable)
            {
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(size.x, size.y, 0.012f);
                var piece = go.AddComponent<Sp01Piece>();
                piece.pieceId = pieceId;
            }
            SetLayer(go, 5);
            return go.transform;
        }

        public static void SetCardColor(Transform card, Color fill)
        {
            if (card == null) return;
            var face = card.Find("Face");
            if (face == null) return;
            var mr = face.GetComponent<MeshRenderer>();
            if (mr == null) return;
            if (Application.isMobilePlatform)
            {
                mr.sharedMaterial = Sp01RailGfx.BlockMaterial(fill);
                return;
            }
            // 桌面/编辑器：玻璃材质是每张卡独立实例，只改受支持的 BaseColor。
            var mat = mr.sharedMaterial;
            if (mat == null) return;
            var c = Sp01RailGfx.GlassColor(fill);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
        }

        public static Transform AddLabel(Transform parent, string name, string text, float w, float h, float fontMm,
            Color color, TextAlignmentOptions align = TextAlignmentOptions.Center, float x = 0f, float y = 0f)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            Sp01RailGfx.Label(holder.transform, text, w, h, fontMm, color);
            var tmp = holder.GetComponentInChildren<TextMeshPro>(true);
            if (tmp != null)
            {
                tmp.alignment = align;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Ellipsis;
            }
            holder.transform.localPosition = new Vector3(x, y, -0.003f);
            SetLayer(holder, 5);
            return holder.transform;
        }

        public static Transform AddChip(Transform parent, string name, Vector3 pos, Vector2 size, string text,
            string pieceId, bool primary = false, bool selected = false, float radiusMm = -1f)
        {
            var chip = Sp01RailGfx.Chip(parent, name, pos, size, text, pieceId, Sp01RailGfx.Role.Caption,
                primary ? Sp01RailGfx.Emphasis.Primary : Sp01RailGfx.Emphasis.Secondary, selected, radiusMm);
            if (chip != null)
            {
                SetLayer(chip.gameObject, 5);
                var st = chip.GetComponent<Sp01ChipState>();
                if (st != null) st.selected = selected;
            }
            return chip;
        }

        public static TextMeshPro LabelOf(Transform chip)
        {
            if (chip == null) return null;
            return chip.GetComponentInChildren<TextMeshPro>(true);
        }

        public static LineRenderer CreateLine(Transform parent, string name, Color color, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.numCapVertices = 2;
            lr.numCornerVertices = 2;
            lr.alignment = LineAlignment.View;
            lr.textureMode = LineTextureMode.Stretch;
            lr.sharedMaterial = Sp01RailGfx.BlockMaterial(color);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            SetLayer(go, 5);
            return lr;
        }

        public static void SetLine(LineRenderer lr, Vector3 a, Vector3 b)
        {
            if (lr == null) return;
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
        }

        public static void SetLineColor(LineRenderer lr, Color color)
        {
            if (lr == null) return;
            var mat = Sp01RailGfx.BlockMaterial(color);
            if (mat != null) lr.sharedMaterial = mat;
        }

        public static void SetLayer(GameObject go, int layer)
        {
            if (go == null) return;
            var all = go.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null) all[i].gameObject.layer = layer;
        }

        public static void EnsureDeviceRegistered(GameObject go)
        {
            if (go == null || !Application.isMobilePlatform) return;
            var all = go.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null) Sp01DeviceRegister.Ensure(all[i].gameObject);
        }

        public static string Shorten(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length <= maxChars) return s;
            return s.Substring(0, Mathf.Max(1, maxChars - 1)) + "…";
        }

        public static void DestroyChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var c = parent.GetChild(i);
                if (c != null) Object.Destroy(c.gameObject);
            }
        }
    }
}
