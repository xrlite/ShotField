using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// V4.0 空间左翼 5 步垂直导航条（故事 / 摆场 / 实拍 / 剪辑 / 出片 + 底部设置）。
    /// 让核心创作链路常驻可见、一目了然，中心视野净空完全留给活态沙盘。
    /// </summary>
    public sealed class SpatialLeftNavBar : MonoBehaviour
    {
        private static readonly string[] StepLabels = { "故事", "摆场", "实拍", "剪辑", "出片" };

        private DirectorDockPanel _dock;
        private XrAiConnectionView _settings;
        private ThreeCardWorkspace _workspace;
        private RectTransform _rootRt;
        private RectTransform _panel;
        private RectTransform _settingsButton;
        private RectTransform _navToggle;
        private RectTransform _quickToggle;
        private bool _shortcutOnly;
        private bool _expanded;
        private bool _dockOpen;
        private readonly Image[] _btnImgs = new Image[5];
        private readonly TMP_Text[] _btnLabels = new TMP_Text[5];
        private int _selected = -1;

        public static SpatialLeftNavBar Create(RectTransform capsuleRoot, DirectorDockPanel dock, XrAiConnectionView settings)
        {
            var parentCanvas = capsuleRoot.GetComponentInParent<Canvas>();
            var go = new GameObject("SpatialLeftNavCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(TrackedDeviceGraphicRaycaster));
            go.transform.SetParent(capsuleRoot, false);
            var rt = (RectTransform)go.transform;
            // 与导演机面板同步放大 25%，否则两栏视觉比例失衡。
            rt.localScale = new Vector3(1.25f, 1.25f, 1.25f);
            rt.sizeDelta = new Vector2(132f, 400f);
            rt.anchoredPosition3D = new Vector3(-345f, 240f, -55f);
            rt.localRotation = Quaternion.Euler(0f, -5f, 0f);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = parentCanvas != null ? parentCanvas.worldCamera : Camera.main;
            // 与 DirectorDockCanvas 同理由：嵌套 Canvas 必须 overrideSorting，否则导航末项被三卡射线压住。
            canvas.overrideSorting = true;
            canvas.sortingOrder = 3302;

            // 2026-12-04：导航条不放抓取。它挂在 scale=0.001 的胶囊下、由 ScaleToggleCapsule
            // 每帧算显隐与位置，一旦被摘出来就会与胶囊的显示逻辑打架（实测摘出来后整条消失）。
            // 可拖的只有导演机主面板这一块，导航保持跟随。

            var nav = go.AddComponent<SpatialLeftNavBar>();
            nav._dock = dock;
            nav._settings = settings;
            nav._rootRt = rt;
            nav.Build(rt);
            return nav;
        }

        private void Build(RectTransform root)
        {
            // 2026-12-06：左导航并入 SpatialUiKit，与导演机窗口同一套圆角/描边/投影 token，
            // 此前它是纯色矩形 + Outline，和新窗口并排时像两个时代的产物。
            var panel = SpatialUiKit.Surface(root, "LeftNavPanel", Vector2.zero, root.sizeDelta,
                SpatialUiKit.CornerWindow, SpatialUiKit.Window, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            panel.GetComponent<Image>().raycastTarget = false;
            _panel = (RectTransform)panel.transform;

            for (int i = 0; i < StepLabels.Length; i++)
            {
                int idx = i;
                // 2026-12-04：原 104×44px（10.4×4.4cm）比 VR 舒适触控下限还低，
                // 模拟器点「故事/摆场/实拍」常只出 hover 不出 press；抬到 5.6cm 并拉开节距。
                float y = 124f - i * 62f;
                var btn = SpatialUiKit.Button(_panel.transform, "Nav_" + i, StepLabels[i],
                    new Vector2(0f, y), new Vector2(104f, 56f),
                    SpatialUiKit.Emphasis.Secondary);
                // 2026-12-06：改投 PressTrigger。原来走 onClick，手部射线抬起常丢，
                // 日志只留 Down Tab_4、永不出点击回执（出片/剪辑两页签因此点不中）。
                PressTrigger.Attach(btn, () => OnStepClicked(idx));
                _btnImgs[i] = btn.GetComponent<Image>();
                _btnLabels[i] = btn.GetComponentInChildren<TMP_Text>();
            }

            var setBtn = SpatialUiKit.Button(_panel.transform, "Nav_Settings", "设置",
                new Vector2(0f, -160f), new Vector2(104f, 56f), SpatialUiKit.Emphasis.Ghost);
            PressTrigger.Attach(setBtn, OnSettingsClicked);
            _settingsButton = (RectTransform)setBtn.transform;

            // 2026-12-05：五步导航默认收起成一颗「导航」键。它原来在沙盘里常驻五项，
            // 正好压在微缩片场左上角和演员身上；点开才展开，收起后只剩导航+设置两颗。
            var navBtn = SpatialUiKit.Button(_panel.transform, "Nav_Expand", "导航",
                new Vector2(0f, 34f), new Vector2(104f, 56f), SpatialUiKit.Emphasis.Secondary);
            PressTrigger.Attach(navBtn, OnExpandClicked);
            _navToggle = (RectTransform)navBtn.transform;
            var quick = SpatialUiKit.Button(_panel.transform, "Nav_Quick", "快捷",
                new Vector2(0f, -90f), new Vector2(104f, 56f), SpatialUiKit.Emphasis.Secondary);
            PressTrigger.Attach(quick,
                () => FindAnyObjectByType<PalmMenuController>()?.ToggleFromUi());
            _quickToggle = (RectTransform)quick.transform;
        }

        private void OnExpandClicked()
        {
            _expanded = !_expanded;
            if (_expanded)
            {
                _dock?.Close();
                _settings?.Close();
            }
        }

        private void LateUpdate()
        {
            if (_workspace == null) _workspace = FindAnyObjectByType<ThreeCardWorkspace>();
            // 2026-12-05（UI 返修）：默认只留「导航 / 设置」两颗，点「导航」才展开五步；
            // 1:1、工作台或三卡打开时一律收起。原来五步常驻，横在演员和微缩片场之间。
            bool busy = (_dock != null && _dock.IsOpen) || (_workspace != null && _workspace.AnyOpen);
            bool compact = busy || !_expanded;
            bool shortcutOnly = _workspace != null && _workspace.AnyOpen;
            if (compact == _dockOpen && _shortcutOnly == shortcutOnly) return;
            _dockOpen = compact;
            _shortcutOnly = shortcutOnly;
            foreach (var step in _btnImgs) step.gameObject.SetActive(!_dockOpen);
            if (_navToggle != null)
            {
                _navToggle.gameObject.SetActive(!shortcutOnly);
                _navToggle.GetComponentInChildren<TMP_Text>().text = _dockOpen ? "导航" : "收起";
            }
            if (_quickToggle != null)
            {
                _quickToggle.gameObject.SetActive(_dockOpen);
                _quickToggle.anchoredPosition = new Vector2(0f, shortcutOnly ? 0f : -62f);
            }
            if (_settingsButton != null) _settingsButton.gameObject.SetActive(!shortcutOnly);
            if (_rootRt != null)
                _rootRt.anchoredPosition3D = shortcutOnly ? new Vector3(-345f, 95f, -55f) : new Vector3(-345f, 240f, -55f);

            // 收起时整条缩成 132×136（导航 + 设置上下排），展开时恢复 132×400 五步。
            _panel.anchoredPosition = Vector2.zero;
            _panel.sizeDelta = new Vector2(132f, shortcutOnly ? 76f : _dockOpen ? 196f : 460f);
            if (_navToggle != null) _navToggle.anchoredPosition = new Vector2(0f, _dockOpen ? 62f : 188f);
            // 描边环与投影层是 Surface 按初始尺寸生成的子层，这里跟着面板高度一起改，否则收起后投影还是 400 高。
            for (int i = 0; i < _panel.childCount; i++)
            {
                var child = (RectTransform)_panel.GetChild(i);
                if (child.name == "Shadow") child.sizeDelta = _panel.sizeDelta + new Vector2(20f, 20f);
                else if (child.name == "Hairline") child.sizeDelta = _panel.sizeDelta + new Vector2(2f, 2f);
            }
            if (_settingsButton != null)
                _settingsButton.anchoredPosition = new Vector2(0f, _dockOpen ? 0f : -188f);
            if (!_dockOpen) Highlight(-1);
        }

        private void OnStepClicked(int idx)
        {
            _expanded = false;
            if (_settings != null) _settings.Close();
            if (_dock == null) return;
            if (_dock.IsOpen && _selected == idx)
            {
                _dock.Close();
                Highlight(-1);
                return;
            }
            _dock.OpenTab(idx);
            Highlight(idx);
        }

        private void OnSettingsClicked()
        {
            _expanded = false;
            Debug.Log("[UI-CLICK] Nav_Settings");
            if (_dock != null && _dock.IsOpen) _dock.Close();
            Highlight(-1);
            _settings?.Toggle();
        }

        public void Highlight(int index)
        {
            _selected = index;
            for (int i = 0; i < _btnImgs.Length; i++)
            {
                bool active = i == index;
                // 选中项：底色抬一档 + 文字转香槟金；未选中回到 Control。整块变金会和主操作按钮抢焦点。
                if (_btnImgs[i] != null)
                    SpatialUiKit.SetSurfaceColor(_btnImgs[i],
                        active ? SpatialUiKit.ControlHover : SpatialUiKit.Control,
                        active ? SpatialUiKit.TokenRole.ControlHover : SpatialUiKit.TokenRole.Control);
                if (_btnLabels[i] != null) _btnLabels[i].color = active ? SpatialUiKit.Gold : SpatialUiKit.TextPrimary;
            }
        }
    }
}
