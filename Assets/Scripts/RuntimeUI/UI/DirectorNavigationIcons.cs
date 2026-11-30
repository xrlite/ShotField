using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    internal static class DirectorNavigationIcons
    {
        private static readonly Sprite[] Sprites = new Sprite[6];

        public static RectTransform Attach(Transform parent, int index)
        {
            var go = new GameObject("SolidIcon", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = Vector2.one * ShotFieldUI.IconPixels;
            var image = go.GetComponent<Image>();
            image.sprite = Sprites[index] ??= Draw(index);
            image.color = ShotFieldUI.Ivory;
            image.raycastTarget = false;
            return rect;
        }

        private static Sprite Draw(int index)
        {
            int size = ShotFieldUI.IconPixels;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (IsFilled(index, x, y)) pixels[y * size + x] = new Color32(242, 239, 233, 255);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, size);
        }

        private static bool IsFilled(int index, int x, int y)
        {
            int a = x - 12, b = y - 12;
            int r2 = a * a + b * b;
            return index switch
            {
                0 => x is >= 5 and <= 18 && y is >= 3 and <= 20 &&
                    (y < 16 || x < 15 || x + y <= 32) &&
                    !(x is >= 8 and <= 15 && y is 8 or 11 or 14),
                1 => x is >= 3 and <= 20 && y is >= 4 and <= 16 &&
                    (y <= 8 || x is >= 6 and <= 17 || (x >= 14 && y < 14)),
                2 => x is >= 3 and <= 15 && y is >= 6 and <= 17 ||
                    x is >= 16 and <= 20 && Mathf.Abs(y - 12) <= x - 14,
                3 => x is >= 3 and <= 20 && (y is >= 4 and <= 8 ||
                    y is >= 11 and <= 15 && (x < 10 || x > 12) || y is >= 18 and <= 20),
                4 => x is >= 4 and <= 19 && y is >= 4 and <= 10 ||
                    y is >= 10 and <= 20 && (Mathf.Abs(a) <= 2 || y <= 15 && Mathf.Abs(a) + y < 19),
                _ => r2 is >= 13 and <= 53 ||
                    r2 is > 53 and <= 94 &&
                    (Mathf.Abs(a) <= 2 || Mathf.Abs(b) <= 2 || Mathf.Abs(Mathf.Abs(a) - Mathf.Abs(b)) <= 2)
            };
        }
    }
}
