using ShotField.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class ThreeCardWorkspace
    {
        internal const string InspectorId = "inspector";
        private const string InspectorPreviewId = "WorkspaceInspectPreview";
        private const string InspectorEditId = "WorkspaceInspectEdit";

        private TimelineCardView _inspectedTimeline;
        private string _inspectedClip;
        private TMP_Text _inspectorSummary;
        private TMP_Text _inspectorReceipt;
        private TMP_Text _inspectorEditLabel;
        private TMP_Text _inspectorPreviewLabel;
        private CameraShootingConsole _inspectedCameraConsole;
        private Button _inspectorEdit;

        private void BuildInspectorCard()
        {
            var card = SpatialBlockCard.Create(_root.transform, InspectorId, "片段参数",
                new Vector2(560f, 420f), 3, _registry, _head);
            _cards[InspectorId] = card;
            var root = card.ContentRoot;
            _inspectorSummary = RuntimeUiFactory.CreateTmpLabel(root, "WorkspaceInspectorSelection", "", 26,
                new Vector2(0f, 72f), new Vector2(468f, 110f), SpatialUiKit.TextPrimary);
            _inspectorSummary.alignment = TextAlignmentOptions.MidlineLeft;
            _inspectorReceipt = RuntimeUiFactory.CreateTmpLabel(root, "WorkspaceInspectorReceipt", "", 20,
                new Vector2(0f, -95f), new Vector2(468f, 72f), SpatialUiKit.TextSecondary);
            _inspectorReceipt.alignment = TextAlignmentOptions.MidlineLeft;
            var preview = SpatialUiKit.Button(root, InspectorPreviewId, "定位播放", new Vector2(-114f, -22f),
                new Vector2(208f, 56f), SpatialUiKit.Emphasis.Secondary, PreviewOrAdjustLens);
            _inspectorPreviewLabel = preview.GetComponentInChildren<TMP_Text>();
            _inspectorEdit = SpatialUiKit.Button(root, InspectorEditId, "", new Vector2(114f, -22f),
                new Vector2(208f, 56f), SpatialUiKit.Emphasis.Primary, EditInspectedClip);
            _inspectorEditLabel = _inspectorEdit.GetComponentInChildren<TMP_Text>();
        }

        internal void InspectClip(TimelineCardView timeline, TimelineClipDto clip)
        {
            if (clip == null || _presentation != Presentation.Professional || _recordingFocus) return;
            _inspectedCameraConsole = null;
            _inspectorPreviewLabel.text = "定位播放";
            _inspectedTimeline = timeline;
            _inspectedClip = clip.clipId;
            _inspectorReceipt.text = "";
            int lane = Mathf.Clamp((int)clip.primaryLayer, 0, TimelineCardView.LayerNames.Length - 1);
            _inspectorSummary.text = $"{TimelineCardView.LayerNames[lane]} · {clip.durationSeconds:0.##} 秒\n{clip.intent}";
            bool pose = clip.primaryLayer == TimelineTrackLayer.Actor && clip.actorTake != null;
            bool reshoot = clip.primaryLayer == TimelineTrackLayer.Camera && FindInspectedShot(clip) != null;
            _inspectorEdit.gameObject.SetActive(pose || reshoot);
            _inspectorEditLabel.text = pose ? "精修表演" : "回片场重拍";
            ShowCard(InspectorId);
        }

        internal void InspectCurrentCamera()
        {
            var bench = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include);
            var camera = bench != null ? bench.library?.ShotCamera : null;
            var shooter = FindAnyObjectByType<CameraShootingConsole>(FindObjectsInactive.Include);
            if (camera == null || shooter == null || _recordingFocus ||
                (_presentation != Presentation.Professional && !OpenPresentation(Presentation.Professional))) return;
            _inspectedCameraConsole = shooter;
            _inspectorPreviewLabel.text = "切换焦距";
            _inspectorEditLabel.text = "切换拍法";
            _inspectorEdit.gameObject.SetActive(true);
            _inspectorReceipt.text = "";
            _inspectorSummary.text = $"当前摄影机\n机位 {shooter.ActiveSlot + 1} · 视角 {camera.fieldOfView:0.#}°";
            ShowCard(InspectorId);
        }

        private void PreviewOrAdjustLens()
        {
            if (_inspectedCameraConsole != null)
            {
                string result = _inspectedCameraConsole.CycleFocalLength();
                InspectCurrentCamera();
                _inspectorReceipt.text = result;
                return;
            }
            var clip = ResolveInspectedClip(out int index);
            if (clip == null) { _inspectorReceipt.text = "找不到这个片段"; return; }
            var timeline = _inspectedTimeline.ProjectDirector;
            if (timeline == null) return;
            timeline.Pause();
            timeline.Seek(_inspectedTimeline.Model.StartTime(index));
            _inspectorReceipt.text = $"已定位到 {timeline.currentTime:0.##} 秒";
        }

        private void EditInspectedClip()
        {
            if (_inspectedCameraConsole != null)
            {
                _inspectorReceipt.text = _inspectedCameraConsole.CycleShootStyle();
                return;
            }
            var clip = ResolveInspectedClip(out int index);
            var dock = FindAnyObjectByType<DirectorDockPanel>(FindObjectsInactive.Include);
            if (clip == null || dock == null) return;
            if (clip.primaryLayer == TimelineTrackLayer.Actor && clip.actorTake != null)
            {
                var timeline = _inspectedTimeline.ProjectDirector;
                if (timeline != null && dock.OpenPoseForTimelineClip(timeline, clip,
                    Mathf.Max(0f, timeline.currentTime - _inspectedTimeline.Model.StartTime(index))))
                    HideAll();
                else _inspectorReceipt.text = "当前片场暂时无法打开这段表演";
                return;
            }

            var shot = FindInspectedShot(clip);
            var table = FindAnyObjectByType<TabletopDirector>();
            if (shot?.camera == null) return;
            if (shot.stage?.IsValid == true && table != null && !table.StageForQueries.Matches(shot.stage))
            {
                _inspectorReceipt.text = "请先切回镜头的拍摄舞台";
                return;
            }
            var bench = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include);
            var camera = bench != null ? bench.library?.ShotCamera : null;
            if (camera == null) return;
            _inspectedTimeline.ProjectDirector?.Pause();
            if (table != null && table.currentMode != TabletopDirector.ScaleMode.Immersive1to1)
                table.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
            shot.camera.ApplyTo(camera);
            HideAll();
            dock.OpenTab(2);
            dock.SetStatus("已恢复这个镜头的摄影机位置，可继续调整并重新拍摄");
        }

        private TimelineClipDto ResolveInspectedClip(out int index)
        {
            index = -1;
            var clips = _inspectedTimeline?.Model?.clips;
            if (clips == null) return null;
            index = clips.FindIndex(clip => clip != null && clip.clipId == _inspectedClip);
            return index < 0 ? null : clips[index];
        }

        private static ShotData FindInspectedShot(TimelineClipDto clip)
        {
            var bench = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include);
            return bench != null ? bench.library?.Find(clip.shotId) : null;
        }
    }
}
