using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR;
using UnityEngine.Subsystems;
using UnityEngine.InputSystem;

namespace ShotField.RuntimeUI
{
    public sealed partial class PalmMenuController
    {
        private const string WristHandKey = "ShotField.DirectorWrist.Right";
        private const float GestureDwell = 0.32f;
        private const float ReleaseDelay = 0.28f;
        private readonly List<XRHandSubsystem> _handSubsystems = new();
        private XRHandSubsystem _wristHands;
        private Sc01CameraModes _filmCamera;
        internal static bool PrefersRightWrist => PlayerPrefs.GetInt(WristHandKey, 0) != 0;

        internal static void SetWristPreference(bool right)
        {
            PlayerPrefs.SetInt(WristHandKey, right ? 1 : 0);
            PlayerPrefs.Save();
            var menu = FindAnyObjectByType<PalmMenuController>();
            if (menu == null || menu._rightWrist == right) return;
            if (menu._state.IsOpen) menu.Close();
            menu.ApplyWristHand(right);
            menu._needsLoweredHand = true;
        }
        private bool _openedByWrist;
        private bool _rightWrist;
        private bool _needsLoweredHand;
        private float _heldSince = -1f;
        private float _invalidSince = -1f;
        private float _nextSubsystemLookup;

        private void Start()
        {
            ApplyWristHand(PrefersRightWrist);
            _performance = FindAnyObjectByType<ActorPossessionController>();
            _filmCamera = FindAnyObjectByType<Sc01CameraModes>(FindObjectsInactive.Include);
            _workspaces = FindAnyObjectByType<ThreeCardWorkspace>();
            // Awake 之后可能才补挂 menuCanvas，这里再兜一次，确保菜单默认不显示（只由掌心唤起）。
            RefreshVisibility();
        }

        private void ApplyWristHand(bool right)
        {
            _rightWrist = right;
            var hand = right ? "RightHand" : "LeftHand";
            bool wasEnabled = _toggle.enabled;
            if (wasEnabled) _toggle.Disable();
            for (int i = _toggle.bindings.Count - 1; i >= 0; i--)
                if (_toggle.bindings[i].path.Contains("Hand}")) _toggle.ChangeBinding(i).Erase();
            _toggle.AddBinding("<XRController>{" + hand + "}/{Menu}");
            _toggle.AddBinding("<XRController>{" + hand + "}/{PrimaryButton}");
            _toggle.AddBinding("<PICO4UltraController>{" + hand + "}/menu");
            _toggle.AddBinding("<PICO4UltraController>{" + hand + "}/primaryButton");
            if (wasEnabled) _toggle.Enable();
        }

        private void UpdateWristGesture()
        {
            // 2026-12-06：没有 XR 设备时手腕锚点会退化成"永远有效"，编辑器 Play 里
            // 停 0.7 s 就自己弹出整块「随身导演」，正好横在沙盘前面——用户说的
            // "腕上工具常驻外露"有一半是这条路径。真机不受影响。
            if (!UnityEngine.XR.XRSettings.isDeviceActive) return;
            if (_state.IsOpen && !_openedByWrist) return;
            bool valid = TryWristAnchor(_state.IsOpen ? 0.40f : 0.72f, out Vector3 anchor);
            float now = Time.unscaledTime;
            if (!valid)
            {
                _heldSince = -1f;
                _needsLoweredHand = false;
                if (_invalidSince < 0f) _invalidSince = now;
                if (_openedByWrist && now - _invalidSince >= ReleaseDelay) Close();
                return;
            }

            _invalidSince = -1f;
            if (_state.IsOpen || _needsLoweredHand) return;
            if (_heldSince < 0f) _heldSince = now;
            if (now - _heldSince < GestureDwell) return;
            _needsLoweredHand = true;
            _heldSince = -1f;
            Open(anchor, true);
        }

        private UnityEngine.XR.Interaction.Toolkit.Interactors.XRPokeInteractor _wristPoke;

        private void LateUpdate()
        {
            var head = CurrentHead();
            bool available = _openedByWrist && _state.IsOpen && _wristHands != null &&
                _wristHands.running && head != null && head.parent != null && menuCanvas != null;
            if (!available) { if (_wristPoke != null) _wristPoke.enabled = false; return; }

            var pressingHand = _rightWrist ? _wristHands.leftHand : _wristHands.rightHand;
            if (!pressingHand.isTracked ||
                !pressingHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var tip))
            {
                if (_wristPoke != null) _wristPoke.enabled = false;
                return;
            }

