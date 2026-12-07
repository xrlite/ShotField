using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ShotField.Studio
{
    public sealed partial class DirectorCutaway
    {
        private static readonly string[] Roots =
        {
            "SC01_Blockout", "Miniature", "MiniSet_Living", "MiniSet_Street",
            "OutdoorOpen", "StudioBlank", "A_Store_And_B_Window"
        };
        private static readonly string[] Excluded =
        {
            "C_Distance_Facades", "Store_Dressing", "Street_Dressing",
            "STUDIO_", "[StudioTheme_", "Content", "TabletopNavigationObstacles"
        };

        private static bool IsOrientedWall(MeshRenderer r, out Transform root,
            out Vector3 localThinAxis, out Vector3 localCenter)
        {
            root = FindRoot(r.transform);
            localThinAxis = Vector3.forward;
            localCenter = Vector3.zero;
            if (root == null || InChain(r.transform, Excluded)) return false;

            var mf = r.GetComponent<MeshFilter>();
            Vector3 rawSize;
            if (mf != null && mf.sharedMesh != null)
            {
                var mb = mf.sharedMesh.bounds;
                rawSize = mb.size;
                localCenter = mb.center;
            }
            else
            {
                var bc = r.GetComponent<BoxCollider>();
                rawSize = bc != null ? bc.size : r.localBounds.size;
                localCenter = bc != null ? bc.center : r.localBounds.center;
            }

            var ls = r.transform.lossyScale;
            var worldSize = new Vector3(
                Mathf.Abs(rawSize.x * ls.x),
                Mathf.Abs(rawSize.y * ls.y),
                Mathf.Abs(rawSize.z * ls.z));
            float k = 1f / Mathf.Max(0.0001f, Mathf.Abs(root.lossyScale.x));
            var s = worldSize * k;

            float dy = Mathf.Abs(Vector3.Dot(r.transform.up, Vector3.up));
            float dx = Mathf.Abs(Vector3.Dot(r.transform.right, Vector3.up));
            float dz = Mathf.Abs(Vector3.Dot(r.transform.forward, Vector3.up));
            float height, a, b;
            Vector3 axisA, axisB;
            if (dy >= dx && dy >= dz) { height = s.y; a = s.x; b = s.z; axisA = Vector3.right; axisB = Vector3.forward; }
            else if (dx >= dy && dx >= dz) { height = s.x; a = s.y; b = s.z; axisA = Vector3.up; axisB = Vector3.forward; }
            else { height = s.z; a = s.x; b = s.y; axisA = Vector3.right; axisB = Vector3.up; }

            float thin = Mathf.Min(a, b);
            localThinAxis = a < b ? axisA : axisB;
            return thin <= 0.45f && height >= 1.8f && height >= thin * 1.5f;
        }

        private static Transform FindRoot(Transform t)
        {
            for (var cur = t; cur != null; cur = cur.parent)
                for (int i = 0; i < Roots.Length; i++)
                    if (cur.name.IndexOf(Roots[i], StringComparison.Ordinal) >= 0) return cur;
            return null;
        }

        private static bool InChain(Transform t, string[] names)
        {
            for (var cur = t; cur != null; cur = cur.parent)
                for (int i = 0; i < names.Length; i++)
                    if (cur.name.IndexOf(names[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private void ComputeStageCentersAndBounds(Dictionary<Transform, List<WallEntry>> groupMembers)
        {
            foreach (var kv in groupMembers)
            {
                var list = kv.Value;
                if (list.Count == 0) continue;
                Vector3 acc = Vector3.zero;
                for (int i = 0; i < list.Count; i++) acc += list[i].WorldCenter;
                Vector3 center = acc / list.Count;
                var bounds = new Bounds(center, Vector3.zero);
                for (int i = 0; i < list.Count; i++)
                {
                    var w = list[i];
                    Vector3 wc = w.WorldCenter;
                    bounds.Encapsulate(wc);
                    Vector3 axis = w.Renderer.transform.TransformDirection(w.LocalOutward);
                    axis.y = 0f;
                    if (axis.sqrMagnitude > 1e-6f) axis.Normalize();
                    Vector3 d = wc - center;
                    d.y = 0f;
                    if (Vector3.Dot(d, axis) < 0f) w.FlipOutward();
                }
                bounds.Expand(new Vector3(0.5f, 4f, 0.5f));
                _stageBounds[kv.Key] = bounds;
            }
            for (int i = 0; i < _walls.Count; i++)
            {
                var w = _walls[i];
                if (w.ParentWall != null) w.CopyOutwardFrom(w.ParentWall);
                if (w.OutwardOwner != null && !_stageBounds.ContainsKey(w.Root))
                {
                    var b = new Bounds(w.WorldCenter, Vector3.one * 0.5f);
                    if (_stageBounds.TryGetValue(w.Root, out var cur)) { cur.Encapsulate(b); _stageBounds[w.Root] = cur; }
                    else _stageBounds[w.Root] = b;
                }
            }
        }

        private bool IsShotCamera(Camera cam)
        {
            if (cam == null) return false;
            if (cam == ShotCameraOverride) return true;
            if (cam.targetTexture != null) return true;
            if (_captureOverrideCount > 0 || IsGuardCapturing()) return true;
            string n = cam.name;
            if (n == "Monitor_InternalCam" || n == "ShotReferenceFrameCapture" ||
                n == "ShotField Clay Capture" || n == "FilmCamera") return true;
            if ((n == "ShotCamera" || n == "Director") && !cam.CompareTag("MainCamera")) return true;
            var shotCam = ResolveShotCamera();
            return shotCam != null && cam == shotCam && !cam.CompareTag("MainCamera");
        }

        private bool IsObserverCamera(Camera cam)
        {
            if (cam == null || cam.cameraType != CameraType.Game) return false;
            if (ObserverOverride != null && (cam.transform == ObserverOverride || cam.transform.IsChildOf(ObserverOverride)))
                return true;
            return cam == Camera.main || cam.CompareTag("MainCamera");
        }

        private bool IsTabletopMiniActive()
        {
            if (_tabletopModeAssigned) return _isTabletopMini;
            EnsureReflection();
            if (_tabletopType == null || (_modeProp == null && _modeField == null)) return _isTabletopMini;
            if (_cachedTabletop == null) _cachedTabletop = FindAnyObjectByType(_tabletopType) as Component;
            if (_cachedTabletop == null) return _isTabletopMini;
            var val = _modeProp != null ? _modeProp.GetValue(_cachedTabletop) : _modeField.GetValue(_cachedTabletop);
            return val == null || val.ToString() != "Immersive1to1";
        }

        private Camera ResolveShotCamera()
        {
            if (ShotCameraOverride != null) return ShotCameraOverride;
            EnsureReflection();
            if (_shotLibType == null || (_shotCamProp == null && _shotCamField == null)) return null;
            if (_cachedShotLib == null) _cachedShotLib = FindAnyObjectByType(_shotLibType, FindObjectsInactive.Include) as Component;
            if (_cachedShotLib == null) return null;
            return (_shotCamProp != null ? _shotCamProp.GetValue(_cachedShotLib) : _shotCamField.GetValue(_cachedShotLib)) as Camera;
        }

        private static Camera ResolveMainCamera()
        {
            var main = Camera.main;
            if (main != null && main.isActiveAndEnabled) return main;
            var cams = FindObjectsByType<Camera>(FindObjectsInactive.Exclude);
            for (int i = 0; i < cams.Length; i++) if (cams[i].isActiveAndEnabled) return cams[i];
            return null;
        }

        private static bool IsGuardCapturing()
        {
            EnsureReflection();
            if (_guardCapturingProp == null) return false;
            return _guardCapturingProp.GetValue(null) is bool b && b;
        }

        private static void EnsureReflection()
        {
            if (_reflectionInit) return;
            _reflectionInit = true;
            var guardType = Type.GetType("ShotField.Core.CaptureVisibilityGuard, ShotField.Core");
            _guardCapturingProp = guardType?.GetProperty("IsCapturing", BindingFlags.Public | BindingFlags.Static);
            _tabletopType = Type.GetType("ShotField.RuntimeUI.TabletopDirector, ShotField.RuntimeUI");
            _modeProp = _tabletopType?.GetProperty("currentMode");
            _modeField = _tabletopType?.GetField("currentMode");
            _shotLibType = Type.GetType("ShotField.Core.ShotLibrary, ShotField.Core");
            _shotCamProp = _shotLibType?.GetProperty("ShotCamera");
            _shotCamField = _shotLibType?.GetField("ShotCamera");
        }
    }
}
