using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class XrAiConnectionView : MonoBehaviour
    {
        private GameObject _settings;

        public static bool IsAnyPanelOpen
        {
            get
            {
                var dock = FindAnyObjectByType<DirectorDockPanel>();
                if (dock != null && dock.IsOpen) return true;
                var view = FindAnyObjectByType<XrAiConnectionView>();
                if (view == null) return false;
                return (view._settings != null && view._settings.activeInHierarchy)
                    || (view._workflow != null && view._workflow.activeInHierarchy);
            }
        }

        public static XrAiConnectionView Create(RectTransform parent)
        {
            var panel = SpatialUiKit.Surface(parent, "XrAiConnection", new Vector2(0f, 220f),
                new Vector2(720f, 640f), SpatialUiKit.CornerWindow, SpatialUiKit.Window,
                border: true, shadow: true, useGlass: true, role: SpatialUiKit.TokenRole.Window);
            panel.GetComponent<Image>().raycastTarget = true;
            var view = parent.gameObject.AddComponent<XrAiConnectionView>();
            view._settings = panel;
            view.BuildWorkflow(parent);
            view.BuildSettings();
            DockBackLayer.Register(() => view._settings != null && view._settings.activeInHierarchy, view.Close);
            DockBackLayer.Register(() => view._workflow != null && view._workflow.activeInHierarchy, view.Close);
            panel.SetActive(false);
            return view;
        }

        internal void Close()
        {
            if (_settings != null) _settings.SetActive(false);
            if (_workflow != null) _workflow.SetActive(false);
        }

        public void Toggle()
        {
            if (_settings.activeSelf)
            {
                _settings.SetActive(false);
                if (_staged != null) _workflow.SetActive(true);
                return;
            }
            if (_staged != null)
                _workflow.SetActive(!_workflow.activeSelf);
            else OpenSettings();
        }

        private void OpenSettings()
        {
            _workflow.SetActive(false);
            _settings.SetActive(true);
            LoadDrafts();
        }
    }
}
