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
            rt.localScale = Vector3.one;
            rt.sizeDelta = new Vector2(132f, 360f);
            rt.anchoredPosition3D = new Vector3(-430f, 215f, -45f);
            rt.localRotation = Quaternion.Euler(0f, -8f, 0f);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = parentCanvas != null ? parentCanvas.worldCamera : Camera.main;
            // 与 DirectorDockCanvas 同理由：嵌套 Canvas 必须 overrideSorting，否则导航末项被三卡射线压住。
            canvas.overrideSorting = true;
            canvas.sortingOrder = 3302;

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
                float y = 132f - i * 52f;
                var btn = RuntimeUiFactory.CreateTmpButton(_panel.transform, "Nav_" + i, StepLabels[i],
                    new Vector2(0f, y), new Vector2(104f, 44f), ItemNormal, () => OnStepClicked(idx));
                _btnImgs[i] = btn.GetComponent<Image>();
                _btnLabels[i] = btn.GetComponentInChildren<TMP_Text>();
                _btnLabels[i].fontSize = 18f;
                _btnLabels[i].color = WarmWhite;
                _btnLabels[i].fontStyle = FontStyles.Bold;
            }

            var setBtn = RuntimeUiFactory.CreateTmpButton(_panel.transform, "Nav_Settings", "设置",
                new Vector2(0f, -128f), new Vector2(104f, 44f), ItemNormal, OnSettingsClicked);
            var setLbl = setBtn.GetComponentInChildren<TMP_Text>();
            setLbl.fontSize = 16f;
            setLbl.color = WarmWhite;
        }

        private void OnStepClicked(int idx)
        {
            if (_settings != null && XrAiConnectionView.IsAnyPanelOpen) _settings.Toggle();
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
