using System.Collections;
using TMPro;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class ScaleToggleCapsule
    {
        private GameObject _recordStrip;
        private bool _recordStripVisible;

        private void QueueDockPlacementAfterScale()
        {
            if (_dock != null && _dock.IsOpen) StartCoroutine(PlaceDockAfterScale());
        }

        private IEnumerator PlaceDockAfterScale()
        {
            // 等新的观察位姿经过 LateUpdate，再计算工作台的位置。
            yield return null;
            yield return null;
            var camera = Camera.main;
            if (camera == null || _dock == null || !_dock.IsOpen ||
                !_dock.TryGetComponent<DirectorDockGrab>(out var grab)) yield break;
            if (!grab.ManualPlacement)
            {
                grab.PlaceDefault(camera.transform);
                yield break;
            }
            Vector3 center = camera.WorldToViewportPoint(_dock.transform.position);
            if (center.z < grab.MinDistance || center.x < 0.15f || center.x > 0.85f ||
                center.y < 0.12f || center.y > 0.88f)
                grab.SnapInFront();
        }

        private void UpdateRecordingStrip()
        {
            bool recording = _cards != null && _cards.IsRecordingFocus;
            if (recording == _recordStripVisible) return;
            _recordStripVisible = recording;
            if (_controls != null) _controls.gameObject.SetActive(!recording);
            if (_leftNav != null) _leftNav.gameObject.SetActive(!recording);
            if (_recordStrip == null && recording) BuildRecordingStrip();
            if (_recordStrip != null) _recordStrip.SetActive(recording);
        }

        private void BuildRecordingStrip()
        {
            _recordStrip = SpatialUiKit.Surface(transform, "RecordingControls", Vector2.zero,
                new Vector2(468f, 76f), SpatialUiKit.CornerWindow, SpatialUiKit.Window,
                border: true, shadow: true, useGlass: true, role: SpatialUiKit.TokenRole.Window);
            var root = (RectTransform)_recordStrip.transform;
            var status = RuntimeUiFactory.CreateTmpLabel(root, "RecordingStatus", "正在录制",
                (int)SpatialUiKit.Subtitle, new Vector2(-156f, 0f), new Vector2(124f, 44f),
                SpatialUiKit.Recording, FontStyle.Bold);
            status.alignment = TextAlignmentOptions.Center;
            CreateCapsuleButton(root, "RecordFinishBtn", "结束并回放", new Vector2(4f, 0f),
                new Vector2(168f, SpatialUiKit.MinTouchHeight), () => FinishPerformanceRecording(true),
                SpatialUiKit.Emphasis.Primary);
            CreateCapsuleButton(root, "RecordCancelBtn", "取消录制", new Vector2(154f, 0f),
                new Vector2(118f, SpatialUiKit.MinTouchHeight), () => FinishPerformanceRecording(false));
        }

        private static void FinishPerformanceRecording(bool keep)
        {
            var recorder = FindAnyObjectByType<ActorPossessionController>();
            if (recorder != null) recorder.FinishRecording(keep);
        }
    }
}
