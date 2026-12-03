using System;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>
    /// 抓帧/导出共用的可见性护栏：临时隐藏世界空间 UI 与导演辅助线，
    /// 让参考帧和成片不留橙色路径线、红色标记、抓取手柄等调试痕迹。
    /// 作用域结束（含异常）时按原状态恢复，不影响交互态。
    /// </summary>
    public static class CaptureVisibilityGuard
    {
        private static readonly string[] MarkerNames =
        {
            "AmberTargetMarker", "ActorDestinationPreview", "AmberTargetRing",
            "GrabHandle", "GrabSpot"
        };

        private sealed class Scope : IDisposable
        {
            private readonly Canvas[] _canvases;
            private readonly bool[] _canvasStates;
            private readonly LineRenderer[] _lines;
            private readonly bool[] _lineStates;
            private readonly Renderer[] _markers;
            private readonly bool[] _markerStates;
            private readonly Camera _camera;
            private readonly int _cullingMask;

            public Scope(Canvas[] canvases, bool[] canvasStates,
                LineRenderer[] lines, bool[] lineStates,
                Renderer[] markers, bool[] markerStates,
                Camera camera, int cullingMask)
            {
                _canvases = canvases; _canvasStates = canvasStates;
                _lines = lines; _lineStates = lineStates;
                _markers = markers; _markerStates = markerStates;
                _camera = camera; _cullingMask = cullingMask;
            }

            public void Dispose()
            {
                for (int i = 0; i < _canvases.Length; i++)
                    if (_canvases[i] != null) _canvases[i].enabled = _canvasStates[i];
                for (int i = 0; i < _lines.Length; i++)
                    if (_lines[i] != null) _lines[i].enabled = _lineStates[i];
                for (int i = 0; i < _markers.Length; i++)
                    if (_markers[i] != null) _markers[i].enabled = _markerStates[i];
                if (_camera != null) _camera.cullingMask = _cullingMask;
            }
        }

        public static IDisposable Begin(Camera camera = null)
        {
            // 落点预览创建在 IgnoreRaycast 层且可能晚于护栏开启；用相机层掩码兜底剔除。
            int cullingMask = -1;
            if (camera != null)
            {
                cullingMask = camera.cullingMask;
                camera.cullingMask &= ~(1 << 2);
            }

            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            var canvasStates = new bool[canvases.Length];
            for (int i = 0; i < canvases.Length; i++)
            {
                canvasStates[i] = canvases[i].enabled;
                canvases[i].enabled = false;
            }

            var lines = UnityEngine.Object.FindObjectsByType<LineRenderer>(FindObjectsInactive.Include);
            var lineStates = new bool[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                lineStates[i] = lines[i].enabled;
                lines[i].enabled = false;
            }

            var allRenderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include);
            var markers = new System.Collections.Generic.List<Renderer>();
            var markerStates = new System.Collections.Generic.List<bool>();
            for (int i = 0; i < allRenderers.Length; i++)
            {
                var r = allRenderers[i];
                if (r == null || !IsMarker(r.gameObject.name)) continue;
                markers.Add(r);
                markerStates.Add(r.enabled);
                r.enabled = false;
            }

            return new Scope(canvases, canvasStates, lines, lineStates,
                markers.ToArray(), markerStates.ToArray(), camera, cullingMask);
        }

        private static IDisposable _manualScope;

        /// <summary>取证用：在多次截图之间保持护栏开启；正式抓帧/导出仍走 Begin() 作用域。</summary>
        public static void SetManualSuppression(bool on, Camera camera = null)
        {
            if (on)
            {
                if (_manualScope == null) _manualScope = Begin(camera != null ? camera : Camera.main);
            }
            else if (_manualScope != null)
            {
                _manualScope.Dispose();
                _manualScope = null;
            }
        }

        private static bool IsMarker(string name)
        {
            for (int i = 0; i < MarkerNames.Length; i++)
                if (string.Equals(name, MarkerNames[i], StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
