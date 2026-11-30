using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class XrAiConnectionView : MonoBehaviour
    {
        // 抽屉展开后不能压住沙盘：右偏 19°→30°、距离 1.35→1.55 m。
        // 选这个方案（不改 420 宽）的理由：宽度一改，面板内字号/卡片网格/分页全要重排；
        // 只把整体往右后方推，抽屉内部布局零改动。
        private const float DrawerDistance = 1.55f;
        private const float DrawerYaw = 30f;
        private static readonly Vector2 DrawerSize = new Vector2(420f, 416f);

        private GameObject _settings;
        private CanvasGroup _drawerGroup;
        private RectTransform _drawerCanvas;
        private Transform _aiSection;
        private bool _showingSettings;
        private bool _needsDraftLoad = true;

        internal DirectorDockPanel Dock { get; private set; }
        internal int SelectedDirectorPage => _showingSettings ? 5 : Dock.ActiveTab;

        public static bool IsAnyPanelOpen
        {
            get
            {
                var view = FindAnyObjectByType<XrAiConnectionView>();
                return view != null && view._settings != null && view._settings.activeInHierarchy;
            }
        }

        public static XrAiConnectionView Create(RectTransform parent, ScaleToggleCapsule capsule)
        {
            var view = parent.gameObject.AddComponent<XrAiConnectionView>();
            view._drawerCanvas = ShotFieldUI.CreateWorldCanvas(parent.parent, Camera.main, DrawerSize);
            view._drawerCanvas.name = "SettingsDrawerCanvas";
            var panel = ShotFieldUI.CreatePanel(view._drawerCanvas, DrawerSize);
            panel.name = "SettingsDrawer";
            view._settings = panel.gameObject;
            view._drawerGroup = panel.GetComponent<CanvasGroup>();
            view.Dock = DirectorDockPanel.Create(panel, capsule, view.ShowDirectorPage, view.Hide);
            view.BuildWorkflow(panel);
            view.BuildDrawer();
            view.Hide();
            return view;
        }

        internal void PressNavigation(int index)
        {
            if (_settings.activeSelf && (index == 5 ? _showingSettings : Dock.IsOpen && Dock.ActiveTab == index))
            {
                Hide();
                return;
            }

            if (index == 5) OpenShell();
            else Dock.OpenTab(index);
        }

        public void Toggle()
        {
            if (_settings.activeSelf) Hide();
            else OpenShell();
        }

        public void Hide()
        {
            Dock.HidePage();
            _workflow.SetActive(false);
            _settings.SetActive(false);
            _drawerGroup.alpha = 0f;
            _drawerGroup.blocksRaycasts = false;
            _drawerGroup.interactable = false;
            _showingSettings = false;
            _needsDraftLoad = true;
            StopSpeech();
            if (_network != null && _network.Visible) _network.SetVisible(false);
        }

        private void OpenShell()
        {
            _showingSettings = true;
            Dock.HidePage();
            _workflow.SetActive(false);
            SetDrawerSection(-1);
            _settings.SetActive(true);
        }

        private void OpenSettings()
        {
            OpenShell();
            SelectDrawerTab(0);
        }

        private void ShowDirectorPage()
        {
            _showingSettings = false;
            _workflow.SetActive(false);
            SetDrawerSection(-1);
            _settings.SetActive(true);
        }

        private void ShowWorkflow()
        {
            ShowDirectorPage();
            Dock.HidePage();
            _workflow.SetActive(true);
        }

        internal void RefreshPose(Transform eyes, TabletopDirector table)
        {
            if (!_settings.activeSelf || eyes == null) return;
            var direction = Quaternion.AngleAxis(DrawerYaw, Vector3.up) * SpatialUiZonePose.HorizontalForward(eyes);
            SpatialUiZonePose.Place(_drawerCanvas, eyes, eyes.position + direction * DrawerDistance, table);
        }
    }
}
