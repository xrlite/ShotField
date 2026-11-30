using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class WelcomeHubOverlay
    {
        private const float TabletopClearanceMeters = 0.48f;
        private TabletopDirector _clearanceTabletop;

        private Vector3 FrontWithTabletopClearance()
        {
            var target = FrontOfHead(_head.position, _head.forward);
            if (_clearanceTabletop == null) _clearanceTabletop = FindAnyObjectByType<TabletopDirector>();
            if (_clearanceTabletop == null) return target;

            var center = _clearanceTabletop.TabletopAnchor.position;
            var offset = center - target;
            var direction = Vector3.ProjectOnPlane(target - _head.position, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, direction);
            var panel = (RectTransform)transform;
            float halfWidth = panel.rect.width * panel.lossyScale.x * 0.5f;
            float halfHeight = panel.rect.height * panel.lossyScale.y * 0.5f;
            float sideGap = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(offset, right)) - halfWidth);
            float depthGap = Vector3.Dot(offset, direction);
            float upSquared = TabletopClearanceMeters * TabletopClearanceMeters -
                sideGap * sideGap - depthGap * depthGap;
            if (upSquared > 0f)
                target.y = Mathf.Max(target.y, center.y + Mathf.Sqrt(upSquared) + halfHeight);
            return target;
        }
    }
}
