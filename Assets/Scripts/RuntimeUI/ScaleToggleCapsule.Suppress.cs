using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 胶囊栏的收起/放回（B 刀）。单独成文件：主文件守 200 行预算。
    /// 收起期间不接射线、不可交互；放回走 0.25 秒淡入。
    /// </summary>
    public sealed partial class ScaleToggleCapsule
    {
        private CanvasGroup _group;
        private CanvasGroup _welcomeGroup;
        private bool _suppressed;
        private Coroutine _fadeRoutine;
        private SpatialLeftNavBar _leftNav;

        private void KeepControlsVisible()
        {
            if (SyncReviewSuppression()) return;
            var camera = Camera.main;
            if (camera == null) return;
            if (_leftNav != null)
            {
                var nav = (RectTransform)_leftNav.transform;
                nav.anchoredPosition3D = new Vector3(-345f, 240f, -55f);
                nav.position += DirectorDockPanel.ViewportCorrection(camera, nav.position, 0.30f, 0.70f);
            }
            if (_controls != null)
                _controls.position += DirectorDockPanel.ViewportCorrection(camera, _controls.position, 0.20f, 0.64f);
        }

        private bool SyncReviewSuppression()
        {
            bool reviewing = _cards != null && _cards.IsReviewing;
            bool recording = _cards != null && _cards.IsRecordingFocus;
            bool hideAll = reviewing || recording;
            if (_controls != null && _controls.gameObject.activeSelf == hideAll)
                _controls.gameObject.SetActive(!hideAll);
            if (_leftNav != null && _leftNav.gameObject.activeSelf == hideAll)
                _leftNav.gameObject.SetActive(!hideAll);
            return reviewing;
        }

        private void SetHubSuppressed(bool on)
        {
            if (_welcomeGroup == null) _welcomeGroup = gameObject.AddComponent<CanvasGroup>();
            if (_welcomeGroup.blocksRaycasts == !on) return;
            _welcomeGroup.alpha = on ? 0f : 1f;
            _welcomeGroup.blocksRaycasts = !on;
            _welcomeGroup.interactable = !on;
        }

        /// <summary>工具卡收起胶囊按钮；沉浸审片态同时压制胶囊与左侧导航。</summary>
        public void SetSuppressed(bool on)
        {
            SyncReviewSuppression();
            if (_group == null)
            {
                if (_controls == null) return;
                _group = _controls.gameObject.AddComponent<CanvasGroup>();
            }
            _suppressed = on;
            _group.blocksRaycasts = false;
            _group.interactable = false;
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            if (!_controls.gameObject.activeInHierarchy)
            {
                _group.alpha = on ? 0f : 1f;
                return;
            }
            _fadeRoutine = StartCoroutine(FadeGroup(on ? 0f : 1f));
        }

        private System.Collections.IEnumerator FadeGroup(float target)
        {
            float from = _group.alpha;
            float t = 0f;
            while (t < 0.25f)
            {
                t += Time.unscaledDeltaTime;
                _group.alpha = Mathf.Lerp(from, target, t / 0.25f);
                yield return null;
            }
            _group.alpha = target;
            // 淡入结束后才恢复按钮命中。
            bool on = target > 0.5f;
            _group.blocksRaycasts = on;
            _group.interactable = on;
        }
        private void OnRecenterClicked()
        {
            ResolveRefs();
            Debug.Log("[UI-CLICK] ScaleToggleCapsule.RecenterBtn clicked");
            if (_tabletop == null || _head == null) return;
            if (FindAnyObjectByType<MrTabletopBootstrap>() is { Status: "spatial-mesh" }) return;
            var hall = FindAnyObjectByType<WarmHallVisualController>(FindObjectsInactive.Include);
            if (hall != null && hall.TryGetFixedTableSurface(out var tableSurface))
            {
                _tabletop.TabletopAnchor.position = tableSurface;
                return;
            }
            Vector3 fwd = new Vector3(_head.forward.x, 0f, _head.forward.z);
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            _tabletop.TabletopAnchor.position = _head.position + fwd.normalized * 1.05f;
            _tabletop.TabletopAnchor.position = new Vector3(_tabletop.TabletopAnchor.position.x,
                Mathf.Max(0.65f, _head.position.y - 0.65f), _tabletop.TabletopAnchor.position.z);
        }

    }
}
