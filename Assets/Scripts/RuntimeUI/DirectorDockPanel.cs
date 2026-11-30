using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>五页导演工作台的内容，随左栏选择显示在同一个右抽屉。</summary>
    public sealed partial class DirectorDockPanel : MonoBehaviour
    {
        private static readonly Color TabNormal = new Color(0.19f, 0.20f, 0.22f, 0.95f);
        private static readonly Color TabActive = ShotFieldUI.Champagne;
        private readonly GameObject[] _pages = new GameObject[5];

        private GameObject _panel;
        private TMP_Text _status;
        private int _activeTab;
        private Action _openDrawer, _closeDrawer;
        private ScaleToggleCapsule _capsule;

        public bool IsOpen => _panel != null && _panel.activeInHierarchy;
        internal int ActiveTab => _activeTab;

        internal static DirectorDockPanel Create(RectTransform parent, ScaleToggleCapsule capsule,
            Action openDrawer, Action closeDrawer)
        {
            var dock = capsule.gameObject.AddComponent<DirectorDockPanel>();
            dock._capsule = capsule;
            dock._openDrawer = openDrawer;
            dock._closeDrawer = closeDrawer;
            dock.Build(parent);
            return dock;
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else OpenTab(_activeTab);
        }

        public void OpenTab(int index)
        {
            if (_panel == null) return;
            SelectTab(index);
            _openDrawer();
            _panel.SetActive(true);
        }

        public void Close()
        {
            if (IsOpen) _closeDrawer();
        }

        internal void HidePage()
        {
            if (_panel != null) _panel.SetActive(false);
        }

        private void Build(RectTransform parent)
        {
            _panel = new GameObject("DirectorDockPanel", typeof(RectTransform));
            var rect = (RectTransform)_panel.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(690f, 355f);
            rect.localScale = Vector3.one * 0.56f;

            for (int i = 0; i < _pages.Length; i++)
            {
                var page = new GameObject("Page_" + i, typeof(RectTransform));
                page.transform.SetParent(rect, false);
                _pages[i] = page;
            }
            _status = RuntimeUiFactory.CreateTmpLabel(rect, "DockStatus", "",
                22, new Vector2(0f, -174f), new Vector2(688f, 44f), ShotFieldUI.Silver);

            BuildPage1ScriptAndScene(_pages[0].transform);
            BuildPage2TabletopRoam(_pages[1].transform);
            BuildPage3Performance(_pages[2].transform);
            BuildPage4Timeline(_pages[3].transform);
            BuildPage5Export(_pages[4].transform);

            SelectTab(0);
            SpatialUiMotion.AttachButtonMotion(_panel);
            _panel.SetActive(false);
        }

        private void SelectTab(int index)
        {
            _activeTab = Mathf.Clamp(index, 0, 4);
            for (int i = 0; i < _pages.Length; i++) _pages[i].SetActive(i == _activeTab);
            SetStatus("");
        }

        private static Button CreateDockButton(Transform parent, string name, string caption, Vector2 position,
            Vector2 size, Color? background = null, UnityEngine.Events.UnityAction onClick = null)
        {
            var button = RuntimeUiFactory.CreateTmpButton(parent, name, caption, position, size, background == TabActive ? TabNormal : background, onClick);
            var label = button.GetComponentInChildren<TMP_Text>();
            label.fontSize = 22f;
            label.color = ShotFieldUI.Ivory;
            return button;
        }

        public void SetStatus(string msg)
        {
            if (_status != null) _status.text = msg;
        }
    }
}
