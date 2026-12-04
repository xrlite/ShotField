using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>空间导演工作台，提供故事、摆场、实拍、剪辑和出片入口。</summary>
    public sealed partial class DirectorDockPanel : MonoBehaviour
    {
        private static readonly Color BgColor = new Color32(35, 38, 43, 240);
        private static readonly Color TabNormal = new Color32(46, 50, 56, 240);
        private static readonly Color TabActive = new Color32(201, 169, 97, 255);
        // P1：页签选中态改用半透明金底，避免与同页唯一金色实底主 CTA 争视觉重心。
        private static readonly Color TabActiveSoft = new Color32(81, 87, 95, 255);
        private static readonly Color WarmWhite = new Color32(242, 239, 233, 255);
        private static readonly string[] TabNames = { "故事", "摆场", "实拍", "剪辑", "出片" };

        private GameObject _panel;
        private BoxCollider _grabSurface;
        private readonly GameObject[] _pages = new GameObject[5];
        private readonly Image[] _tabImgs = new Image[5];
        private readonly TMP_Text[] _tabLabels = new TMP_Text[5];
        private static readonly Color ActiveText = new Color(0.13f, 0.10f, 0.07f, 1f);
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
            // 2026-12-04：父级胶囊 scale=0.001 时面板只有 0.74×0.38m，头显里字小要凑近看。
            // 放大 25%（→0.93×0.48m），中心位置不动。
            rt.localScale = new Vector3(1.25f, 1.25f, 1.25f);
            rt.sizeDelta = new Vector2(740f, 382f);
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
            bool next = !_panel.activeSelf;
            SetPanelVisible(next);
            if (next && _activeTab < 0) SelectTab(0);
        }

        public void OpenTab(int index)
        {
            if (_panel == null) return;
            // 2026-12-04：胶囊每帧会按自己的距离摆位，那个距离是为「胶囊里的小按钮」定的，
            // 面板跟着它就被推得太远。面板有自己的抓取组件，直接让它落回视线正前 1.35m。
            var grab = GetComponent<DirectorDockGrab>();
            if (grab != null && !grab.ManualPlacement) grab.SnapInFront();
            else if (Camera.main != null) PlaceForEye(Camera.main.transform.position);
            SetPanelVisible(true);
            SelectTab(index);
        }

        public void Close() => SetPanelVisible(false);

        private void SetPanelVisible(bool visible)
        {
            if (_panel == null) return;
            _panel.SetActive(visible);
            if (_grabSurface != null) _grabSurface.enabled = visible;
        }

        private void Build(RectTransform parent)
        {
            _panel = RuntimeUiFactory.CreatePanel(parent, "DirectorDockPanel", BgColor,
                new Vector2(0f, 360f), new Vector2(740f, 382f));
            var rect = (RectTransform)_panel.transform;
            // 2026-12-04：原来 z=500/y=360 的偏移让面板中心比画布根往前多出 0.5m，
            // 拖动和「居中」按画布根算距离时会算错。改成与画布根同心，面板中心即抓取中心。
            rect.anchoredPosition3D = Vector3.zero;
            // 内层不再额外放大：画布根已 ×1.25，两层叠起来面板世界宽 1.06m、1.35m 处占 43°，
            // 头显里会顶到视野边缘。单层 1.25 后 0.925×0.478m，占 34° 才是可边看边操作的大小。
            rect.localScale = Vector3.one;
            SpatialGlass.Apply(_panel.GetComponent<Image>(), BgColor, 36f);
            _panel.GetComponent<Image>().raycastTarget = false;
            _panel.AddComponent<SpatialUiMotion>();

            BuildTabs(_panel.transform);

            // 面板可自由拖动后需要一个回来的入口：右上角小圆钮，把窗口摆回视线正前方 1.05m。
            var recenter = RuntimeUiFactory.CreateTmpButton(_panel.transform, "DockCenterBtn", "归位",
                new Vector2(322f, 160f), new Vector2(58f, 36f), TabNormal,
                () =>
                {
                    GetComponent<DirectorDockGrab>()?.SnapInFront();
                    SetStatus("面板已回到视野正前方");
                });
            var centerLabel = recenter.GetComponentInChildren<TMP_Text>();
            if (centerLabel != null) { centerLabel.fontSize = 17f; centerLabel.fontStyle = FontStyles.Bold; }

            _status = RuntimeUiFactory.CreateTmpLabel(_panel.transform, "DockStatus", "",
                22, new Vector2(0f, -167f), new Vector2(688f, 38f), new Color(0.87f, 0.82f, 0.72f));

            BuildPage1ScriptAndScene(_pages[0].transform);
            BuildPage2TabletopRoam(_pages[1].transform);
            BuildPage3Performance(_pages[2].transform);
            BuildPage4Timeline(_pages[3].transform);
            BuildPage5Export(_pages[4].transform);

            SpatialUiMotion.AttachButtonMotion(_panel);
            SetPanelVisible(false);
        }

        private void BuildTabs(Transform root)
        {
            for (int i = 0; i < _pages.Length; i++)
            {
                int idx = i;
                var btn = RuntimeUiFactory.CreateTmpButton(root, "Tab_" + i, TabNames[i],
                    new Vector2(-280f + i * 130f, 118f), new Vector2(122f, 46f),
                    TabNormal, () => SelectTab(idx));
                _tabImgs[i] = btn.GetComponent<Image>();
                _tabLabels[i] = btn.GetComponentInChildren<TMP_Text>();
                // 26 号字在 116 宽的按钮里，中文两字加粗后左右各只剩 6px 余量，
                // 头显里一有轻微视角倾斜就顶边被裁。降到 22 号、按钮放宽到 122。
                _tabLabels[i].fontSize = 22f;
                _tabLabels[i].fontStyle = FontStyles.Bold;
                var page = RuntimeUiFactory.CreatePanel(root, "Page_" + i, new Color(0f, 0f, 0f, 0f),
                    new Vector2(0f, -17f), new Vector2(660f, 251f));
                page.GetComponent<Image>().raycastTarget = false;
                _pages[i] = page;
            }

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
            _activeTab = nextTab;
            for (int i = 0; i < _pages.Length; i++)
            {
                bool active = i == _activeTab;
                if (_pages[i] != null) _pages[i].SetActive(active);
                if (_tabImgs[i] != null) _tabImgs[i].color = active ? TabActiveSoft : TabNormal;
                if (_tabLabels[i] != null) _tabLabels[i].color = WarmWhite;
            }
            SetStatus("");
        }

        private static Button CreateDockButton(Transform parent, string name, string caption, Vector2 position,
            Vector2 size, Color? background = null, UnityEngine.Events.UnityAction onClick = null)
        {
            size.y = Mathf.Max(size.y, 44f);
            var button = RuntimeUiFactory.CreateTmpButton(parent, name, caption, position, size, background, onClick);
            var label = button.GetComponentInChildren<TMP_Text>();
            label.fontSize = 22f;
            if (background == TabActive) label.color = ActiveText;
            return button;
        }

        /// <summary>
        /// 出片页状态文案。导出会把沙盘切到 1:1，出片页 TMP 随之重建，旧的 info 引用变成已销毁对象，
        /// 完成回调写不进去（2026-12-04 设备上只看到「正在导出…」永不结束）。值存字段，重进页面时回填。
        /// </summary>
        internal string ExportMessage;

        public void SetStatus(string msg)
        {
            if (_status != null) _status.text = msg;
        }
    }
}
