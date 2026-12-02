using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 视野下方舒适区常驻胶囊栏：
    /// 提供「进入 1:1 片场 ⇄ 回到 1:20 沙盘」与「重置面前」两个高频按钮，支持手柄射线/手势捏合/鼠标点击。
    /// </summary>
    public sealed partial class ScaleToggleCapsule : MonoBehaviour
    {
        private const float Distance = 1.05f;
        private const float DownOffset = -0.20f;
        private const float ImmersiveDrop = -0.52f;
        private const float ImmersiveDistance = 1.15f;
        // B3：底板 alpha 0.68 → 0.94，胶囊栏不再透出后面的场景。
        // 注意本值只经 SpatialGlass.Apply 进材质 _BaseColor.a（Image.color 会被它改写成纯白），
        // 不走 CreateButton 里 Mathf.Min(bg.a, 0.90f) 那道钳制。
        private static readonly Color BgColor = new Color32(35, 38, 43, 240);
        private static readonly Color SecondaryColor = new Color32(46, 50, 56, 240);
        private static readonly Color WarmWhite = new Color32(242, 239, 233, 255);

        private TabletopDirector _tabletop;
        private StudioFadeTransition _fade;
        private Transform _head;
        private TMP_Text _modeLabel;
        private TMP_Text _stabLabel;
        private SteadicamDriver _steadicam;
        private DirectorDockPanel _dock;
        private ThreeCardWorkspace _cards;
        private TabletopDirector.ScaleMode _lastMode = (TabletopDirector.ScaleMode)(-1);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EditorCameraFallback.Ensure();
            if (FindAnyObjectByType<ScaleToggleCapsule>(FindObjectsInactive.Include) != null) return;
            if (Camera.main == null) return;
            var go = new GameObject("ScaleToggleCapsule",
                typeof(RectTransform), typeof(Canvas), typeof(TrackedDeviceGraphicRaycaster));
            go.AddComponent<ScaleToggleCapsule>().Build();
        }

        private void Build()
        {
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            _head = Camera.main != null ? Camera.main.transform : null;

            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(640f, 68f);
            rt.localScale = Vector3.one * 0.001f;

            var capBg = RuntimeUiFactory.CreatePanel(rt, "CapsuleBg", BgColor, Vector2.zero, rt.sizeDelta);
            capBg.GetComponent<Image>().raycastTarget = false;
            var capRim = capBg.AddComponent<Outline>();
            capRim.effectColor = new Color(0.95f, 0.94f, 0.91f, 0.22f);
            capRim.effectDistance = new Vector2(1f, -1f);
            // P1：同屏只许 1 个金色实底主 CTA（故事页「拆解剧本并建场」）。本钮属高频导航，
            // 降级为「灰底 + 金文字」的文字钮，避免与主 CTA 争视觉重心。
            _modeLabel = CreateButton(rt, "ToggleScaleBtn", "进入 1:1 片场", SecondaryColor, WarmWhite,
                new Vector2(-200f, 0f), new Vector2(200f, 48f), OnToggleScaleClicked);
            _stabLabel = CreateButton(rt, "StabilizeBtn", "稳像:斯坦尼康", SecondaryColor, WarmWhite,
                new Vector2(-15f, 0f), new Vector2(142f, 48f), OnStabilizeClicked);
            if (_stabLabel != null) _stabLabel.fontSize = 16f;
            CreateButton(rt, "RecenterBtn", "重置面前", SecondaryColor, WarmWhite,
                new Vector2(128f, 0f), new Vector2(116f, 48f), OnRecenterClicked);
            var dock = _dock = DirectorDockPanel.Create(rt);
            var settings = XrAiConnectionView.Create(rt);
            SpatialLeftNavBar.Create(rt, dock, settings);
            CreateButton(rt, "DockBtn", "工作台", SecondaryColor, WarmWhite,
                new Vector2(248f, 0f), new Vector2(102f, 48f), () => { if (XrAiConnectionView.IsAnyPanelOpen && !dock.IsOpen) settings.Toggle(); dock.Toggle(); });

            PlaceInComfortZone();
        }

        private TMP_Text CreateButton(RectTransform root, string name, string text, Color bg, Color fg,
            Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var glassColor = new Color(bg.r, bg.g, bg.b, Mathf.Min(bg.a, 0.90f));
            var go = RuntimeUiFactory.CreatePanel(root, name, glassColor, pos, size);
            var btn = go.AddComponent<Button>();
            var lbl = RuntimeUiFactory.CreateTmpLabel(go.transform, "Label", text, 17, Vector2.zero, size, fg, FontStyle.Bold);
            lbl.rectTransform.anchoredPosition3D = new Vector3(0f, 0f, -2f);
            lbl.overflowMode = TextOverflowModes.Overflow;
            btn.onClick.AddListener(onClick);
            go.AddComponent<UguiHoverEffect>();
            return lbl;
        }

        private void OnToggleScaleClicked()
        {
            ResolveRefs();
            Debug.Log($"[UI-CLICK] ScaleToggleCapsule.ToggleScaleBtn currentMode={(_tabletop != null ? _tabletop.currentMode.ToString() : "null")}");
            if (_fade != null) { _fade.ToggleMode(); return; }
            if (_tabletop != null)
            {
                var next = _tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini
                    ? TabletopDirector.ScaleMode.Immersive1to1
                    : TabletopDirector.ScaleMode.TabletopMini;
                _tabletop.SwitchMode(next);
            }
        }

        private void OnStabilizeClicked()
        {
            ResolveRefs();
            if (_steadicam == null) _steadicam = FindAnyObjectByType<SteadicamDriver>();
            if (_steadicam == null) return;
            string label = _steadicam.CycleMode();
            if (_stabLabel != null) _stabLabel.text = "稳定:" + label;
            Debug.Log("[UI-CLICK] StabilizeBtn -> " + label);
        }

        private void OnRecenterClicked()
        {
            ResolveRefs();
            Debug.Log("[UI-CLICK] ScaleToggleCapsule.RecenterBtn clicked");
            if (_tabletop == null || _head == null) return;
            Vector3 fwd = new Vector3(_head.forward.x, 0f, _head.forward.z);
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            _tabletop.TabletopAnchor.position = _head.position + fwd.normalized * 1.05f;
            _tabletop.TabletopAnchor.position = new Vector3(_tabletop.TabletopAnchor.position.x,
                Mathf.Max(0.65f, _head.position.y - 0.65f), _tabletop.TabletopAnchor.position.z);
        }

        private void LateUpdate()
        {
            ResolveRefs();
            // 首屏只留一条路：欢迎浮层存在期间胶囊栏闭嘴（它自己 Bootstrap、无延迟，否则第 0 秒就能点到
            // 「回到 1:20 沙盘」，比主入口早两秒多）。用 IsOpen 自检，避免两家 Bootstrap 顺序不确定。
            bool hubOpen = WelcomeHubOverlay.IsOpen;
            // B5：三卡打开时胶囊栏一并让位 —— 否则 1.05 m 的胶囊栏横在卡下沿，和卡投影重叠。
            // 与欢迎浮层同一套 _suppressed 通道，退出条件为「两者都不在」。
            bool cardsOpen = _cards != null && (_cards.IsOpen(ThreeCardWorkspace.TimelineId) ||
                _cards.IsOpen(ThreeCardWorkspace.DrawerId));
            bool suppressed = hubOpen || cardsOpen;
            if (suppressed != _suppressed) SetSuppressed(suppressed);
            if (_tabletop != null && _tabletop.currentMode != _lastMode)
            {
                bool transitioned = (int)_lastMode >= 0;
                _lastMode = _tabletop.currentMode;
                if (_modeLabel != null)
                    _modeLabel.text = _lastMode == TabletopDirector.ScaleMode.TabletopMini ? "进入 1:1 片场" : "回到 1:20 沙盘";
                if (transitioned && _dock != null && _dock.IsOpen)
                    _dock.OpenTab(_lastMode == TabletopDirector.ScaleMode.Immersive1to1 ? 2 : 1);
            }
            PlaceInComfortZone();
        }

        private void PlaceInComfortZone()
        {
            if (_head == null) return;
#if UNITY_EDITOR
            // B1 定案探针：追踪未就绪那几帧头显会停在原点附近；取 frame 0/1/2/3/10 五个点，
            // 打印头显/胶囊/导演工作台三者世界坐标，用来判「有没有先闪到脚下再跳回」。
            if (Time.frameCount <= 12 && (Time.frameCount <= 3 || Time.frameCount == 10))
                Debug.Log($"[COMFORT] f={Time.frameCount} head={_head.name}@{_head.position:F3} cap={transform.position:F3} " +
                          $"dock={(_dock != null ? _dock.transform.position.ToString("F3") : "null")} open={(_dock != null && _dock.IsOpen)}");
#endif
            // 等追踪位姿有效再放置，防止界面在首帧出现在脚下。
            if (_head.position.y < 0.30f) return;
            Vector3 fwd = new Vector3(_head.forward.x, 0f, _head.forward.z);
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            // 1:1 首帧要让开茶几与信封：胶囊更靠下、稍退远，避免横在画面正中。
            bool immersive = _tabletop != null &&
                             _tabletop.currentMode == TabletopDirector.ScaleMode.Immersive1to1;
            bool downwardMini = !immersive && _head.forward.y < -0.15f;
            float dist = immersive ? ImmersiveDistance : (downwardMini ? 0.68f : Distance);
            transform.localScale = Vector3.one * (downwardMini ? 0.00072f : 0.001f);
            float drop = immersive ? ImmersiveDrop : (downwardMini ? -0.32f : DownOffset);
            float pitchDrop = downwardMini ? Mathf.Clamp(_head.forward.y, -0.58f, 0f) * dist : 0f;
            Vector3 target = _head.position + fwd * dist + Vector3.up * (drop + pitchDrop);
            if (downwardMini && _tabletop != null)
                target.y = Mathf.Max(target.y, _tabletop.TabletopAnchor.position.y + 0.23f);
            // 首次放置直接落位，之后才插值。
            transform.position = transform.position.sqrMagnitude < 0.01f
                ? target
                : Vector3.Lerp(transform.position, target, Time.deltaTime * 8f);
            Vector3 look = transform.position - _head.position;
            if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
            if (_dock != null) _dock.PlaceForEye(_head.position);
        }

        private void ResolveRefs()
        {
            if ((_head == null || _head.position.y < 0.30f) && Camera.main != null)
                _head = Camera.main.transform;
            if (_tabletop == null) _tabletop = FindAnyObjectByType<TabletopDirector>();
            if (_fade == null) _fade = FindAnyObjectByType<StudioFadeTransition>();
            if (_cards == null) _cards = FindAnyObjectByType<ThreeCardWorkspace>();
        }
    }
}
