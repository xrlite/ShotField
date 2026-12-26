using ByteDance.PICO.SpatialAdapter.Component;
using TMPro;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    // Keep the existing TMP data binding; the device draws its own text and backing.
    //
    // 设备端要点：SDK 的原生文字只在 OnEnable 里登记一次，那一刻物体还没被 tracker 登记就报一条 error 且永不重试
    // （按钮因此整块消失）。所以这里等登记完再挂组件，登记不上就每帧补一次登记。
    public sealed class Sp01NativeLabel : MonoBehaviour
    {
        TextMeshPro source;
        SpatialAdapterNativeText native;
        string last;
        int lastMode = -1;
        float width, height, size;
        int budget = 300;
        bool interactive;
        Color lastTextColor;

        public bool HasNative => native != null;

        /// <summary>按钮底色：0 普通 / 1 主操作 / 2 选中 / 3 禁用 / 4 录制中。冷银石墨 + 星河蓝主按钮 + 影院红。</summary>
        public static Color BackgroundFor(int mode)
        {
            if (mode == 4) return SpatialUiKit.Recording;
            if (mode == 1) return SpatialUiKit.Accent;
            if (SpatialUiKit.IsDark)
            {
                if (mode == 2) return SpatialUiKit.SelectedFill;
                if (mode == 3) return new Color32(44, 44, 46, 255);
                return new Color32(58, 58, 60, 255);
            }
            if (mode == 2) return new Color(.95f, .88f, .70f);
            if (mode == 3) return new Color(.84f, .86f, .88f);
            return new Color(.94f, .96f, .97f);
        }

        public static Color TextFor(int mode)
        {
            if (mode == 4) return new Color32(245, 245, 247, 255);
            if (mode == 1) return new Color32(245, 245, 247, 255);
            if (SpatialUiKit.IsDark)
            {
                if (mode == 2) return SpatialUiKit.SelectedAccent;
                if (mode == 3) return new Color32(120, 120, 128, 255);
                return SpatialUiKit.TextPrimary;
            }
            if (mode == 2) return new Color(.08f, .07f, .05f);
            return mode == 3 ? new Color(.45f, .48f, .52f) : new Color(.08f, .08f, .10f);
        }

        static int FitTextSize(string text, float w, float h, float baseMm)
        {
            int target = Mathf.Clamp(Mathf.RoundToInt(baseMm * 1.45f), 12, 42);
            if (string.IsNullOrEmpty(text)) return target;
            float maxUnits = 1f;
            int lineCount = 1;
            float curUnits = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\n') { if (curUnits > maxUnits) maxUnits = curUnits; curUnits = 0f; lineCount++; continue; }
                curUnits += ch > 127 ? 1.0f : 0.56f;
            }
            if (curUnits > maxUnits) maxUnits = curUnits;
            // SpatialAdapterNativeText 约 1 TextSize ≈ 0.00095m 单字宽（含字距）；预留 18% 左右边距防溢出。
            float usableW = Mathf.Max(0.032f, w * 0.82f);
            float usableH = Mathf.Max(0.020f, h * 0.84f);
            int maxByW = Mathf.FloorToInt(usableW / Mathf.Max(0.001f, maxUnits * 0.00098f));
            int maxByH = Mathf.FloorToInt(usableH / Mathf.Max(0.001f, lineCount * 0.00125f));
            return Mathf.Clamp(Mathf.Min(target, Mathf.Min(maxByW, maxByH)), 12, 42);
        }

        public void Bind(TextMeshPro text, float w, float h, float sizeMm)
        {
            source = text;
            source.gameObject.SetActive(false);
            width = w; height = h; size = sizeMm;
            last = text.text;
            lastTextColor = text.color;
            var piece = GetComponent<Sp01Piece>();
            // 只有真正可点击的按钮才垫实心底板；标题/副标题等展示文字走透明背景，避免设备端出现“一排灰砖块”。
            interactive = GetComponent<Sp01ChipState>() != null
                || (piece != null && !string.IsNullOrEmpty(piece.pieceId)
                    && (piece.pieceId.StartsWith("ACT_") || piece.pieceId.StartsWith("Btn_") || piece.pieceId.StartsWith("Nav_")));
            TryCreate();
        }

        void TryCreate()
        {
            if (native != null || !gameObject.activeInHierarchy) return;
            if (budget-- <= 0) return;
            if (!Sp01DeviceRegister.Ensure(gameObject)) return;
            native = gameObject.AddComponent<SpatialAdapterNativeText>();
            native.BackgroundSize = new Vector2(Mathf.Max(0.04f, width), Mathf.Max(0.025f, height));
            native.TextSize = FitTextSize(last, width, height, size);
            native.Justification = TextJustification.Center;
            native.TextColor = interactive ? TextFor(0) : lastTextColor;
            native.BackgroundColor = interactive ? BackgroundFor(0) : new Color(0f, 0f, 0f, 0f);
            native.Text = last;
            lastMode = -1;
        }

        void Update()
        {
            if (native == null) TryCreate();
        }

        void LateUpdate()
        {
            if (!source || !native) return;
            if (source.text != last)
            {
                last = source.text;
                native.TextSize = FitTextSize(last, width, height, size);
                native.Text = last;
            }
            if (!interactive)
            {
                if (!Mathf.Approximately(lastTextColor.r, source.color.r)
                    || !Mathf.Approximately(lastTextColor.g, source.color.g)
                    || !Mathf.Approximately(lastTextColor.b, source.color.b)
                    || !Mathf.Approximately(lastTextColor.a, source.color.a))
                {
                    lastTextColor = source.color;
                    native.TextColor = lastTextColor;
                }
                return;
            }
            var chip = GetComponent<Sp01ChipState>();
            int mode = chip == null ? 0
                : chip.disabled ? 3
                : chip.tint.HasValue ? 4
                : chip.emphasis == Sp01RailGfx.Emphasis.Primary ? 1
                : chip.selected ? 2 : 0;
            if (lastMode == mode) return;
            lastMode = mode;
            native.BackgroundColor = BackgroundFor(mode);
            native.TextColor = TextFor(mode);
        }
    }
}
