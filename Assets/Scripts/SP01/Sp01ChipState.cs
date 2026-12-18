// 按钮三态：静息 / 悬停（向前浮起）/ 按下（向里沉）。
//
// 口径与 SpatialUiKit 一致：差别先靠空间关系（浮起 / 沉下），颜色只做小幅跟随——
// 悬停不把控件变成另一个东西，金色只留给 Primary 与选中态的文字。
// 悬停来源：桌面/模拟器按鼠标位置求（Sp01PointerInput.HoveredId）；
// 设备端的空间指针目前没有悬停概念，真机前一律记 pending-真机，不宣称已验证。

using TMPro;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    internal sealed class Sp01ChipState : MonoBehaviour
    {
        public Sp01RailGfx.Emphasis emphasis = Sp01RailGfx.Emphasis.Secondary;
        public bool selected;
        public bool disabled;
        /// <summary>语义色覆盖（录制中用 Recording 红等）；空 = 按 emphasis 取色。</summary>
        [System.NonSerialized] public Color? tint;

        MeshRenderer m_Face, m_Pad;
        TextMeshPro m_Label;
        Vector3 m_Base;
        Sp01Piece m_Piece;
        int m_LastPadMode = -1;
        static Sp01PointerInput s_Input;

        void Awake()
        {
            if (!Application.isMobilePlatform) m_Face = GetComponentInChildren<MeshRenderer>();
            m_Label = GetComponentInChildren<TextMeshPro>();
            m_Base = transform.localPosition;
            m_Piece = GetComponent<Sp01Piece>();

        }

        void Update()
        {
            if (s_Input == null) s_Input = FindAnyObjectByType<Sp01PointerInput>();
            var m_Id = m_Piece ? m_Piece.pieceId : null;
            bool hover = !disabled && !string.IsNullOrEmpty(m_Id)
                         && s_Input != null && s_Input.HoveredId == m_Id;
            bool down = hover && s_Input != null && s_Input.PointerDown;
            // 面板 +Z 背向眼睛，所以「向前浮起」是负值、「向里沉」是正值。
            float z = down ? 0.003f : hover ? -0.006f : 0f;
            var pos = transform.localPosition; pos.z = m_Base.z + z; transform.localPosition = pos;
            if (m_Face != null && m_Face.sharedMaterial != null) SetColor(m_Face.sharedMaterial, Tone(hover, down));
            if (m_Label != null) m_Label.color = LabelColor();
            if (Application.isMobilePlatform) UpdatePadVisual();
        }

        /// <summary>设备端选中态（如设置中心白色胶囊）切换时，同步预导出 UIPlate 底板材质。</summary>
        void UpdatePadVisual()
        {
            if (m_Pad == null)
            {
                var pad = transform.Find("Hit_" + gameObject.name);
                if (pad != null) m_Pad = pad.GetComponent<MeshRenderer>();
                if (m_Pad == null) return;
            }
            int mode = disabled ? 3 : tint.HasValue ? 4
                : emphasis == Sp01RailGfx.Emphasis.Primary ? 1 : selected ? 2 : 0;
            if (mode == m_LastPadMode) return;
            m_LastPadMode = mode;
            var mat = Sp01RailGfx.UiPlateMaterial(Sp01NativeLabel.BackgroundFor(mode));
            if (mat == null) return;
            m_Pad.sharedMaterial = mat;
            Sp01DeviceMaterial.EnsureAssetMapped(mat);
        }

        Color Tone(bool hover, bool down)
        {
            if (disabled) return new Color(SpatialUiKit.Control.r, SpatialUiKit.Control.g, SpatialUiKit.Control.b, 0.45f);
            var rest = tint ?? Sp01RailGfx.EmphasisColor(emphasis, selected);
            if (down) return Scale(rest, 0.86f);
            if (hover) return emphasis == Sp01RailGfx.Emphasis.Primary ? Scale(rest, 1.06f) : SpatialUiKit.ControlHover;
            return rest;
        }

        Color LabelColor()
        {
            if (disabled) return SpatialUiKit.MistSilver;
            if (emphasis == Sp01RailGfx.Emphasis.Primary) return SpatialUiKit.GoldText;
            return selected ? SpatialUiKit.SelectedAccent : SpatialUiKit.TextPrimary;
        }

        static Color Scale(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

        static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
    }
}

