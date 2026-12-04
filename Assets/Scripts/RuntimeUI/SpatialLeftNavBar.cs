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
        private static readonly Color BgColor = new Color32(35, 38, 43, 240);      // #23262B 94%
        private static readonly Color ItemNormal = new Color32(46, 50, 56, 240);   // #2E3238
        private static readonly Color ItemActive = new Color32(81, 87, 95, 255);
        private static readonly Color WarmWhite = new Color32(242, 239, 233, 255); // #F2EFE9
        private static readonly string[] StepLabels = { "故事", "摆场", "实拍", "剪辑", "出片" };

        private DirectorDockPanel _dock;
        private XrAiConnectionView _settings;
        private GameObject _panel;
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
            nav.Build(rt);
            return nav;
        }

        private void Build(RectTransform root)
        {
            _panel = RuntimeUiFactory.CreatePanel(root, "LeftNavPanel", BgColor, Vector2.zero, root.sizeDelta);
            SpatialGlass.Apply(_panel.GetComponent<Image>(), BgColor, 20f);
            _panel.GetComponent<Image>().raycastTarget = false;
            var navRim = _panel.AddComponent<Outline>();
            navRim.effectColor = new Color(0.95f, 0.94f, 0.91f, 0.22f);
            navRim.effectDistance = new Vector2(1f, -1f);

            for (int i = 0; i < StepLabels.Length; i++)
            {
                int idx = i;
                // 2026-12-04：原 104×44px（10.4×4.4cm）比 VR 舒适触控下限还低，
                // 模拟器点「故事/摆场/实拍」常只出 hover 不出 press；抬到 5.6cm 并拉开节距。
                float y = 150f - i * 62f;
                var btn = RuntimeUiFactory.CreateTmpButton(_panel.transform, "Nav_" + i, StepLabels[i],
                    new Vector2(0f, y), new Vector2(104f, 56f), ItemNormal, () => OnStepClicked(idx));
                _btnImgs[i] = btn.GetComponent<Image>();
                _btnLabels[i] = btn.GetComponentInChildren<TMP_Text>();
                _btnLabels[i].fontSize = 18f;
                _btnLabels[i].color = WarmWhite;
                _btnLabels[i].fontStyle = FontStyles.Bold;
            }

            var setBtn = RuntimeUiFactory.CreateTmpButton(_panel.transform, "Nav_Settings", "设置",
                new Vector2(0f, -160f), new Vector2(104f, 56f), ItemNormal, OnSettingsClicked);
            var setLbl = setBtn.GetComponentInChildren<TMP_Text>();
            setLbl.fontSize = 16f;
            setLbl.color = WarmWhite;
        }

        private void OnStepClicked(int idx)
        {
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
                if (_btnImgs[i] != null) _btnImgs[i].color = active ? ItemActive : ItemNormal;
            }
        }
    }
}
