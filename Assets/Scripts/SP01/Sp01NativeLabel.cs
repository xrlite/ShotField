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

        /// <summary>按钮底色：0 普通 / 1 主操作 / 2 选中 / 3 禁用 / 4 录制中。垫片材质与原生文字共用这一份。</summary>
        public static Color BackgroundFor(int mode) => mode == 4 ? SpatialUiKit.Recording
            : mode == 1 ? new Color(1f, .72f, .31f)
            : mode == 2 ? new Color(.95f, .88f, .70f)
            : mode == 3 ? new Color(.84f, .86f, .88f)
            : new Color(.94f, .96f, .97f);

        public static Color TextFor(int mode) => mode == 4 ? Color.white
            : mode == 3 ? new Color(.45f, .48f, .52f) : new Color(.04f, .08f, .12f);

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
            native.TextSize = Mathf.Clamp(Mathf.RoundToInt(size * 1.55f), 18, 44);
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
            if (source.text != last) native.Text = last = source.text;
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
