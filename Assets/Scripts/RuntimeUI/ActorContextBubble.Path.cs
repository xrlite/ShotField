using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class ActorContextBubble
    {
        private readonly List<GameObject> _pathMarkers = new();
        private bool _pathPointsVisible;
        private TabletopDirector.ScaleMode _pathFocusScale;
        private Material _pathMarkerMaterial;


        internal static Tabletop.VehiclePathNavigator FindStagePath()
        {
            var table = FindAnyObjectByType<TabletopDirector>();
            Transform root = PathAuthorityRoot(table);
            if (root == null) return null;
            var timeline = FindAnyObjectByType<DirectorTimeline>();
            if (IsEditablePath(timeline?.vehicleNavigator, table)) return timeline.vehicleNavigator;
            foreach (var candidate in root.GetComponentsInChildren<Tabletop.VehiclePathNavigator>(true))
                if (IsEditablePath(candidate, table)) return candidate;
            return null;
        }

        private static Transform PathAuthorityRoot(TabletopDirector table)
        {
            if (table == null) return null;
            return table.CaseStage != null ? table.CaseStage.fullScale : table.sceneRoot1to1;
        }

        private static bool IsEditablePath(Tabletop.VehiclePathNavigator path, TabletopDirector table)
        {
            Transform root = PathAuthorityRoot(table);
            if (path == null || !path.enabled || root == null || !path.transform.IsChildOf(root)) return false;
            for (var node = path.transform; node != root; node = node.parent)
                if (!node.gameObject.activeSelf) return false;
            return root.gameObject.activeInHierarchy || table.currentMode == TabletopDirector.ScaleMode.TabletopMini;
        }

        private void RefreshFocusedPathMarkers(bool show, bool mini)
        {
            if (_focusedPath != null && _tabletop != null) _pathFocusScale = _tabletop.currentMode;
            if (!_pathPointsVisible) return;
            var points = IsEditablePath(_focusedPath, _tabletop) ? _focusedPath.GetActiveWaypoints() : null;
            for (int i = 0; i < _pathMarkers.Count; i++)
            {
                var marker = _pathMarkers[i];
                if (marker == null) continue;
                bool visible = show && points != null && i < points.Length;
                if (marker.activeSelf != visible) marker.SetActive(visible);
                if (!visible) continue;
                marker.transform.position = mini ? _tabletop.WorldToTabletop(points[i]) : points[i];
                marker.transform.localScale = Vector3.one * (mini ? 0.03f : 0.14f);
            }
        }

        private bool TryFocusedObjectAnchor(bool mini, out Vector3 anchor)
        {
            anchor = Vector3.zero;
            if (_focusedProp != null)
            {
                var marker = _focusedProp.GetComponent<SemanticMarker>();
                if (_tabletop == null || marker == null || !_tabletop.IsAuthorityFor(marker)) return false;
                var proxy = _focusedProp.GetComponent<PropDualScale>()?.Proxy;
                var target = mini ? proxy : _focusedProp.transform;
                if (target == null || !target.gameObject.activeInHierarchy) return false;
                anchor = target.position + Vector3.up * (mini ? 0.16f : 0.45f);
                return true;
            }
            if (_focusedLight != null && _focusedLight.gameObject.activeInHierarchy)
            {
                bool underStage = mini && _tabletop != null && _tabletop.sceneRoot1to1 != null &&
                                  _focusedLight.transform.IsChildOf(_tabletop.sceneRoot1to1);
                anchor = underStage
                    ? _tabletop.WorldToTabletop(_focusedLight.transform.position) + Vector3.up * 0.22f
                    : _focusedLight.transform.position + Vector3.up * 0.35f;
                return true;
            }
            if (IsEditablePath(_focusedPath, _tabletop))
            {
                var pts = _focusedPath.GetActiveWaypoints();
                Vector3 center = pts.Length > 0 ? pts[0] : _focusedPath.transform.position;
                anchor = mini && _tabletop != null
                    ? _tabletop.WorldToTabletop(center) + Vector3.up * 0.20f
                    : center + Vector3.up * 0.55f;
                return true;
            }
            if (_focusedCamera == null || mini || !_focusedCamera.gameObject.activeInHierarchy) return false;
            var camera = _focusedCamera.transform;
            anchor = camera.position + Vector3.up * 0.40f + camera.right * 0.30f;
            return true;
        }

        private void AppendPathControlPoint()
        {
            if (_focusedPath == null) return;
            var list = new List<Vector3>(_focusedPath.GetActiveWaypoints());
            list.Add(list.Count > 0 ? list[list.Count - 1] + new Vector3(0.6f, 0f, 0.4f) : Vector3.forward);
            _focusedPath.waypoints = list.ToArray();
            ShowPathControlPoints(_focusedPath);
        }

        private void TogglePathControlPoints()
        {
            if (_pathPointsVisible) HidePathControlPoints();
            else if (_focusedPath != null) ShowPathControlPoints(_focusedPath);
        }

        private void ShowPathControlPoints(Tabletop.VehiclePathNavigator path)
        {
            HidePathControlPoints();
            if (path == null) return;
            if (_tabletop == null) _tabletop = FindAnyObjectByType<TabletopDirector>();
            if (_tabletop != null) _pathFocusScale = _tabletop.currentMode;
            bool mini = _tabletop != null && _tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            var pts = path.GetActiveWaypoints();
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader != null) _pathMarkerMaterial = new Material(shader) { color = SpatialUiKit.Gold };
            for (int i = 0; i < pts.Length; i++)
            {
                var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = "PathCtrlPt_" + i;
                sphere.transform.position = mini ? _tabletop.WorldToTabletop(pts[i]) : pts[i];
                sphere.transform.localScale = Vector3.one * (mini ? 0.03f : 0.14f);
                if (sphere.TryGetComponent<Collider>(out var collider)) collider.enabled = false;
                if (sphere.TryGetComponent<Renderer>(out var renderer) && _pathMarkerMaterial != null)
                    renderer.sharedMaterial = _pathMarkerMaterial;
                DontSaveMarker.Mark(sphere);
                _pathMarkers.Add(sphere);
            }
            _pathPointsVisible = true;
        }

        private void HidePathControlPoints()
        {
            for (int i = 0; i < _pathMarkers.Count; i++)
                if (_pathMarkers[i] != null) Destroy(_pathMarkers[i]);
            _pathMarkers.Clear();
            if (_pathMarkerMaterial != null) Destroy(_pathMarkerMaterial);
            _pathMarkerMaterial = null;
            _pathPointsVisible = false;
        }
    }
}
