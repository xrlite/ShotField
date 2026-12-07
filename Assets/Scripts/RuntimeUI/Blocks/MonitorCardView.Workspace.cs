using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Presentation = ShotField.RuntimeUI.ThreeCardWorkspace.Presentation;

namespace ShotField.RuntimeUI
{
    public sealed partial class MonitorCardView
    {
        private ThreeCardWorkspace _workspace;
        private DirectorTimeline _workspaceTimeline;
        private GameObject _layoutChoices;
        private GameObject _reviewTransport;
        private GameObject _monitorTools;
        private GameObject _workspaceGrip;
        private GameObject _workspaceScale;
        private BoxCollider _workspaceGripCollider;
        private TMP_Text _workspaceStatus;
        private TMP_Text _reviewPlayText;
        private Slider _reviewSeek;
        private bool _wasInReview;
        private bool _wallWasOpen;
        private bool _gridWasOpen;

        private void BuildWorkspaceControls(Transform root, Transform tools)
        {
            if (_workspace == null) return;
            _monitorTools = tools.gameObject;
            _workspaceGrip = _card.transform.Find("GripBand")?.gameObject;
            _workspaceScale = _card.transform.Find("ScaleHandle")?.gameObject;
            _workspaceGripCollider = _card.GetComponent<BoxCollider>();
            var layout = ToolBtn(tools, "MonitorWorkspaceBtn", "布局", 82f,
                () => _layoutChoices.SetActive(!_layoutChoices.activeSelf));
            layout.transform.SetAsLastSibling();

            _layoutChoices = SpatialUiKit.Surface(root, "WorkspaceLayoutChoices", new Vector2(0f, -32f),
                new Vector2(520f, 92f), SpatialUiKit.CornerCard, SpatialUiKit.Window, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            _layoutChoices.GetComponent<Image>().raycastTarget = true;
            _layoutChoices.transform.SetAsLastSibling();
            AddLayoutOption("WorkspaceOverviewBtn", "总览", -164f, Presentation.Overview);
            AddLayoutOption("WorkspaceProfessionalBtn", "专业展开", 0f, Presentation.Professional);
            AddLayoutOption("WorkspaceReviewBtn", "沉浸审片", 164f, Presentation.Review);
            _layoutChoices.SetActive(false);

            _reviewTransport = SpatialUiKit.Surface(root, "WorkspaceReviewTransport", Vector2.zero,
                new Vector2(736f, 72f), SpatialUiKit.CornerCard, SpatialUiKit.Window, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            var transport = (RectTransform)_reviewTransport.transform;
            transport.anchorMin = new Vector2(0.5f, 0f);
            transport.anchorMax = transport.anchorMin;
            transport.anchoredPosition = new Vector2(0f, 34f);
            var play = SpatialUiKit.Button(transport, "WorkspaceReviewPlayBtn", "播放", new Vector2(-294f, 0f),
                new Vector2(120f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, () => _workspaceTimeline?.TogglePlay());
            _reviewPlayText = play.GetComponentInChildren<TMP_Text>();
            _reviewSeek = BuildReviewSeek(transport);
            _workspaceStatus = RuntimeUiFactory.CreateTmpLabel(transport, "WorkspaceReviewClock", "0:00",
                (int)SpatialUiKit.Caption, new Vector2(153f, 0f), new Vector2(144f, 42f), SpatialUiKit.TextPrimary);
            SpatialUiKit.Button(transport, "WorkspaceReviewExitBtn", "退出审片", new Vector2(284f, 0f),
                new Vector2(144f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, _workspace.ExitReview);
            _reviewTransport.SetActive(false);
        }

        private void AddLayoutOption(string id, string label, float x, Presentation presentation)
        {
            SpatialUiKit.Button(_layoutChoices.transform, id, label, new Vector2(x, 0f),
                new Vector2(150f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, () =>
                {
                    if (_workspace.OpenPresentation(presentation)) _layoutChoices.SetActive(false);
                });
        }

        private Slider BuildReviewSeek(Transform parent)
        {
            var go = RuntimeUiFactory.CreatePanel(parent, "WorkspaceReviewSeek", Color.clear,
                new Vector2(-78f, 0f), new Vector2(270f, 48f));
            var bar = SpatialUiKit.Surface(go.transform, "SeekTrack", Vector2.zero,
                new Vector2(270f, 6f), 3, SpatialUiKit.TextSecondary);
            bar.GetComponent<Image>().raycastTarget = false;
            var handle = SpatialUiKit.Surface(go.transform, "SeekThumb", Vector2.zero,
                new Vector2(22f, 22f), 11, SpatialUiKit.Gold);
            handle.GetComponent<Image>().raycastTarget = false;
            var slider = go.AddComponent<Slider>();
            slider.handleRect = (RectTransform)handle.transform;
            slider.onValueChanged.AddListener(value => _workspaceTimeline?.SeekNormalized(value));
            return slider;
        }

        internal void RefreshWorkspacePresentation()
        {
            if (_workspace == null || _reviewTransport == null) return;
            bool review = _workspace.IsReviewing;
            _layoutChoices.SetActive(false);
            _monitorTools.SetActive(!review);
            _reviewTransport.SetActive(review);
            if (_workspaceGrip != null) _workspaceGrip.SetActive(!review);
            if (_workspaceScale != null) _workspaceScale.SetActive(!review);
            if (_workspaceGripCollider != null) _workspaceGripCollider.enabled = !review;
            if (review != _wasInReview)
            {
                if (review)
                {
                    _wallWasOpen = _reviewPanel != null && _reviewPanel.activeSelf;
                    _gridWasOpen = _framingGrid != null && _framingGrid.activeSelf;
                }
                if (_reviewPanel != null) _reviewPanel.SetActive(!review && _wallWasOpen);
                if (_framingGrid != null) _framingGrid.SetActive(!review && _gridWasOpen);
                _wasInReview = review;
            }
            bool overview = _workspace.CurrentPresentation == Presentation.Overview;
            foreach (string id in new[] { "AspectWide", "AspectPortrait", "CameraInspectBtn", "ReviewVideo" })
            {
                var tool = _monitorTools.transform.Find(id);
                if (tool != null) tool.gameObject.SetActive(!overview);
            }
            SyncWorkspacePlayback();
        }

        private void SyncWorkspacePlayback()
        {
            if (_workspace == null || _workspaceTimeline == null || _reviewSeek == null) return;
            if (_workspace.IsReviewing)
            {
                var duration = System.TimeSpan.FromSeconds(Mathf.Max(0f, _workspaceTimeline.duration));
                var position = System.TimeSpan.FromSeconds(Mathf.Max(0f, _workspaceTimeline.currentTime));
                _reviewSeek.SetValueWithoutNotify(_workspaceTimeline.NormalizedTime);
                _workspaceStatus.SetText("{0:00}:{1:00} / {2:00}:{3:00}", (float)position.Minutes,
                    (float)position.Seconds, (float)duration.Minutes, (float)duration.Seconds);
                _reviewPlayText.text = _workspaceTimeline.isPlaying ? "暂停" : "播放";
            }
            else if (_workspace.CurrentPresentation == Presentation.Overview)
            {
                var selected = _workbench?.SelectedShot;
                _status.text = selected != null
                    ? $"{selected.shotId} · {_workspaceTimeline.currentTime:0.0}s"
                    : $"项目总览 · {_workspaceTimeline.currentTime:0.0}s";
            }
        }
    }
}
