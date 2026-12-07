using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>空间导演工作台，提供故事、摆场、实拍、剪辑和出片入口。</summary>
    public sealed partial class DirectorDockPanel : MonoBehaviour
    {
        private GameObject _panel;
        private BoxCollider _grabSurface;
        private readonly GameObject[] _pages = new GameObject[5];
        private readonly Image[] _tabImgs = new Image[5];
        private readonly TMP_Text[] _tabLabels = new TMP_Text[5];
        private readonly Image[] _tabMarks = new Image[5];
        private TMP_Text _status;
        private int _activeTab = -1;

        public bool IsOpen => _panel != null && _panel.activeInHierarchy;

        public static DirectorDockPanel Create(RectTransform parent)
        {
            var parentCanvas = parent.GetComponentInParent<Canvas>();
            var canvasGo = new GameObject("DirectorDockCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(TrackedDeviceGraphicRaycaster));
            canvasGo.transform.SetParent(parent, false);
            var rt = (RectTransform)canvasGo.transform;
            // 面板距离 0.6 m、缩放 0.31，避免沉入沙盘同时保持 22 号字可读。
            rt.localScale = new Vector3(0.31f, 0.31f, 0.31f);
            rt.sizeDelta = new Vector2(840f, 460f);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = parentCanvas != null ? parentCanvas.worldCamera : Camera.main;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 3300;
            // 抓取碰撞体随面板显隐，避免收起时截住物体操作射线。
            var box = canvasGo.GetComponent<BoxCollider>();
            if (box == null) box = canvasGo.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(rt.sizeDelta.x, rt.sizeDelta.y, 6f);
            if (canvasGo.GetComponent<Rigidbody>() == null) canvasGo.AddComponent<Rigidbody>();
            if (canvasGo.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() == null)
                canvasGo.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            if (canvasGo.GetComponent<DirectorDockGrab>() == null) canvasGo.AddComponent<DirectorDockGrab>();
            var dock = canvasGo.AddComponent<DirectorDockPanel>();
            dock._grabSurface = box;
            dock.Build(rt);
            return dock;
        }

        public void Toggle()
        {
            if (_panel == null) return;
            if (_panel.activeSelf) Close();
            else OpenTab(Mathf.Max(0, _activeTab));
        }

        public void OpenTab(int index)
        {
            if (_panel == null) return;
            EnsureCutawayLeakSubscription();
            // 统一走 PlaceForEye 摆位，用户手动抓放过则尊重其位置。
            var grab = GetComponent<DirectorDockGrab>();
            if (grab != null)
            {
                if (!grab.ManualPlacement)
                {
                    grab.DetachKeepingLayout();
                    PlaceForEye(HeadCamera() != null ? HeadCamera().transform.position : Vector3.zero);
                }
            }
            else PlaceForEye(HeadCamera() != null ? HeadCamera().transform.position : Vector3.zero);
            SetPanelVisible(true);
            SelectTab(index);
        }

        public void Close() => SetPanelVisible(false);

        private void SetPanelVisible(bool visible)
        {
            if (_panel == null) return;
            if (!visible) ClosePoseSheet(false);
            _panel.SetActive(visible);
            SetSystemBarVisible(visible);
            if (_grabSurface != null) _grabSurface.enabled = visible;
            // 面板开着时收起旧六窗口按钮墙，1:1 远处不再露残片；关掉面板原样恢复，功能不删。
            LegacyWorkbenchSilencer.Apply(visible);
        }

        private void Build(RectTransform parent)
        {
            _panel = SpatialUiKit.Surface(parent, "DirectorDockPanel", Vector2.zero, new Vector2(840f, 460f),
                SpatialUiKit.CornerWindow, SpatialUiKit.Window, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            var rect = (RectTransform)_panel.transform;
            rect.anchoredPosition3D = Vector3.zero;
            rect.localScale = Vector3.one;
            _panel.GetComponent<Image>().raycastTarget = false;
            _panel.AddComponent<SpatialUiMotion>();

            BuildHeader(_panel.transform);
            BuildTabs(_panel.transform);
            BuildChrome(_panel.transform);

            BuildPage1ScriptAndScene(_pages[0].transform);
            BuildPage2TabletopRoam(_pages[1].transform);
            BuildPage3Performance(_pages[2].transform);
            BuildPage4Timeline(_pages[3].transform);
            BuildPage5Export(_pages[4].transform);
            BuildSystemBar(_panel.transform);
            EnsureCutawayLeakSubscription();

            SpatialUiMotion.AttachButtonMotion(_panel);
            SetPanelVisible(false);
        }

        private void SelectTab(int index)
        {
            var cards = FindAnyObjectByType<ThreeCardWorkspace>();
            if (cards != null && cards.IsOpen(ThreeCardWorkspace.TimelineId))
                cards.ToggleCard(ThreeCardWorkspace.TimelineId);
            int nextTab = Mathf.Clamp(index, 0, 4);
            if (Application.isPlaying && _activeTab != nextTab)
            {
                ShotField.Core.AudioDirector.PlaySfx(ShotField.Core.SfxId.TabChanged, transform.position);
#if UNITY_EDITOR
                Debug.Log($"[ShotField Audio] TabChanged index={nextTab}");
#endif
            }
            if (nextTab != _activeTab) ClosePoseSheet(false);
            _activeTab = nextTab;
            if (_pathToolsButton != null)
                _pathToolsButton.gameObject.SetActive(nextTab == 1 && ActorContextBubble.FindStagePath() != null);
            for (int i = 0; i < _pages.Length; i++)
            {
                bool active = i == _activeTab;
                if (_pages[i] != null) _pages[i].SetActive(active);
                if (_tabImgs[i] != null)
                    SpatialUiKit.SetSurfaceColor(_tabImgs[i],
                        active ? SpatialUiKit.ControlHover : new Color(1f, 1f, 1f, 0f),
                        active ? SpatialUiKit.TokenRole.ControlHover : SpatialUiKit.TokenRole.Custom);
                if (_tabLabels[i] != null)
                    _tabLabels[i].color = active ? SpatialUiKit.TextPrimary : SpatialUiKit.TextSecondary;
                if (_tabMarks[i] != null) _tabMarks[i].enabled = active;
            }
            SetStatus("");
        }

        private static Button CreateDockButton(Transform parent, string name, string caption, Vector2 position,
            Vector2 size, SpatialUiKit.Emphasis emphasis = SpatialUiKit.Emphasis.Secondary,
            UnityEngine.Events.UnityAction onClick = null)
        {
            size.y = Mathf.Max(size.y, SpatialUiKit.MinTouchHeight);
            return SpatialUiKit.Button(parent, name, caption, position, size, emphasis, onClick);
        }

        /// <summary>出片页状态文案缓存，切 1:1 重建页面时回填。</summary>
        internal string ExportMessage;

        public void SetStatus(string msg)
        {
            if (_status != null) _status.text = msg;
        }
    }
}
