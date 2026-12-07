using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.Studio
{
    public sealed partial class DirectorCutaway
    {
        private sealed class ExplicitWallSpec
        {
            public readonly Transform Owner, Plane;
            public readonly Vector3 LocalOutward;
            public ExplicitWallSpec(Transform owner, Transform plane, Vector3 localOutward) { Owner = owner; Plane = plane; LocalOutward = localOutward; }
        }

        private sealed class WallEntry
        {
            public readonly Renderer Renderer;
            public readonly Transform Root, OutwardOwner;
            public readonly Vector3 LocalCenter;
            public readonly string Name, GroupName;
            public readonly WallEntry ParentWall;
            public Vector3 LocalOutward;
            public bool ObserverHidden, SavedEnabled, HasSaved;

            public WallEntry(Renderer r, Transform root, Transform outwardOwner, Vector3 localOutward,
                Vector3 localCenter, string groupName, WallEntry parentWall = null)
            {
                Renderer = r; Root = root; OutwardOwner = outwardOwner; LocalOutward = localOutward;
                LocalCenter = localCenter; Name = r.gameObject.name; GroupName = groupName; ParentWall = parentWall;
            }

            public Vector3 WorldCenter => Renderer.transform.TransformPoint(LocalCenter);
            public Vector3 WorldOutward
            {
                get
                {
                    var dir = (OutwardOwner != null ? OutwardOwner : Renderer.transform).TransformDirection(LocalOutward);
                    dir.y = 0f;
                    return dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
                }
            }
            public void FlipOutward() => LocalOutward = -LocalOutward;
            public void CopyOutwardFrom(WallEntry parent) => LocalOutward = parent.LocalOutward;
        }

        private readonly Plane[] _frustumPlanes = new Plane[6];
        private bool _cameraHooked;

        private void SubscribeCameraScope()
        {
            if (_cameraHooked) return;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
            _cameraHooked = true;
        }
        private void UnsubscribeCameraScope()
        {
            if (!_cameraHooked) return;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            _cameraHooked = false;
        }
        private void LateUpdate() => EvaluateObserverAndLeak();
        public void EvaluateNow() => EvaluateObserverAndLeak();

        private void OnBeginCameraRendering(ScriptableRenderContext _, Camera cam)
        {
            if (cam == null || _walls.Count == 0) return;
            bool isShot = IsShotCamera(cam);
            bool isObserver = !isShot && IsObserverCamera(cam);
            if (!isShot && !isObserver) return;

            bool applyObserver = isObserver && ObserverCutaway && (IsTabletopMiniActive() || ExteriorInspect);
            Vector3 obsPos = ObserverOverride != null ? ObserverOverride.position : cam.transform.position;

            for (int i = 0; i < _walls.Count; i++)
            {
                var w = _walls[i];
                if (w.Renderer == null || !w.Renderer.gameObject.activeInHierarchy) continue;
                w.SavedEnabled = w.Renderer.enabled;
                w.HasSaved = true;
                if (isShot)
                {
                    bool vis = true;
                    if (_shot.TryGetValue(w.Name, out bool v)) vis = v;
                    else if (_shot.TryGetValue(w.GroupName, out bool gv)) vis = gv;
                    w.Renderer.enabled = vis;
                }
                else if (applyObserver)
                {
                    UpdateObserverHidden(w, obsPos);
                    w.Renderer.enabled = !w.ObserverHidden;
                }
                else
                {
                    w.ObserverHidden = false;
                    w.Renderer.enabled = true;
                }
            }
        }

        private void OnEndCameraRendering(ScriptableRenderContext _, Camera __) => RestoreSavedRenderers();
        private void RestoreSavedRenderers()
        {
            for (int i = 0; i < _walls.Count; i++)
            {
                var w = _walls[i];
                if (!w.HasSaved) continue;
                w.HasSaved = false;
                if (w.Renderer != null) w.Renderer.enabled = w.SavedEnabled;
            }
        }

        private void EvaluateObserverAndLeak()
        {
            bool active = ObserverCutaway && (IsTabletopMiniActive() || ExteriorInspect);
            int hidden = 0;
            if (active)
            {
                var cam = ObserverOverride != null ? null : ResolveMainCamera();
                if (ObserverOverride != null || cam != null)
                {
                    Vector3 obsPos = ObserverOverride != null ? ObserverOverride.position : cam.transform.position;
                    for (int i = 0; i < _walls.Count; i++)
                    {
                        var w = _walls[i];
                        if (w.Renderer == null || !w.Renderer.gameObject.activeInHierarchy) continue;
                        UpdateObserverHidden(w, obsPos);
                        if (w.ObserverHidden) hidden++;
                    }
                }
            }
            else ResetObserverHidden();
            HiddenCount = hidden;
            EvaluateShotCutawayLeak();
        }

        private void UpdateObserverHidden(WallEntry w, Vector3 obsPos)
        {
            if (w.ParentWall != null) { w.ObserverHidden = w.ParentWall.ObserverHidden; return; }
            Vector3 toCam = obsPos - w.WorldCenter;
            toCam.y = 0f;
            if (toCam.sqrMagnitude <= 1e-6f) return;
            float dot = Vector3.Dot(w.WorldOutward, toCam.normalized);
            float threshold = w.ObserverHidden ? (HideDot - HysteresisBand) : (HideDot + HysteresisBand);
            w.ObserverHidden = dot > threshold;
        }

        private void ResetObserverHidden()
        {
            for (int i = 0; i < _walls.Count; i++) _walls[i].ObserverHidden = false;
            HiddenCount = 0;
        }

        private void EvaluateShotCutawayLeak()
        {
            bool hasHiddenOverride = false;
            foreach (var kv in _shot) if (!kv.Value) { hasHiddenOverride = true; break; }
            if (!hasHiddenOverride) { SetLeak(false, string.Empty); return; }

            var shotCam = ResolveShotCamera();
            if (shotCam == null) { SetLeak(false, string.Empty); return; }
            GeometryUtility.CalculateFrustumPlanes(shotCam, _frustumPlanes);
            Vector3 camPos = shotCam.transform.position;
            Vector3 camFwd = shotCam.transform.forward;

            for (int i = 0; i < _walls.Count; i++)
            {
                var w = _walls[i];
                if (w.Renderer == null || !w.Renderer.gameObject.activeInHierarchy) continue;
                bool hiddenByShot = (_shot.TryGetValue(w.Name, out bool v) && !v) ||
                                    (_shot.TryGetValue(w.GroupName, out bool gv) && !gv);
                if (!hiddenByShot) continue;
                var bounds = w.Renderer.bounds;
                if (bounds.size.sqrMagnitude < 1e-6f) bounds = new Bounds(w.WorldCenter, Vector3.one * 0.5f);
                if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, bounds)) continue;
                Vector3 outward = w.WorldOutward;
                Vector3 toWall = w.WorldCenter - camPos;
                if (Vector3.Dot(camFwd, outward) > 0.05f ||
                    (toWall.sqrMagnitude > 1e-6f && Vector3.Dot(toWall.normalized, outward) > 0.05f))
                {
                    SetLeak(true, $"镜头覆盖隐藏「{w.GroupName}」，机位前向视锥将露白穿帮");
                    return;
                }
            }
            SetLeak(false, string.Empty);
        }

        private void SetLeak(bool leak, string reason)
        {
            bool changed = HasShotCutawayLeak != leak;
            HasShotCutawayLeak = leak;
            ShotCutawayLeakReason = reason ?? string.Empty;
            if (changed) ShotCutawayLeakChanged?.Invoke(leak);
        }
    }
}
