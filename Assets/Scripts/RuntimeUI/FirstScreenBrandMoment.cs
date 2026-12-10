using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 冷启动品牌时刻：三层 V4 规范色拱门 + 镜场字标，随后让位给欢迎面板。
    /// 只在设备 VST 可用时提交一次暖中性透视 LUT；Editor 用同一动画做固定机位验收。
    /// </summary>
    public sealed class FirstScreenBrandMoment : MonoBehaviour
    {
        [Header("节奏")]
        [SerializeField] private float duration = 1.6f;
        [SerializeField] private float distance = 1.25f;
        [SerializeField] private float startDelay = 0.12f;

        private static readonly Color WarmWhite = new Color(0.949f, 0.937f, 0.914f, 1f);
        private static readonly Color Graphite = new Color(0.137f, 0.149f, 0.169f, 0.94f);
        private static readonly Color MistSilver = new Color(0.541f, 0.561f, 0.588f, 0.90f);
        private static readonly Color ChampagneGold = new Color(0.788f, 0.663f, 0.380f, 0.96f);

        private ArchTunnelOverlay _overlay;
        private TextMeshProUGUI _wordmark;
        private Material[] _archMaterials;
        private bool _played, _ambientApplied, _passthroughApplied;
        private AmbientMode _previousAmbientMode;
        private Color _previousAmbientLight;
        private float _previousAmbientIntensity;

        public void Play() { if (_played) return; _played = true; ApplyAmbient(); StartCoroutine(Run()); }

        public void DismissImmediate()
        {
            StopAllCoroutines();
            if (_wordmark != null) _wordmark.alpha = 0f;
            CleanupOverlay();
            RestoreAmbient();
        }

        public void CaptureAt(float progress)
        {
            if (!_played) { _played = true; ApplyAmbient(); }
            StopAllCoroutines();
            if (!EnsureOverlay()) return;
            float t = Mathf.Clamp01(progress);
            _overlay.SetProgress(t, true);
            if (_wordmark != null) _wordmark.alpha = Mathf.Sin(t * Mathf.PI);
        }

        public void ApplyWarmPassthroughOnce()
        {
            // Spatial（PICO OS 6）：透视由系统空间容器合成，应用层不再接管 VST 样式。
            if (_passthroughApplied || Application.isEditor) return;
            _passthroughApplied = true;
#if SHOTFIELD_LEGACY_PXR
            var lut = new Color[256];
            for (int i = 0; i < lut.Length; i++)
            {
                float x = i / 255f;
                float y = Mathf.Clamp01((x - 0.5f) * 1.03f + 0.5f);
                lut[i] = new Color(0.99f * y + 0.01f, 0.94f * y + 0.012f, 0.86f * y + 0.014f, 1f);
            }
            var style = new PassthroughStyle { enableColorMap = true, TextureOpacityFactor = 1f };
            PassthroughFeature.SetColorMapbyMonoToRgba(ref style, lut);
            PassthroughFeature.SetPassthroughStyle(style);
            Debug.Log("[BrandMoment] passthrough-warm applied");
#endif
        }

        private IEnumerator Run()
        {
            try
            {
                if (startDelay > 0f) yield return new WaitForSecondsRealtime(startDelay);
                float cameraWait = 0f;
            while (Camera.main == null && cameraWait < 5f) { cameraWait += Time.unscaledDeltaTime; yield return null; }
            if (!EnsureOverlay()) yield break;
            Debug.Log("[BrandMoment] overlay-start");

                float elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                    float t = Mathf.Clamp01(elapsed / duration);
                    _overlay.SetProgress(t, true);
                    if (_wordmark != null) _wordmark.alpha = Mathf.Sin(t * Mathf.PI);
                    yield return null;
                }
                if (_overlay != null) _overlay.SetProgress(1f, true);
                if (_wordmark != null) _wordmark.alpha = 0f;
                Debug.Log("[BrandMoment] overlay-end");
                CleanupOverlay();
            }
            finally { RestoreAmbient(); }
        }

        private bool EnsureOverlay()
        {
            if (_overlay != null) return true;
            var camera = Camera.main;
            if (camera == null) { Debug.LogWarning("[BrandMoment] no-main-camera"); return false; }
            var go = new GameObject("FirstScreenBrandOverlay", typeof(RectTransform), typeof(ArchTunnelOverlay));
            go.transform.SetParent(camera.transform, false);
            _overlay = go.GetComponent<ArchTunnelOverlay>();
            _overlay.Initialize(camera.transform, distance);
            var canvas = _overlay.GetComponent<Canvas>();
            canvas.renderMode = Application.isEditor ? RenderMode.ScreenSpaceOverlay : RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            canvas.sortingOrder = 10000;
            // 设备端开场层锁进世界：挂在相机下会跟着头部追踪逐帧走位，和身后的实体拱门错开，看上去就是在漂。
            if (canvas.renderMode == RenderMode.WorldSpace) go.transform.SetParent(null, true);
            Debug.Log($"[BrandMoment] overlay-ready mode={canvas.renderMode} camera={camera.name}");
            SetPalette();
            _wordmark = BuildWordmark(go);
            return true;
        }

        private void SetPalette()
        {
            if (_overlay == null) return;
            var colors = new[] { Graphite, MistSilver, ChampagneGold };
            _archMaterials = new Material[colors.Length];
            for (int i = 0; i < colors.Length && i < _overlay.transform.childCount; i++)
            {
                var image = _overlay.transform.GetChild(i).GetComponent<Image>();
                if (image == null) continue;
                image.color = colors[i];
                var material = new Material(image.material.shader) { renderQueue = 4000 };
                image.material = material;
                _archMaterials[i] = material;
            }
        }

        private static TextMeshProUGUI BuildWordmark(GameObject parent)
        {
            var go = new GameObject("BrandWordmark", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent.transform, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(760f, 180f);
            rt.localPosition = new Vector3(0f, -28f, 0f);
            var label = go.GetComponent<TextMeshProUGUI>();
            label.font = Resources.Load<TMP_FontAsset>("Fonts/ShotFieldSansSC SDF");
            label.text = "镜场 ShotField";
            label.fontSize = 76f;
            label.fontStyle = FontStyles.Bold;
            label.color = WarmWhite;
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 52f;
            label.fontSizeMax = 84f;
            label.raycastTarget = false;
            label.alpha = 0f;
            return label;
        }

        private void ApplyAmbient()
        {
            if (_ambientApplied) return;
            _ambientApplied = true;
            _previousAmbientMode = RenderSettings.ambientMode;
            _previousAmbientLight = RenderSettings.ambientLight;
            _previousAmbientIntensity = RenderSettings.ambientIntensity;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.14f, 0.145f, 0.155f);
            RenderSettings.ambientIntensity = 1f;
        }

        private void RestoreAmbient()
        {
            if (!_ambientApplied) return;
            _ambientApplied = false;
            RenderSettings.ambientMode = _previousAmbientMode;
            RenderSettings.ambientLight = _previousAmbientLight;
            RenderSettings.ambientIntensity = _previousAmbientIntensity;
        }

        private void CleanupOverlay()
        {
            if (_overlay != null) { KillObject(_overlay.gameObject); _overlay = null; }
            if (_archMaterials == null) return;
            for (int i = 0; i < _archMaterials.Length; i++)
                if (_archMaterials[i] != null) KillObject(_archMaterials[i]);
            _archMaterials = null;
        }

        private static void KillObject(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        private void OnDestroy() { CleanupOverlay(); RestoreAmbient(); }
    }
}
