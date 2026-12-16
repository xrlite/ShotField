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

        public bool HasNative => native != null;

        /// <summary>按钮底色：0 普通 / 1 主操作 / 2 选中 / 3 禁用 / 4 录制中。深色影院玻璃风与亮色主题统一联动。</summary>
        public static Color BackgroundFor(int mode)
        {
            if (mode == 4) return SpatialUiKit.Recording;
            if (mode == 1) return SpatialUiKit.IsDark ? new Color(0.84f, 0.67f, 0.34f) : new Color(1f, .72f, .31f);
            if (SpatialUiKit.IsDark)
            {
                if (mode == 2) return new Color(0.30f, 0.27f, 0.20f);
                if (mode == 3) return new Color(0.14f, 0.15f, 0.18f);
                return new Color(0.16f, 0.18f, 0.22f);
            }
            if (mode == 2) return new Color(.95f, .88f, .70f);
            if (mode == 3) return new Color(.84f, .86f, .88f);
            return new Color(.94f, .96f, .97f);
        }

        public static Color TextFor(int mode)
        {
            if (mode == 4) return Color.white;
            if (mode == 1) return new Color(0.10f, 0.08f, 0.05f);
            if (SpatialUiKit.IsDark)
            {
                if (mode == 2) return new Color(0.95f, 0.84f, 0.54f);
                if (mode == 3) return new Color(0.50f, 0.53f, 0.58f);
                return new Color(0.95f, 0.94f, 0.91f);
            }
            return mode == 3 ? new Color(.45f, .48f, .52f) : new Color(.04f, .08f, .12f);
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
            native.TextColor = TextFor(0);
            native.BackgroundColor = BackgroundFor(0);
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
