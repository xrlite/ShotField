using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class WelcomeHubOverlay
    {
        public static float YawAngleTo(Vector3 headForward, Vector3 headToPanel)
        {
            var f = new Vector3(headForward.x, 0f, headForward.z);
            var d = new Vector3(headToPanel.x, 0f, headToPanel.z);
            if (f.sqrMagnitude < 1e-4f || d.sqrMagnitude < 1e-4f) return 0f;
            return Vector3.Angle(f, d);
        }

        public static bool IsOutOfRange(Vector3 headPosition, Vector3 anchorHeadPosition)
            => (headPosition - anchorHeadPosition).sqrMagnitude > ReplaceDistance * ReplaceDistance;

        public static bool ShouldRepose(float secondsOffAngle, bool outOfRange)
            => outOfRange || secondsOffAngle >= ReangleHoldSeconds;

        public static float ReposeSmooth(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        public static bool IsHeadPoseValid(Vector3 headPosition) => headPosition.y >= MinValidHeadY;

        public static bool IsVerticalDrift(Vector3 panelPosition, Vector3 headPosition, Vector3 headForward)
            => Mathf.Abs(panelPosition.y - FrontOfHead(headPosition, headForward).y) > MaxVerticalDrift;

        public static Vector3 FrontOfHead(Vector3 headPosition, Vector3 headForward)
        {
            // Keep the panel on the actual gaze ray. Flattening pitch made the hub
            // disappear when the emulator headset started pitched down (vp.y=0.909).
            var fwd = headForward.sqrMagnitude > 1e-4f ? headForward.normalized : Vector3.forward;
            return headPosition + fwd * AnchorDistance + Vector3.up * AnchorEyeRise;
        }
        private bool _checkedEmulatorPitch;

        private void CheckEmulatorStartupPose()
        {
            if (_checkedEmulatorPitch || Application.isEditor || !XrEmulatorHeightCompensator.IsEmulator ||
                _head == null || !IsHeadPoseValid(_head.position)) return;
            var inputs = new System.Collections.Generic.List<UnityEngine.XR.XRInputSubsystem>();
            SubsystemManager.GetSubsystems(inputs);
            foreach (var input in inputs)
            {
                if (!input.running) continue;
                _checkedEmulatorPitch = true;
                if (_head.forward.y > 0.34f)
                    Debug.Log($"[WelcomePose] emulatorUp={_head.forward.y:F2} recenterAccepted={input.TryRecenter()}");
                return;
            }
        }

    }
}
