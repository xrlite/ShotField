using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ShotField.RuntimeUI
{
    public sealed partial class SpatialBlockCard
    {
        private void BuildTopSheen()
        {
            var go = RuntimeUiFactory.CreatePanel(transform, "TopSheen", new Color(1f, 1f, 1f, 0.05f),
                new Vector2(0f, PixelSize.y * 0.5f - 2f), new Vector2(PixelSize.x - 44f, 2f));
            var img = go.GetComponent<Image>();
            img.sprite = SpatialUiKit.Rounded(1); img.type = Image.Type.Sliced;
            img.raycastTarget = false;
        }

        private void BuildScaleHandle()
        {
            var go = new GameObject("ScaleHandle", typeof(RectTransform), typeof(Image),
                typeof(BoxCollider), typeof(Rigidbody), typeof(XRGrabInteractable), typeof(CardScaleHandle));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-28f, 24f); rt.sizeDelta = new Vector2(40f, 40f);
            var handleImg = go.GetComponent<Image>();
            handleImg.sprite = SpatialUiKit.Rounded(SpatialUiKit.CornerControl);
            handleImg.type = Image.Type.Sliced;
            handleImg.color = new Color(0.95f, 0.94f, 0.91f, 0.65f);
            handleImg.enabled = false;
            go.GetComponent<BoxCollider>().size = new Vector3(56f, 56f, 20f);
            var body = go.GetComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
            var grab = go.GetComponent<XRGrabInteractable>(); grab.movementType = XRGrabInteractable.MovementType.Instantaneous; grab.throwOnDetach = false;
            grab.hoverEntered.AddListener(_ => handleImg.enabled = true);
            grab.hoverExited.AddListener(_ => handleImg.enabled = grab.isHovered || grab.isSelected);
            grab.selectExited.AddListener(_ => handleImg.enabled = grab.isHovered);
            go.GetComponent<CardScaleHandle>().Bind(this);
        }

        /// <summary>时间轴是主卡：最近、最大。两侧副卡依次后退，用 Z 深度而不是靠缩放来分层。</summary>
        public float DefaultDistance() =>
            CardId == ThreeCardWorkspace.TimelineId ? 1.35f :
            (CardId == ThreeCardWorkspace.MonitorId ? 1.50f : 1.62f);

        /// <summary>底部抓取柄，使用卡片的 XR 抓取碰撞体。</summary>
        private void BuildGrabPill()
        {
            var go = RuntimeUiFactory.CreatePanel(transform, "GrabPill",
                new Color(0.95f, 0.94f, 0.91f, 0.85f),
                new Vector2(0f, -PixelSize.y * 0.5f + 11f), new Vector2(64f, 5f));
            _grabPill = (RectTransform)go.transform;
            var img = go.GetComponent<Image>();
            img.sprite = SpatialUiKit.Rounded(3);
            img.type = Image.Type.Sliced;
            img.raycastTarget = false;
            img.enabled = false;
            _grab.hoverEntered.AddListener(_ => img.enabled = true);
            _grab.hoverExited.AddListener(_ => img.enabled = _grab.isHovered || IsGrabbed);
            _grab.selectExited.AddListener(_ => img.enabled = _grab.isHovered);
        }

        public void Recenter()
        {
            if (Registry == null && OnRecenterFallback != null) { OnRecenterFallback.Invoke(this); return; }
            RestoreDefaultDistance(DefaultDistance());
            Layout();
        }

        public void SetDistance(float distance)
        {
            if (HeadAnchor == null) return;
            CurrentDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);
            if (Slot != null)
            {
                Slot.preferredDistance = CurrentDistance;
                Slot.sizeMeters = PixelSize * transform.localScale.x;
                Slot.HasUserPlacement = true;
            }
            Vector3 dir = transform.position - HeadAnchor.position;
            if (dir.sqrMagnitude < 0.0001f) dir = HeadAnchor.forward;
            transform.position = HeadAnchor.position + dir.normalized * CurrentDistance;
        }
        internal void RestoreDefaultDistance(float distance)
        {
            CurrentDistance = distance;
            transform.localScale = Vector3.one * 0.001f;
            if (Slot == null) return;
            Slot.preferredDistance = distance;
            Slot.sizeMeters = PixelSize * 0.001f;
            Slot.HasUserPlacement = false;
        }
        public void Snap()
        {
            if (DistanceSteps == null || DistanceSteps.Length == 0) return;
            float nearest = DistanceSteps[0]; float delta = Mathf.Abs(CurrentDistance - nearest);
            for (int i = 1; i < DistanceSteps.Length; i++)
            {
                float candidate = Mathf.Abs(CurrentDistance - DistanceSteps[i]);
                if (candidate < delta) { nearest = DistanceSteps[i]; delta = candidate; }
            }
            SetDistance(nearest);
        }
        public void RebindHead(Transform head)
        {
            HeadAnchor = head;
            if (Canvas != null && head != null && head.TryGetComponent<Camera>(out var camera))
                Canvas.worldCamera = camera;
            if (IsOpen) Layout();
        }

        public void FaceHead()
        {
            if (HeadAnchor == null) return;
            Vector3 away = transform.position - HeadAnchor.position; away.y = 0f;
            if (away.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
        }
        private void OnGrabEnter(SelectEnterEventArgs args)
        {
            _grabStart = new Pose(transform.position, transform.rotation);
            IsGrabbed = true;
            if (_raycaster != null) _raycaster.enabled = false;
            if (TryGetComponent<UnityEngine.UI.GraphicRaycaster>(out var mouse)) mouse.enabled = false;
        }
        private void OnGrabExit(SelectExitEventArgs args)
        {
            IsGrabbed = false;
            if (_raycaster != null) _raycaster.enabled = true;
            if (TryGetComponent<UnityEngine.UI.GraphicRaycaster>(out var mouse)) mouse.enabled = true;
            if (args.isCanceled)
            {
                transform.SetPositionAndRotation(_grabStart.position, _grabStart.rotation);
                return;
            }
            if (HeadAnchor == null) return;
            SetDistance(Vector3.Distance(HeadAnchor.position, transform.position));
        }
    }
}
