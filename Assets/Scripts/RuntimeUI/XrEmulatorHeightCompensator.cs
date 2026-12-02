using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// PICO Emulator reports controller/hand poses floor-absolute while the headset pose is
    /// offset-relative, so poses under XR_CameraOffset double-count CameraYOffset (hand at ~3.3m).
    /// On x86 emulator builds only, remove that offset after TrackedPoseDriver updates.
    /// Real devices are untouched.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class XrEmulatorHeightCompensator : MonoBehaviour
    {
        public float offset = 1.65f;
        private static bool? _isEmulator;

        public static bool IsEmulator
        {
            get
            {
                if (!_isEmulator.HasValue)
                    _isEmulator = DetectEmulator();
                return _isEmulator.Value;
            }
        }

        private static bool DetectEmulator()
        {
            if (SystemInfo.deviceModel.Contains("x86") || SystemInfo.processorType.Contains("x86"))
                return true;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var build = new AndroidJavaClass("android.os.Build"))
                {
                    string fp = build.GetStatic<string>("FINGERPRINT") ?? "";
                    string hw = build.GetStatic<string>("HARDWARE") ?? "";
                    string model = build.GetStatic<string>("MODEL") ?? "";
                    string product = build.GetStatic<string>("PRODUCT") ?? "";
                    string combined = (fp + " " + hw + " " + model + " " + product).ToLowerInvariant();
                    if (combined.Contains("generic") || combined.Contains("emulator") ||
                        combined.Contains("goldfish") || combined.Contains("ranchu") ||
                        combined.Contains("picosdk") || combined.Contains("x86"))
                        return true;
                }
            }
            catch { }
#endif
            return false;
        }

        private void LateUpdate()
        {
            if (Application.isEditor || !IsEmulator) return;
            var p = transform.localPosition;
            if (p.y > offset * 0.9f)
            {
                p.y -= offset;
                transform.localPosition = p;
            }
        }
    }
}
