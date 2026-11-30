using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 光斑收拢遮罩：替掉原来的全屏纯黑淡入淡出。
    ///
    /// 为什么不再用黑：验收要求「12 帧里没有任何一帧整屏 L* &lt; 10」。纯黑 alpha→1 时整屏 L*≈0，
    /// 必然违反。改用**暖白光**做径向渐变（中心透、边缘不透明）——收拢时整屏 L* 是升高的，
    /// 视觉上像「光把画面吞掉」，而不是「拉黑」。
    /// </summary>
    public sealed partial class StudioFadeTransition
    {
        private Sprite _glowSprite;
        private Image _glowImage;

        [Header("光斑")]
        [Tooltip("收拢到最窄时遮罩的放大倍率倒数（越小=盖得越满）。0.32 → 约 3.1 倍。")]
        [Range(0.15f, 0.8f)] public float glowNarrowScale = 0.32f;
        [Tooltip("光色。偏暖白，避免整屏变灰。")]
        public Color glowColor = new Color(1f, 0.97f, 0.92f, 1f);

        /// <summary>程序化径向渐变：中心 alpha=0，r≈0.62 起快速升到 1，边缘全不透明。</summary>
        private Sprite BuildGlowSprite(int size = 256)
        {
            if (_glowSprite != null) return _glowSprite;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = "TEX_GlowMask", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);          // 0 中心 → 1 边缘
                    // 0.30 以内全透明（看得见沙盘），0.30→0.78 平滑升到 1，之外纯不透明
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.30f, 0.78f, r));
                    a = Mathf.Clamp01(a);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            _glowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect);
            return _glowSprite;
        }

        /// <summary>把既有的全屏 Image 换成光斑贴图（颜色走 glowColor）。</summary>
        private void ConfigureGlowOverlay()
        {
            if (_group == null) return;
            if (_glowImage == null) _glowImage = _group.GetComponent<Image>();
            if (_glowImage == null) return;
            _glowImage.sprite = BuildGlowSprite();
            _glowImage.type = Image.Type.Simple;
            _glowImage.color = glowColor;
        }

        /// <summary>
        /// 光斑收拢 + 相机前推。内容切换放在光最窄最亮的那一刻（视觉被光遮住，不是被黑遮住）。
        /// 过渡期必须让 EditorCameraFallbackDriver 与 WarmHallVisualController 停手 ——
        /// 它们都在 LateUpdate 里每帧写相机/大厅位置，会和这里的插值打架。
        /// </summary>
        private IEnumerator RunGlowDolly(TabletopDirector.ScaleMode target)
        {
            var cam = Camera.main;
            if (cam == null || tabletop == null) { tabletop.SwitchMode(target); yield break; }

            var fallback = FindAnyObjectByType<EditorCameraFallbackDriver>();
            var hall = FindAnyObjectByType<WarmHallVisualController>();
            bool fbWas = fallback != null && fallback.autoFrame;
            bool hallWas = hall != null && hall.followTabletopAnchor;
            if (fallback != null) fallback.autoFrame = false;
            if (hall != null) hall.followTabletopAnchor = false;

            Vector3 p0 = cam.transform.position;
            Quaternion r0 = cam.transform.rotation;
            ResolveTargetPose(target, out Vector3 p1, out Quaternion r1);

            float dur = Mathf.Max(0.2f, dollyDuration);
            float t = 0f;
            bool switched = false;
            try
            {
                while (t < dur)
                {
                    t += Time.unscaledDeltaTime;
                    float k = Mathf.Clamp01(t / dur);
                    float ease = k * k * (3f - 2f * k);           // 缓入缓出
                    // 光斑：前半收拢到最窄，后半展开
                    float strength = k < 0.5f ? Mathf.SmoothStep(0f, 1f, k * 2f)
                                              : Mathf.SmoothStep(1f, 0f, (k - 0.5f) * 2f);
                    float narrow = k < 0.5f ? k * 2f : 1f - (k - 0.5f) * 2f;

                    if (!switched && k >= 0.5f)
                    {
                        tabletop.SwitchMode(target);
                        if (actorBudget != null)
                            actorBudget.Apply(target == TabletopDirector.ScaleMode.TabletopMini);
                        switched = true;
                    }

                    cam.transform.SetPositionAndRotation(Vector3.Lerp(p0, p1, ease),
                        Quaternion.Slerp(r0, r1, ease));
                    ApplyGlow(strength, narrow);
                    yield return null;
                }
            }
            finally
            {
                if (fallback != null) fallback.autoFrame = fbWas;
                if (hall != null) hall.followTabletopAnchor = hallWas;
            }

            if (!switched)
            {
                tabletop.SwitchMode(target);
                if (actorBudget != null)
                    actorBudget.Apply(target == TabletopDirector.ScaleMode.TabletopMini);
            }
            cam.transform.SetPositionAndRotation(p1, r1);
            ApplyGlow(0f, 0f);
        }

        /// <summary>算出目标模式的相机终点位姿。1:1 用入场位 +1.65 眼高（不动那段逻辑）。</summary>
        private void ResolveTargetPose(TabletopDirector.ScaleMode target, out Vector3 pos, out Quaternion rot)
        {
            if (target == TabletopDirector.ScaleMode.Immersive1to1 && tabletop.ImmersiveSpawn != null)
            {
                var sp = tabletop.ImmersiveSpawn;
                pos = sp.position + Vector3.up * 1.65f;
                rot = sp.rotation;
                return;
            }
            var a = tabletop.TabletopAnchor.position;
            float pitch = 42f * Mathf.Deg2Rad;
            pos = a + new Vector3(0f, Mathf.Sin(pitch) * 0.95f, -Mathf.Cos(pitch) * 0.95f);
            rot = Quaternion.LookRotation((a + Vector3.up * 0.01f) - pos);
        }

        /// <summary>设光斑状态：strength 0–1 是整体强度，narrow 0–1 是收拢程度（0=铺满 1=最窄）。</summary>
        private void ApplyGlow(float strength, float narrow)
        {
            if (_group == null) return;
            ConfigureGlowOverlay();
            _group.alpha = Mathf.Clamp01(strength);
            var rt = (RectTransform)_group.transform;
            // 收拢 = 遮罩**放大**让白色区盖满全屏，透明洞自然缩小。
            // 反过来（缩小遮罩）会把遮罩缩到画面中央、四周露出场景，实测整屏平均 L* 反而从 44 掉到 26。
            float s = Mathf.Lerp(1.35f, Mathf.Max(2.0f, 1f / Mathf.Max(0.15f, glowNarrowScale)),
                Mathf.Clamp01(narrow));
            rt.localScale = Vector3.one * 0.001f * s;
            if (_fadeCanvas != null) _fadeCanvas.enabled = strength > 0.001f;
            _group.blocksRaycasts = false;   // 光斑只是视觉，不挡输入
        }
    }
}
