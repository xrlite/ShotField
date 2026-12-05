using System.Collections;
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
            _recordStrip = RuntimeUiFactory.CreatePanel(transform, "RecordingControls", BgColor,
                Vector2.zero, new Vector2(440f, 68f));
            var root = (RectTransform)_recordStrip.transform;
            RuntimeUiFactory.CreateTmpLabel(root, "RecordingStatus", "正在录制", 19,
                new Vector2(-151f, 0f), new Vector2(120f, 42f), WarmWhite, FontStyle.Bold);
            CreateButton(root, "RecordFinishBtn", "结束并回放", new Color32(201, 169, 97, 255),
                new Color32(35, 38, 43, 255), new Vector2(0f, 0f), new Vector2(164f, 48f),
                () => FinishPerformanceRecording(true));
            CreateButton(root, "RecordCancelBtn", "取消录制", SecondaryColor, WarmWhite,
                new Vector2(144f, 0f), new Vector2(112f, 48f), () => FinishPerformanceRecording(false));
        }

        private static void FinishPerformanceRecording(bool keep)
        {
            var recorder = FindAnyObjectByType<ActorPossessionController>();
            if (recorder != null) recorder.FinishRecording(keep);
        }
    }
}
