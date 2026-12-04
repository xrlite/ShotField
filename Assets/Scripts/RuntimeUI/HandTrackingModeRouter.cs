using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Subsystems;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// OS 6 input router: when hands are tracked, the UI ray uses the Eye Gaze pose
    /// (the same target as the system gaze dot) and either-hand pinch confirms it.
    /// Falls back to the hand pointer ray only when eye gaze is unavailable.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class HandTrackingModeRouter : MonoBehaviour
    {
        private static readonly List<XRHandSubsystem> Subsystems = new List<XRHandSubsystem>();
        private XRHandSubsystem _hands;
        private bool _leftHand;
        private bool _rightHand;
        private int _mode = -1;
        private float _nextUiCheck;
        private bool _rebindOnFocus;
        private bool _recoveryReported;
        private readonly List<XRRayInteractor> _uiRays = new();

        public GameObject leftController;
        public GameObject rightController;
        public GameObject leftHand;
        public GameObject rightHand;
        public GameObject gazeRay;

        public bool LeftHandActive => _leftHand;
        public bool RightHandActive => _rightHand;

        private void Update()
        {
            if (_hands == null || !_hands.running)
            {
                SubsystemManager.GetSubsystems(Subsystems);
                _hands = Subsystems.Find(s => s != null && s.running);
            }

            bool left = _hands != null && _hands.leftHand.isTracked;
            bool right = _hands != null && _hands.rightHand.isTracked;
            _leftHand = left;
            _rightHand = right;
            bool gaze = GazeTracked();
            int next = left || right ? (gaze ? 2 : 1) : 0;
            bool routeChanged = next != _mode;
            _mode = next;
            routeChanged |= SetActive(leftController, next == 0 || ControllerTracked(UnityEngine.XR.XRNode.LeftHand));
            routeChanged |= SetActive(rightController, next == 0 || ControllerTracked(UnityEngine.XR.XRNode.RightHand));
            routeChanged |= SetActive(leftHand, next == 1 && left);
            routeChanged |= SetActive(rightHand, next == 1 && right);
            routeChanged |= SetActive(gazeRay, next == 2);
            if (routeChanged)
            {
                CacheUiRays();
                Debug.Log($"[InputModeRouter] mode={(next == 2 ? "GazePinch" : next == 1 ? "HandPointer" : "Controller")} left={left} right={right} gaze={gaze}");
            }
            if (Time.unscaledTime >= _nextUiCheck && Application.isFocused) CheckUiBinding();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused) { _rebindOnFocus = true; _nextUiCheck = 0f; }
        }

        private void CacheUiRays()
        {
            _uiRays.Clear();
            foreach (var root in new[] { leftController, rightController, leftHand, rightHand, gazeRay })
                if (root != null) _uiRays.AddRange(root.GetComponentsInChildren<XRRayInteractor>(true));
        }

        private void CheckUiBinding()
        {
            _nextUiCheck = Time.unscaledTime + 2f;
            var module = EventSystem.current?.GetComponent<XRUIInputModule>();
            if (module == null || !module.isActiveAndEnabled || !module.enableXRInput) return;
            int missing = 0;
            foreach (var ray in _uiRays)
            {
                if (ray == null || !ray.isActiveAndEnabled || !ray.enableUIInteraction) continue;
                bool hasModel = ray.TryGetUIModel(out _);
                if (hasModel && !_rebindOnFocus) continue;
                if (hasModel) module.UnregisterInteractor(ray);
                module.RegisterInteractor(ray);
                if (!hasModel) missing++;
            }
            if (missing > 0 && !_recoveryReported)
            {
                Debug.Log($"[XR-INPUT-HEARTBEAT] missing={missing} action=rebind");
                var dock = FindAnyObjectByType<DirectorDockPanel>();
                if (dock != null && dock.IsOpen) dock.SetStatus("正在恢复指向操作，请再试一次");
            }
            _recoveryReported = missing > 0;
            _rebindOnFocus = false;
        }

        private static bool ControllerTracked(UnityEngine.XR.XRNode node)
        {
            var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
            return device.isValid && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked)
                && tracked;
        }

        private bool GazeTracked()
        {
            if (gazeRay == null) return false;
            var pose = gazeRay.GetComponent<TrackedPoseDriver>();
            var action = pose != null ? pose.trackingStateInput.action : null;
            if (action == null || !action.enabled || action.activeControl == null) return false;
            return action.activeControl.valueType == typeof(int)
                ? (action.ReadValue<int>() & 3) == 3
                : action.activeControl.valueType == typeof(float) && action.ReadValue<float>() > 0.5f;
        }

        private static bool SetActive(GameObject go, bool active)
        {
            if (go == null || go.activeSelf == active) return false;
            go.SetActive(active);
            return true;
        }
    }
}
