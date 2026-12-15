using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>
    /// 抓帧/导出共用的可见性护栏：临时隐藏世界空间 UI、工作室环境与导演辅助线，
    /// 让参考帧和成片不留橙色路径线、红色标记、抓取手柄或工作室外景等污染痕迹。
    /// 引用计数支持嵌套作用域，结束（含异常）时按原状态恢复，不影响交互态。
    /// </summary>
    public static class CaptureVisibilityGuard
    {
        private static readonly string[] MarkerNames =
        {
            "AmberTargetMarker", "ActorDestinationPreview", "AmberTargetRing",
            "GrabHandle", "GrabSpot"
        };

        private static int _activeScopeCount;
        private static IDisposable _manualScope;

        public static bool IsCapturing => _activeScopeCount > 0;
        public static event Action<bool> CaptureScopeChanged;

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
            private bool _disposed;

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
                if (_disposed) return;
                _disposed = true;
                for (int i = 0; i < _canvases.Length; i++)
                    if (_canvases[i] != null) _canvases[i].enabled = _canvasStates[i];
                for (int i = 0; i < _lines.Length; i++)
                    if (_lines[i] != null) _lines[i].enabled = _lineStates[i];
                for (int i = 0; i < _markers.Length; i++)
                    if (_markers[i] != null) _markers[i].enabled = _markerStates[i];
                if (_camera != null) _camera.cullingMask = _cullingMask;
                if (_activeScopeCount > 0)
                {
                    _activeScopeCount--;
                    if (_activeScopeCount == 0) NotifyScopeChanged(false);
                }
            }
        }

        public static IDisposable Begin(Camera camera = null)
        {
            if (_activeScopeCount == 0)
            {
                _activeScopeCount = 1;
                NotifyScopeChanged(true);
            }
            else
            {
                _activeScopeCount++;
            }

            // 落点预览在 IgnoreRaycast 层，工作室外壳可能在 Studio 层；用相机层掩码兜底剔除。
            // UI 层（5）同样不进成片与参考帧：机位机身等「给导演看的辅助物」就在这一层，
            // 而这份护栏的初衷本来就是「离屏相机不应拍到 UI 与调试辅助线」。
            int cullingMask = -1;
            if (camera != null)
            {
                cullingMask = camera.cullingMask;
                camera.cullingMask &= ~((1 << 2) | (1 << 5));
                int studioLayer = LayerMask.NameToLayer("Studio");
                if (studioLayer >= 0) camera.cullingMask &= ~(1 << studioLayer);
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
            var markers = new List<Renderer>();
            var markerStates = new List<bool>();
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

        private static void NotifyScopeChanged(bool capturing)
        {
            try { CaptureScopeChanged?.Invoke(capturing); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        private static bool IsMarker(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name.StartsWith("PathCtrlPt_", StringComparison.Ordinal)) return true;
            for (int i = 0; i < MarkerNames.Length; i++)
                if (string.Equals(name, MarkerNames[i], StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
