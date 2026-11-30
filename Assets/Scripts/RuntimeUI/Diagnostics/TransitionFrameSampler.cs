using System.Collections.Generic;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 过渡期逐帧采样「整屏平均 L*」，用于验收「无黑帧」。
    ///
    /// 不用 Camera.main：切到 1:1 后主相机可能没 MainCamera tag 或处于 disabled，
    /// 实测那样会拿到 null，导致 _t 照常累加却一帧都没采到（frames=0 而 done=true）。
    /// 改为：每帧挑一个 enabled &amp;&amp; isActiveAndEnabled 的相机 → 克隆参数渲染到 64×64 RT → 读平均 L*。
    /// 只记数据，CSV 由外部读出写盘（场景内 File 写入受限）。
    /// </summary>
    public sealed class TransitionFrameSampler : MonoBehaviour
    {
        public float duration = 1.6f;

        private RenderTexture _rt;
        private Texture2D _tex;
        private Camera _proxy;
        private float _t;
        private bool _done;

        public readonly List<float> MeanL = new List<float>();
        public readonly List<float> MinL = new List<float>();
        public readonly List<int> DrawCalls = new List<int>();
        public readonly List<float> Times = new List<float>();
        public bool Done => _done;
        public string LastError { get; private set; } = "";

        private void Awake()
        {
            _rt = new RenderTexture(64, 64, 16, RenderTextureFormat.ARGB32);
            _tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var host = new GameObject("SamplerCam") { hideFlags = HideFlags.HideAndDontSave };
            _proxy = host.AddComponent<Camera>();
            _proxy.enabled = false;                 // 不参与正常渲染，只手动 Render
            _proxy.clearFlags = CameraClearFlags.SolidColor;
            _proxy.backgroundColor = Color.black;
        }

        private Camera PickCamera()
        {
            // Camera.allCameras 只含 enabled 且 active 的
            foreach (var c in Camera.allCameras)
                if (c != null && c.isActiveAndEnabled && c != _proxy) return c;
            foreach (var c in FindObjectsByType<Camera>(FindObjectsInactive.Exclude))
                if (c != null && c != _proxy && c.gameObject.activeInHierarchy) return c;
            return null;
        }

        private void LateUpdate()
        {
            if (_done) return;
            _t += Time.unscaledDeltaTime;
            if (_t > duration) { _done = true; return; }

            if (_proxy == null) return;
            var src = PickCamera();
            if (src == null) { LastError = "无可用相机"; return; }

            _proxy.CopyFrom(src);
            _proxy.enabled = false;
            _proxy.targetTexture = _rt;
            _proxy.Render();
            _proxy.targetTexture = null;

            RenderTexture.active = _rt;
            _tex.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
            _tex.Apply();
            RenderTexture.active = null;

            var px = _tex.GetPixels32();
            float sum = 0f, min = 101f;
            for (int i = 0; i < px.Length; i++)
            {
                float l = Lstar(px[i]);
                sum += l;
                if (l < min) min = l;
            }
            MeanL.Add(sum / px.Length);
            MinL.Add(min);
#if UNITY_EDITOR
            DrawCalls.Add(UnityEditor.UnityStats.drawCalls);
#else
            DrawCalls.Add(0);
#endif
            Times.Add(_t);
        }

        private static float Lstar(Color32 c)
        {
            float r = Lin(c.r / 255f), g = Lin(c.g / 255f), b = Lin(c.b / 255f);
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            return y > 0.008856f ? 116f * Mathf.Pow(y, 1f / 3f) - 16f : 903.3f * y;
        }

        private static float Lin(float c) => c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);

        private void OnDestroy()
        {
            if (_rt != null) Destroy(_rt);
            if (_tex != null) Destroy(_tex);
            if (_proxy != null) Destroy(_proxy.gameObject);
        }
    }
}