            var canvas = (RectTransform)menuCanvas.transform;
            var point = head.parent.TransformPoint(tip.position);
            var local = canvas.InverseTransformPoint(point);
            if (!canvas.rect.Contains(new Vector2(local.x, local.y)) ||
                Mathf.Abs(local.z * canvas.lossyScale.z) > 0.065f)
            {
                if (_wristPoke != null) _wristPoke.enabled = false;
                return;
            }

            if (_wristPoke == null)
            {
                var probe = DontSaveMarker.New("DirectorWristPoke");
                probe.SetActive(false);
                probe.transform.SetParent(transform, false);
                _wristPoke = probe.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.XRPokeInteractor>();
                _wristPoke.pokeDepth = 0.036f;
                _wristPoke.interactionLayers = 0;
                _wristPoke.enableUIInteraction = true;
                probe.SetActive(true);
            }
            _wristPoke.transform.SetPositionAndRotation(point, canvas.rotation);
            _wristPoke.enabled = true;
        }

        private bool TryWristAnchor(float palmAngle, out Vector3 position)
        {
            position = Vector3.zero;
            var head = CurrentHead();
            if (head == null || _performance?.IsRecording == true ||
                (_workspaces != null && _workspaces.IsReviewing) ||
                (selectRay != null && selectRay.hasSelection) ||
                (_filmCamera != null && _filmCamera.IsHandlingCamera)) return false;
            if ((_wristHands == null || !_wristHands.running) && Time.unscaledTime >= _nextSubsystemLookup)
            {
                _nextSubsystemLookup = Time.unscaledTime + 1f;
                SubsystemManager.GetSubsystems(_handSubsystems);
                _wristHands = _handSubsystems.Find(subsystem => subsystem != null && subsystem.running);
            }
            if (_wristHands == null || !_wristHands.running || head.parent == null) return false;
            var hand = _rightWrist ? _wristHands.rightHand : _wristHands.leftHand;
            if (!hand.isTracked ||
                !hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out var wrist) ||
                !hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out var index) ||
                !hand.GetJoint(XRHandJointID.LittleProximal).TryGetPose(out var little)) return false;
            var tracking = head.parent;
            Vector3 fingers = (index.position + little.position) * 0.5f - wrist.position;
            Vector3 normal = Vector3.Cross(index.position - little.position, fingers).normalized;
            if (_rightWrist) normal = -normal;
            if (Vector3.Dot(tracking.TransformDirection(normal), Vector3.up) < palmAngle) return false;
            Vector3 wristWorld = tracking.TransformPoint(wrist.position);
            Vector3 toHand = wristWorld - head.position;
            if (toHand.y > -0.08f || toHand.y < -0.80f || toHand.sqrMagnitude > 0.92f * 0.92f ||
                Vector3.Dot(head.forward, toHand) < 0.20f) return false;
            position = wristWorld + Vector3.up * 0.14f;
            return true;
        }

        private bool TryControllerAnchor(out Vector3 position)
        {
            var head = CurrentHead();
            if (head == null) { position = Vector3.zero; return false; }
            var controller = Application.isEditor && !XRSettings.isDeviceActive
                ? head : _rightWrist && rightController != null ? rightController.transform : menuAnchor;
            Vector3 candidate = controller != null ? controller.TransformPoint(localOffset) : Vector3.zero;
            float side = _rightWrist ? 0.23f : -0.23f;
            position = controller == null || controller == head || !controller.gameObject.activeInHierarchy ||
                Vector3.Dot(candidate - head.position, head.forward) < 0.28f
                ? head.TransformPoint(new Vector3(side, -0.095f, 0.72f)) : candidate;
            return true;
        }

        private void PinMenu(Vector3 position)
        {
            var head = CurrentHead();
            if (head == null) return;
            if (head.TryGetComponent<Camera>(out var camera)) menuCanvas.worldCamera = camera;
            var away = position - head.position;
            if (away.sqrMagnitude < 0.05f) away = head.forward;
            menuCanvas.transform.SetPositionAndRotation(position, Quaternion.LookRotation(away.normalized, head.up));
        }

        private Transform CurrentHead()
        {
            if (Application.isEditor && !XRSettings.isDeviceActive && Camera.main != null) return Camera.main.transform;
            return headAnchor != null ? headAnchor : Camera.main != null ? Camera.main.transform : null;
        }
    }
}
