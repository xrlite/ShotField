using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>代码构建 UI 的统一自适应云晶玻璃入口；圆角、边框、高光由 shader 一次完成。</summary>
    public static class SpatialGlass
    {
        private const string ResourcePath = "UI/SpatialGlass";
        private static Material _source;

        public static Material Apply(Image image, Color color, float radius = 32f)
        {
            if (image == null) return null;
            // 设备端：SpatialGlass 着色器导不进 SpatialAdapter 后端，Image 挂上它就是一块棋盘格
            // （2026-12-15 模拟器实测：监视器卡底板整圈棋盘格）。退回纯色 Image，圆角与高光在设备上本就不画。
            if (Application.isMobilePlatform)
            {
                image.material = null;
                image.color = color;
                return null;
            }
            if (_source == null) _source = Resources.Load<Material>(ResourcePath);
            if (_source == null)
            {
                Debug.LogWarning("[SpatialGlass] 缺少 Resources/UI/SpatialGlass.mat，回退 Image 原色");
                image.color = color;
                return null;
            }

            var binder = image.GetComponent<SpatialGlassBinder>();
            var material = binder != null && binder.Material != null ? binder.Material : new Material(_source);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_CornerRadius", radius);
            material.SetFloat("_BorderWidth", 1f);
            material.SetColor("_BorderColor", SpatialUiKit.GlassBorderColor);
            material.SetColor("_HighlightColor", SpatialUiKit.GlassHighlightColor);
            material.SetFloat("_HighlightHeight", 10f);
            material.SetFloat("_InnerGlow", SpatialUiKit.IsDark ? 0.14f : 0.18f);
            material.SetVector("_RectSize", new Vector4(image.rectTransform.rect.width,
                image.rectTransform.rect.height, 0f, 0f));
            image.color = Color.white;
            image.material = material;
            if (binder == null) binder = image.gameObject.AddComponent<SpatialGlassBinder>();
            binder.Bind(image, material, color);
            return material;
        }
    }

    /// <summary>RectTransform 尺寸或明暗主题变化时同步 shader 参数，保证任意比例圆角不拉伸。</summary>
    public sealed class SpatialGlassBinder : MonoBehaviour
    {
        private Image _image;
        private Material _material;
        private Vector2 _lastSize;

        public SpatialUiKit.TokenRole Role { get; private set; } = SpatialUiKit.TokenRole.Custom;
        public Color BaseColor { get; private set; }
        internal Material Material => _material;

        public void Bind(Image image, Material material, Color baseColor)
        {
            _image = image;
            _material = material;
            BaseColor = baseColor;
            _lastSize = image.rectTransform.rect.size;
            ApplySize();
        }

        public void Bind(Image image, Material material) =>
            Bind(image, material, material != null ? material.GetColor("_BaseColor") : Color.white);

        public void SetRole(SpatialUiKit.TokenRole role) => Role = role;

        public void SetBaseColor(Color color)
        {
            BaseColor = color;
            if (_material != null) _material.SetColor("_BaseColor", color);
            if (_image != null) _image.color = Color.white;
        }

        public void ApplyTheme(Color baseColor, Color borderColor, Color highlightColor)
        {
            BaseColor = baseColor;
            if (_material == null) return;
            _material.SetColor("_BaseColor", baseColor);
            _material.SetColor("_BorderColor", borderColor);
            _material.SetColor("_HighlightColor", highlightColor);
            _material.SetFloat("_InnerGlow", SpatialUiKit.IsDark ? 0.14f : 0.18f);
            if (_image != null) _image.color = Color.white;
        }

        private void LateUpdate()
        {
            if (_image == null || _material == null) return;
            var size = _image.rectTransform.rect.size;
            if ((size - _lastSize).sqrMagnitude < 0.01f) return;
            _lastSize = size;
            ApplySize();
        }

        private void ApplySize()
        {
            if (_material == null) return;
            _material.SetVector("_RectSize", new Vector4(_lastSize.x, _lastSize.y, 0f, 0f));
        }

        private void OnDestroy()
        {
            if (_material == null) return;
            if (Application.isPlaying) Destroy(_material);
            else DestroyImmediate(_material);
        }
    }
}
