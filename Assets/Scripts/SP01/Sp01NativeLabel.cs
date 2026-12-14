using ByteDance.PICO.SpatialAdapter.Component;
using TMPro;
using UnityEngine;

namespace ShotField.SP01
{
    // Keep the existing TMP data binding; the device draws its own text and backing.
    public sealed class Sp01NativeLabel : MonoBehaviour
    {
        TextMeshPro source;
        SpatialAdapterNativeText native;
        string last;
        int lastMode = -1;

        public void Bind(TextMeshPro text, float width, float height, float size)
        {
            source = text;
            source.gameObject.SetActive(false);
            native = gameObject.AddComponent<SpatialAdapterNativeText>();
            native.BackgroundSize = new Vector2(Mathf.Max(0.04f, width), Mathf.Max(0.025f, height));
            native.TextSize = Mathf.Clamp(Mathf.RoundToInt(size * 1.55f), 18, 44);
            native.Justification = TextJustification.Center;
            native.TextColor = new Color(.04f,.08f,.12f);
            native.BackgroundColor = new Color(.94f,.96f,.97f);
            native.Text = last = text.text;
        }

        void LateUpdate()
        {
            if (!source || !native) return;
            if (source.text != last) native.Text = last = source.text;
            var chip = GetComponent<Sp01ChipState>();
            int mode = chip == null ? 0 : chip.disabled ? 3 : chip.emphasis == Sp01RailGfx.Emphasis.Primary ? 1 : chip.selected ? 2 : 0;
            if (lastMode == mode) return;
            lastMode = mode;
            native.BackgroundColor = mode == 1 ? new Color(1f, .72f, .31f)
                : mode == 2 ? new Color(.95f, .88f, .70f)
                : mode == 3 ? new Color(.84f, .86f, .88f)
                : new Color(.94f, .96f, .97f);
            native.TextColor = mode == 3 ? new Color(.45f, .48f, .52f) : new Color(.04f, .08f, .12f);
        }
    }
}
