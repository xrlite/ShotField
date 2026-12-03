using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 空间大屏五步导演工作台：与手表快捷菜单职责分离，专注精密设置与全流程串联。
    /// 5 个标签页：剧本建景 / 沙盘排演 / 1:1 演绎 / 剪辑导轨 / 导出成片。
    /// </summary>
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
        private readonly GameObject[] _pages = new GameObject[5];
        private readonly Image[] _tabImgs = new Image[5];
        private readonly TMP_Text[] _tabLabels = new TMP_Text[5];
        private static readonly Color ActiveText = new Color(0.13f, 0.10f, 0.07f, 1f);
        private TMP_Text _status;
        private int _activeTab = -1;

        public bool IsOpen => _panel != null && _panel.activeInHierarchy;

        public static DirectorDockPanel Create(RectTransform parent)
        {
            // 独立 Canvas：导演工作台不再共用胶囊栏那块 780x68 的射线画布，
            // 避免大屏子面板在 XR 射线检测中落在根 Canvas 的交互区域之外。
            var parentCanvas = parent.GetComponentInParent<Canvas>();
            var canvasGo = new GameObject("DirectorDockCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(TrackedDeviceGraphicRaycaster));
            canvasGo.transform.SetParent(parent, false);
            var rt = (RectTransform)canvasGo.transform;
            rt.localScale = Vector3.one;
            rt.sizeDelta = new Vector2(740f, 382f);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = parentCanvas != null ? parentCanvas.worldCamera : Camera.main;
            // 嵌套 Canvas 不开 overrideSorting 时 sortingOrder 会被父级吞掉（MCP 实测为 0），
            // 三卡 3200+ 因此压住工作台。工作台显式抬到卡片之上，保持在锁定的让位位姿。
            canvas.overrideSorting = true;
            canvas.sortingOrder = 3300;
            var dock = canvasGo.AddComponent<DirectorDockPanel>();
            dock.Build(rt);
            return dock;
        }

        internal void PlaceForEye(Vector3 eyePosition)
        {
            // 眼位无效（追踪未就绪 / 传入零向量）时不动：本函数用 SetPositionAndRotation 立即跳位，
            // 拿原点当眼位会先闪到脚下再跳回。只跳过定位，不影响 Toggle/OpenTab。
            if (eyePosition.y < 0.30f || eyePosition.sqrMagnitude < 0.01f) return;
            const float yawDegrees = 12f;
            const float liftMeters = 0.10f;
            var parent = transform.parent;
            var yaw = Quaternion.Euler(0f, yawDegrees, 0f);
            // The capsule pivot is already in front of the eye, so orbit the canvas around the eye.
            var position = eyePosition + yaw * (parent.position - eyePosition) + Vector3.up * liftMeters;
            transform.SetPositionAndRotation(position, yaw * parent.rotation);
        }

        public void Toggle()
        {
            if (_panel == null) return;
            bool next = !_panel.activeSelf;
            _panel.SetActive(next);
            if (next && _activeTab < 0) SelectTab(0);
        }

        public void OpenTab(int index)
        {
            if (_panel == null) return;
            if (Camera.main != null) PlaceForEye(Camera.main.transform.position);
            _panel.SetActive(true);
            SelectTab(index);
        }

        public void Close()
        {
            if (_panel != null) _panel.SetActive(false);
        }

        private void Build(RectTransform parent)
        {
            _panel = RuntimeUiFactory.CreatePanel(parent, "DirectorDockPanel", BgColor,
                new Vector2(0f, 360f), new Vector2(740f, 382f));
            var rect = (RectTransform)_panel.transform;
            rect.anchoredPosition3D = new Vector3(0f, 360f, 500f);
            rect.localScale = Vector3.one * 1.15f;
            SpatialGlass.Apply(_panel.GetComponent<Image>(), BgColor, 36f);
            _panel.AddComponent<SpatialUiMotion>();

            BuildTabs(_panel.transform);

            _status = RuntimeUiFactory.CreateTmpLabel(_panel.transform, "DockStatus", "",
                22, new Vector2(0f, -167f), new Vector2(688f, 38f), new Color(0.87f, 0.82f, 0.72f));

            BuildPage1ScriptAndScene(_pages[0].transform);
            BuildPage2TabletopRoam(_pages[1].transform);
            BuildPage3Performance(_pages[2].transform);
            BuildPage4Timeline(_pages[3].transform);
            BuildPage5Export(_pages[4].transform);

            SpatialUiMotion.AttachButtonMotion(_panel);
            _panel.SetActive(false);
        }

        private void BuildTabs(Transform root)
        {
            for (int i = 0; i < _pages.Length; i++)
            {
                int idx = i;
                var btn = RuntimeUiFactory.CreateTmpButton(root, "Tab_" + i, TabNames[i],
                    new Vector2(-272f + i * 136f, 128f), new Vector2(116f, 47f),
                    TabNormal, () => SelectTab(idx));
                _tabImgs[i] = btn.GetComponent<Image>();
                _tabLabels[i] = btn.GetComponentInChildren<TMP_Text>();
                _tabLabels[i].fontSize = 26f;
                _tabLabels[i].fontStyle = FontStyles.Bold;
                var page = RuntimeUiFactory.CreatePanel(root, "Page_" + i, new Color(0f, 0f, 0f, 0f),
                    new Vector2(0f, -17f), new Vector2(660f, 251f));
                page.GetComponent<Image>().raycastTarget = false;
                _pages[i] = page;
            }

        }

        private void SelectTab(int index)
        {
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

        public void SetStatus(string msg)
        {
            if (_status != null) _status.text = msg;
        }
    }
}
