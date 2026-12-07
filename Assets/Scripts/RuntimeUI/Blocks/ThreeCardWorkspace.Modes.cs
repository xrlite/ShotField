using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class ThreeCardWorkspace
    {
        public enum Presentation { Scene, Overview, Professional, Review }

        private struct CardPresentation
        {
            internal bool open, pinned;
            internal Pose pose;
            internal Vector3 scale;
            internal Vector2 size;
            internal float distance;

            internal static CardPresentation Capture(SpatialBlockCard card) => new CardPresentation
            {
                open = card.IsOpen, pinned = card.Slot.HasUserPlacement,
                pose = new Pose(card.transform.position, card.transform.rotation),
                scale = card.transform.localScale, size = card.PixelSize,
                distance = card.Slot.preferredDistance
            };

            internal void Restore(SpatialBlockCard card)
            {
                card.SetOpen(open);
                if (card.PixelSize != size) card.SetSize(size);
                card.transform.SetPositionAndRotation(pose.position, pose.rotation);
                card.transform.localScale = scale;
                card.Slot.preferredDistance = distance;
                card.Slot.sizeMeters = size * scale.x;
            }
        }

        private Presentation _presentation;
        private Presentation _beforeReview;
        private readonly string[] _presentationCards = { MonitorId, TimelineId, DrawerId, InspectorId };
        private readonly CardPresentation[] _reviewReturn = new CardPresentation[4];
        private SpatialLeftNavBar _reviewNav;
        public Presentation CurrentPresentation => _presentation;
        public bool IsReviewing => _presentation == Presentation.Review;

        internal bool OpenPresentation(Presentation presentation)
        {
            if (_recordingFocus || AnyGrabbed() || WelcomeHubOverlay.IsOpen) return false;
            if (presentation == Presentation.Review && IsReviewing) return true;
            var monitorCard = GetCard(MonitorId);
            var timelineCard = GetCard(TimelineId);
            var drawer = GetCard(DrawerId);
            if (monitorCard == null || timelineCard == null || drawer == null) return false;
            if (_registry != null) _registry.DeferringLayout = true;
            try
            {
                if (IsReviewing) RestoreReviewLayout();
                if (presentation == Presentation.Review)
                {
                    _beforeReview = _presentation;
                    for (int i = 0; i < _presentationCards.Length; i++)
                        _reviewReturn[i] = CardPresentation.Capture(GetCard(_presentationCards[i]));
                    _reviewNav = FindAnyObjectByType<SpatialLeftNavBar>();
                    if (_reviewNav != null) _reviewNav.gameObject.SetActive(false);
                }

                _presentation = presentation;
                CloseDirectorDock();
                bool professional = presentation == Presentation.Professional;
                timelineCard.SetOpen(professional);
                drawer.SetOpen(professional);
                GetCard(InspectorId)?.SetOpen(false);
                monitorCard.SetOpen(true);
                if (IsReviewing)
                {
                    monitorCard.Slot.HasUserPlacement = false;
                    monitorCard.SetSize(new Vector2(1440f, 860f));
                }
                AnyOpen = IsOpen(MonitorId) || IsOpen(TimelineId) || IsOpen(DrawerId) || IsOpen(InspectorId);
            }
            finally
            {
                if (_registry != null) _registry.DeferringLayout = false;
            }
            _registry?.Layout();
            PublishPresentation();
            return true;
        }

        public void HideAll()
        {
            if (IsReviewing) RestoreReviewLayout();
            _presentation = Presentation.Scene;
            foreach (var card in _cards.Values) if (card != null) card.SetOpen(false);
            AnyOpen = false;
            LastNote = "三卡已收纳";
            GetCard(MonitorId)?.GetComponent<MonitorCardView>()?.RefreshWorkspacePresentation();
            Changed?.Invoke();
        }

        internal void ExitReview()
        {
            if (!IsReviewing) return;
            RestoreReviewLayout();
            PublishPresentation();
        }

        private void RestoreReviewLayout()
        {
            _presentation = _beforeReview;
            foreach (string id in _presentationCards) GetCard(id).Slot.HasUserPlacement = true;
            for (int i = 0; i < _presentationCards.Length; i++)
                _reviewReturn[i].Restore(GetCard(_presentationCards[i]));
            for (int i = 0; i < _presentationCards.Length; i++)
                GetCard(_presentationCards[i]).Slot.HasUserPlacement = _reviewReturn[i].pinned;
            if (_reviewNav != null) _reviewNav.gameObject.SetActive(true);
            _reviewNav = null;
        }

        private void PublishPresentation()
        {
            AnyOpen = IsOpen(MonitorId) || IsOpen(TimelineId) || IsOpen(DrawerId) || IsOpen(InspectorId);
            var view = GetCard(MonitorId)?.GetComponent<MonitorCardView>();
            view?.RefreshWorkspacePresentation();
            _monitor?.RequestRender();
            LastNote = _presentation switch
            {
                Presentation.Overview => "总览",
                Presentation.Professional => "专业工作区",
                Presentation.Review => "沉浸审片",
                _ => "已返回片场"
            };
            Changed?.Invoke();
        }

        private bool PlacePresentationSlot(BlockPanelSlot slot)
        {
            if (_presentation == Presentation.Scene || _head == null) return false;
            float distance = 1.75f, y = 0.10f, yaw = 0f, scale = 0.001f;
            switch (_presentation)
            {
                case Presentation.Overview:
                    if (slot.Id != MonitorId) return false;
                    yaw = 8f;
                    scale = 0.00125f;
                    break;
                case Presentation.Professional:
                    if (slot.Id == MonitorId) y = 0.24f;
                    if (slot.Id == TimelineId) { y = -0.47f; distance = 1.90f; }
                    if (slot.Id == DrawerId) { yaw = -31f; distance = 1.90f; }
                    if (slot.Id == InspectorId) { yaw = 28f; distance = 1.80f; }
                    break;
                case Presentation.Review:
                    if (slot.Id != MonitorId) return false;
                    distance = 1.55f;
                    y = 0f;
                    break;
            }

            var preview = Application.isEditor && !UnityEngine.XR.XRSettings.isDeviceActive ? Camera.main : null;
            if (preview != null && preview.name == "PrevisSandboxCamera") return PlaceEditorPreview(slot, preview, distance);
            Vector3 flatForward = Vector3.ProjectOnPlane(_head.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;
            flatForward.Normalize();
            var direction = Quaternion.AngleAxis(yaw, Vector3.up) * flatForward;
            var position = _head.position + direction * distance + Vector3.up * y;
            if (_presentation == Presentation.Overview || _presentation == Presentation.Professional)
                position = AvoidSceneOcclusion(_head.position, flatForward, position, ref direction, y, distance);
            Vector3 lookDir = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (lookDir.sqrMagnitude < 0.0001f) lookDir = flatForward;
            slot.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookDir.normalized, Vector3.up));
            slot.transform.localScale = Vector3.one * scale;
            var card = GetCard(slot.Id);
            slot.sizeMeters = card.PixelSize * scale;
            slot.preferredDistance = Vector3.Distance(_head.position, position);
            return true;
        }
        private bool PlaceEditorPreview(BlockPanelSlot slot, Camera camera, float distance)
        {
            bool side = slot.Id == DrawerId || slot.Id == InspectorId;
            bool timeline = slot.Id == TimelineId;
            bool professional = _presentation == Presentation.Professional;
            float x = slot.Id == DrawerId ? 0.16f : slot.Id == InspectorId ? 0.48f : professional ? 0.78f : 0.52f;
            float y = timeline ? 0.23f : professional && !side ? 0.75f : slot.Id == DrawerId ? 0.29f : 0.50f;
            distance = Mathf.Max(camera.nearClipPlane + 0.12f, 0.30f);
            Vector3 point = camera.ViewportToWorldPoint(new Vector3(x, y, distance));
            Vector3 topRight = camera.ViewportToWorldPoint(new Vector3(1f, 1f, distance));
            Vector3 bottomLeft = camera.ViewportToWorldPoint(new Vector3(0f, 0f, distance));
            Vector3 span = camera.transform.InverseTransformVector(topRight - bottomLeft);
            Vector2 size = GetCard(slot.Id).PixelSize;
            float scale = Mathf.Min(span.x * (side ? 0.26f : 0.40f) / size.x,
                span.y * (side ? 0.68f : 0.39f) / size.y);
            float parentScale = slot.transform.parent != null ? slot.transform.parent.lossyScale.x : 1f;
            slot.transform.SetPositionAndRotation(point, camera.transform.rotation);
            slot.transform.localScale = Vector3.one * (scale / Mathf.Max(0.001f, parentScale));
            slot.sizeMeters = size * scale;
            slot.preferredDistance = distance;
            return true;
        }
    }
}
