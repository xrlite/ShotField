using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class ScaleToggleCapsule
    {
        private const float Distance = 1.05f;
        private const float DownOffset = -0.62f;
        private const float ImmersiveDrop = -0.66f;
        private const float ImmersiveDistance = 0.98f;

        private void PlaceInComfortZone()
        {
            if (_head == null) return;
#if UNITY_EDITOR
            if (Time.frameCount <= 12 && (Time.frameCount <= 3 || Time.frameCount == 10))
                Debug.Log($"[COMFORT] f={Time.frameCount} head={_head.name}@{_head.position:F3} cap={transform.position:F3} " +
                          $"dock={(_dock != null ? _dock.transform.position.ToString("F3") : "null")} open={(_dock != null && _dock.IsOpen)}");
#endif
            // 等追踪位姿有效再放置，防止界面在首帧出现在脚下。
            if (_head.position.y < 0.30f) return;
            Vector3 fwd = new Vector3(_head.forward.x, 0f, _head.forward.z);
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            bool immersive = _tabletop != null &&
                             _tabletop.currentMode == TabletopDirector.ScaleMode.Immersive1to1;
            bool downwardMini = !immersive && _head.forward.y < -0.15f;
            float dist = immersive ? ImmersiveDistance : (downwardMini ? 0.68f : Distance);
            transform.localScale = Vector3.one * (immersive ? 0.00088f : (downwardMini ? 0.00072f : 0.00082f));
            float drop = immersive ? ImmersiveDrop : (downwardMini ? -0.32f : DownOffset);
            float pitchDrop = downwardMini ? Mathf.Clamp(_head.forward.y, -0.58f, 0f) * dist : 0f;
            Vector3 target = _head.position + fwd * dist + Vector3.up * (drop + pitchDrop);
            // 1:1 下整体左移到画面左下角，把正中让给演员。
            if (immersive)
            {
                target += Vector3.Cross(Vector3.up, fwd) * (dist * -0.42f);
                target.y += 0.34f;
            }
            if (downwardMini && _tabletop != null)
                target.y = Mathf.Max(target.y, _tabletop.TabletopAnchor.position.y + 0.04f);
            transform.position = transform.position.sqrMagnitude < 0.01f
                ? target
                : Vector3.Lerp(transform.position, target, Time.deltaTime * 8f);
            Vector3 look = transform.position - _head.position;
            if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
            // 只在「关→开」那一刻摆一次，之后位置归用户拖拽。
            bool dockOpen = _dock != null && _dock.IsOpen;
            if (_dock != null && dockOpen && !_dockWasOpen) _dock.PlaceForEye(_head.position);
            _dockWasOpen = dockOpen;
            if (_controls != null)
                _controls.anchoredPosition3D = _dock != null && _dock.IsOpen ? new Vector3(0f, -260f, 180f) : Vector3.zero;
            KeepControlsVisible();
            UpdateRecordingStrip();
        }

        private void ResolveRefs()
        {
            if ((_head == null || _head.position.y < 0.30f) && Camera.main != null)
                _head = Camera.main.transform;
            if (_tabletop == null) _tabletop = FindAnyObjectByType<TabletopDirector>();
            if (_fade == null) _fade = FindAnyObjectByType<StudioFadeTransition>();
            if (_cards == null) _cards = FindAnyObjectByType<ThreeCardWorkspace>();
        }
    }
}
