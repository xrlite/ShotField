using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ShotField.Studio
{
    public sealed partial class StudioEnvironment
    {
        private static readonly string[] LegacyShellNames =
        {
            "STUDIO_Lighting_v05", "STUDIO_OpenEdge", "STUDIO_Boundary", "STUDIO_Truss", "STUDIO_Lights"
        };

        private static Type _directorType, _warmHallType, _guardType;
        private static PropertyInfo _modeProp, _vstProp, _isCapturingProp;
        private static FieldInfo _modeField;
        private static EventInfo _captureEvent;

        private Component _directorComp, _warmHallComp;
        private float _nextResolveTime;
        private bool _captureHooked;
        private Action<bool> _captureHandler;

        private void CollectLegacyHall()
        {
            _hall = GameObject.Find(HallPath);
            var hallRoot = GameObject.Find("[WarmHall]");
            if (hallRoot != null)
            {
                var lights = hallRoot.GetComponentsInChildren<Light>(true);
                var lightList = new List<Light>();
                for (int i = 0; i < lights.Length; i++)
                    if (!lights[i].gameObject.name.StartsWith("WarmHall_Tabletop", StringComparison.Ordinal))
                        lightList.Add(lights[i]);
                _legacyLights = lightList.ToArray();

                var hallEnv = hallRoot.transform.Find("HallEnvironment");
                var rends = hallRoot.GetComponentsInChildren<Renderer>(true);
                var rendList = new List<Renderer>();
                for (int i = 0; i < rends.Length; i++)
                {
                    var tr = rends[i].transform;
                    if ((hallEnv != null && tr.IsChildOf(hallEnv)) || IsUnderOrb(tr)) continue;
                    rendList.Add(rends[i]);
                }
                _legacyRenderers = rendList.ToArray();
            }

            var shells = new List<GameObject>();
            for (int i = 0; i < LegacyShellNames.Length; i++)
            {
                var go = GameObject.Find(LegacyShellNames[i]);
                if (go != null) shells.Add(go);
            }
            _legacyStageShells = shells.ToArray();
        }

        private static bool IsUnderOrb(Transform tr)
        {
            for (var c = tr; c != null; c = c.parent)
                if (c.name.StartsWith("SceneOrb", StringComparison.Ordinal)) return true;
            return false;
        }

        private void SyncVisibilityState(bool force)
        {
            bool immersive = IsImmersive1to1(), capturing = IsCapturingNow(), vst = IsVstActive();
            bool showStudio = !immersive && !capturing && !vst && _current != null;
            if (_themeRoot != null && _themeRoot.activeSelf != showStudio) _themeRoot.SetActive(showStudio);

            if (immersive || capturing)
            {
                if (_captured && (force || (immersive && !_wasImmersive) || (capturing && !_wasCapturing)))
                    RestoreStageSkyAndFog(immersive);
            }
            else if (vst) ApplyVstPassthrough();
            else if (_current != null) EnforceStudioEnvironment(force || _wasImmersive || _wasCapturing || _wasVst);

            _wasImmersive = immersive;
            _wasCapturing = capturing;
            _wasVst = vst;
        }

        private void RestoreStageSkyAndFog(bool restoreCamera)
        {
            RenderSettings.skybox = _origSky;
            RenderSettings.fog = _origFogEnabled;
            RenderSettings.fogColor = _origFog;
            RenderSettings.fogDensity = _origFogDensity;
            if (!restoreCamera) return;
            var cam = Camera.main;
            if (cam != null) { cam.clearFlags = _origClear; cam.backgroundColor = _origBackground; }
        }

        private static void ApplyVstPassthrough()
        {
            if (RenderSettings.skybox != null) RenderSettings.skybox = null;
            if (RenderSettings.fog) RenderSettings.fog = false;
            var cam = Camera.main;
            if (cam == null) return;
            if (cam.clearFlags != CameraClearFlags.SolidColor) cam.clearFlags = CameraClearFlags.SolidColor;
            if (cam.backgroundColor != Color.clear) cam.backgroundColor = Color.clear;
        }

        private void EnforceStudioEnvironment(bool applyNow)
        {
            if (_hall != null && _hall.activeSelf) _hall.SetActive(false);
            if (_legacyLights != null)
                for (int i = 0; i < _legacyLights.Length; i++)
                    if (_legacyLights[i] != null && _legacyLights[i].enabled) _legacyLights[i].enabled = false;
            if (_legacyRenderers != null)
                for (int i = 0; i < _legacyRenderers.Length; i++)
                    if (_legacyRenderers[i] != null && _legacyRenderers[i].enabled) _legacyRenderers[i].enabled = false;
            if (_legacyStageShells != null)
                for (int i = 0; i < _legacyStageShells.Length; i++)
                    if (_legacyStageShells[i] != null && _legacyStageShells[i].activeSelf) _legacyStageShells[i].SetActive(false);

            if (RenderSettings.skybox != null) RenderSettings.skybox = null;
            if (applyNow || !RenderSettings.fog) RenderSettings.fog = true;
            if (applyNow || RenderSettings.fogMode != FogMode.ExponentialSquared) RenderSettings.fogMode = FogMode.ExponentialSquared;
            if (applyNow || RenderSettings.fogColor != _current.FogColor) RenderSettings.fogColor = _current.FogColor;
            if (applyNow || Mathf.Abs(RenderSettings.fogDensity - _current.FogDensity) > 1e-5f)
                RenderSettings.fogDensity = _current.FogDensity;

            var cam = Camera.main;
            if (cam == null) return;
            if (cam.clearFlags != CameraClearFlags.SolidColor) cam.clearFlags = CameraClearFlags.SolidColor;
            if (cam.backgroundColor != _current.SkyTint) cam.backgroundColor = _current.SkyTint;
        }

        private void HookCaptureScope(bool hook)
        {
            if (_guardType == null)
            {
                _guardType = Type.GetType("ShotField.Core.CaptureVisibilityGuard, ShotField.Core");
                if (_guardType != null)
                {
                    _isCapturingProp = _guardType.GetProperty("IsCapturing", BindingFlags.Public | BindingFlags.Static);
                    _captureEvent = _guardType.GetEvent("CaptureScopeChanged", BindingFlags.Public | BindingFlags.Static);
                }
            }
            if (_captureEvent == null) return;
            if (_captureHandler == null) _captureHandler = OnCaptureScopeChanged;
            if (hook && !_captureHooked) { _captureEvent.AddEventHandler(null, _captureHandler); _captureHooked = true; }
            else if (!hook && _captureHooked) { _captureEvent.RemoveEventHandler(null, _captureHandler); _captureHooked = false; }
        }

        private void OnCaptureScopeChanged(bool capturing) => SyncVisibilityState(force: true);
        private bool IsCapturingNow() => _isCapturingProp != null && (bool)_isCapturingProp.GetValue(null);

        private void ResolveCachedRuntimeRefs()
        {
            if ((_directorComp != null && _warmHallComp != null) || Time.unscaledTime < _nextResolveTime) return;
            _nextResolveTime = Time.unscaledTime + 1f;
            if (_directorType == null)
            {
                _directorType = Type.GetType("ShotField.RuntimeUI.TabletopDirector, ShotField.RuntimeUI");
                if (_directorType != null) { _modeProp = _directorType.GetProperty("currentMode"); _modeField = _directorType.GetField("currentMode"); }
            }
            if (_directorComp == null && _directorType != null) _directorComp = FindAnyObjectByType(_directorType) as Component;
            if (_warmHallType == null)
            {
                _warmHallType = Type.GetType("ShotField.RuntimeUI.WarmHallVisualController, ShotField.RuntimeUI");
                if (_warmHallType != null) _vstProp = _warmHallType.GetProperty("IsVstPassthroughActive");
            }
            if (_warmHallComp == null && _warmHallType != null) _warmHallComp = FindAnyObjectByType(_warmHallType) as Component;
        }

        private bool IsImmersive1to1()
        {
            ResolveCachedRuntimeRefs();
            if (_directorComp == null || (_modeProp == null && _modeField == null)) return false;
            var value = _modeProp != null ? _modeProp.GetValue(_directorComp) : _modeField.GetValue(_directorComp);
            return value != null && value.ToString() == "Immersive1to1";
        }

        private bool IsVstActive()
        {
            ResolveCachedRuntimeRefs();
            return _warmHallComp != null && _vstProp != null && (bool)_vstProp.GetValue(_warmHallComp);
        }
    }
}
