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
        public static readonly Color Gold = new Color32(10, 132, 255, 255);
        public static readonly Color GoldSoft = new Color32(86, 170, 255, 255);
        public static readonly Color Muted = new Color32(168, 168, 178, 255);
        public static readonly Color TextSoft = new Color32(206, 206, 214, 255);
        public static readonly Color CardDark = new Color32(28, 28, 30, 232);
        public static readonly Color CardSelected = new Color32(58, 58, 60, 232);
        public static readonly Color CardWarm = new Color32(44, 44, 46, 204);
        public static readonly Color Card = SpatialUiKit.Card;

        /// <summary>节点类型 → 冷银石墨玻璃底色（深灰分层，与设备端 UIPlate 池一致）。</summary>
        public static Color KindColor(string kind, bool selected = false)
        {
            if (selected) return CardSelected;
            switch (kind)
            {
                case V5NodeKinds.Idea: return new Color32(44, 44, 46, 218);
                case V5NodeKinds.Script: return new Color32(38, 38, 40, 218);
                case V5NodeKinds.Subject: return new Color32(48, 48, 50, 218);
                case V5NodeKinds.Stage: return new Color32(40, 40, 42, 218);
                case V5NodeKinds.CameraShot: return new Color32(52, 52, 54, 218);
                case V5NodeKinds.RoughCut: return new Color32(58, 58, 60, 218);
                default: return CardDark;
            }
        }

        /// <summary>节点强调条 → 星河蓝 / 冷银白 / 中性灰层级。</summary>
        public static Color KindAccent(string kind)
        {
            switch (kind)
            {
                case V5NodeKinds.Idea: return Gold;
                case V5NodeKinds.Script: return TextSoft;
                case V5NodeKinds.Subject: return GoldSoft;
                case V5NodeKinds.Stage: return Muted;
                case V5NodeKinds.CameraShot: return Gold;
                case V5NodeKinds.RoughCut: return TextSoft;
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
                var uiMat = Sp01RailGfx.UiPlateMaterial(fill);
                if (uiMat != null) mr.sharedMaterial = uiMat;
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

        public static void Icon(Transform parent, string key, float x, float y, float size) =>
            V5RailArtwork.Place(parent, key, new Vector2(x, y), new Vector2(size, size));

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

        // SpatialAdapter 6.3.0 不支持 LineRenderer：连线统一改为预导出 ModelBlock 块拼成的 V5SpatialLine。
        public static V5SpatialLine CreateLine(Transform parent, string name, Color color, float width)
        {
            return V5SpatialLine.Create(parent, name, color, width);
        }

        public static void SetLine(V5SpatialLine line, Vector3 a, Vector3 b)
        {
            if (line != null) line.SetSegment(a, b);
        }

        public static void SetLineColor(V5SpatialLine line, Color color)
        {
            if (line != null) line.SetColor(color);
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
