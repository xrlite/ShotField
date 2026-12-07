using UnityEngine;
using UnityEngine.Subsystems;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
#if XR_HAND
using UnityEngine.XR.Hands;
#endif

namespace ShotField.RuntimeUI
{
    public sealed partial class WorldOrbHandBridge
    {
        private void CheckHand(Vector3 orbPos, ref float bestDist, ref SceneOrb best, ref string bestSide, SceneOrb orb)
        {
            if (HandOverride != null)
            {
                float d = Vector3.Distance(orbPos, HandOverride.position);
                if (d < bestDist) { bestDist = d; best = orb; bestSide = "override"; }
                return;
            }
            RefreshHandRefs();
            if (TryGetHandPose("right", out var rp, out _))
            {
                float d = Vector3.Distance(orbPos, rp);
                if (d < bestDist) { bestDist = d; best = orb; bestSide = "right"; }
            }
            if (TryGetHandPose("left", out var lp, out _))
            {
                float d = Vector3.Distance(orbPos, lp);
                if (d < bestDist) { bestDist = d; best = orb; bestSide = "left"; }
            }
        }

        private bool ResolveActiveHand(out Vector3 pos, out bool grabActive)
        {
            if (ActiveHandSide == "override" && HandOverride != null)
            {
                pos = HandOverride.position;
                grabActive = _manualHold || (_snapped != null && _snapped.IsSelected);
                return true;
            }
            RefreshHandRefs();
            if (!TryGetHandPose(ActiveHandSide, out pos, out bool inputGrab))
            {
                grabActive = false;
                return false;
            }
            grabActive = _manualHold || (_snapped != null && _snapped.IsSelected) || inputGrab;
            return true;
        }

        private bool TryGetHandPose(string side, out Vector3 pos, out bool grab)
        {
            grab = false;
            var ctrl = side == "left" ? _leftCtrl : _rightCtrl;
            if (ctrl != null && ctrl.gameObject.activeInHierarchy)
            {
                pos = ctrl.position;
                var node = side == "left" ? XRNode.LeftHand : XRNode.RightHand;
                var dev = InputDevices.GetDeviceAtXRNode(node);
                if (dev.isValid)
                    grab = (dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool trig) && trig) ||
                           (dev.TryGetFeatureValue(CommonUsages.gripButton, out bool grip) && grip);
                return true;
            }
#if XR_HAND
            if (_xrHands != null && _xrHands.running && _rigOrigin != null)
            {
                var hand = side == "left" ? _xrHands.leftHand : _xrHands.rightHand;
                if (hand.isTracked && hand.GetJoint(XRHandJointID.Palm).TryGetPose(out var palm))
                {
                    pos = _rigOrigin.TransformPoint(palm.position);
                    if (hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var thumb) &&
                        hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var index))
                    {
                        float d = Vector3.Distance(thumb.position, index.position);
                        _xrPinching = d < (_xrPinching ? 0.044f : 0.028f);
                        grab = _xrPinching;
                        if (_xrPinching) pos = _rigOrigin.TransformPoint((thumb.position + index.position) * 0.5f);
                    }
                    return true;
                }
            }
#endif
            pos = Vector3.zero;
            return false;
        }

        private void RefreshHandRefs()
        {
            if (Time.unscaledTime < _nextRefScan && (_leftCtrl != null || _rightCtrl != null)) return;
            _nextRefScan = Time.unscaledTime + 1f;
            var cam = Camera.main;
            if (cam != null)
            {
                _rigOrigin = cam.transform.parent != null ? cam.transform.parent : cam.transform.root;
                var root = cam.transform.root;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "RightHandController" || t.name == "Right Controller" || t.name == "XRController_Right")
                        _rightCtrl = t;
                    else if (t.name == "LeftHandController" || t.name == "Left Controller" || t.name == "XRController_Left")
                        _leftCtrl = t;
                }
            }
#if XR_HAND
            if (_xrHands == null || !_xrHands.running)
            {
                SubsystemManager.GetSubsystems(HandSubsystems);
                _xrHands = HandSubsystems.Find(s => s != null && s.running);
            }
#endif
            if (_leftHaptics == null || _rightHaptics == null)
                foreach (var hp in FindObjectsByType<HapticImpulsePlayer>(FindObjectsInactive.Exclude))
                {
                    if (hp.name.Contains("Left") || (hp.transform.parent != null && hp.transform.parent.name.Contains("Left")))
                        _leftHaptics = hp;
                    else if (hp.name.Contains("Right") || (hp.transform.parent != null && hp.transform.parent.name.Contains("Right")))
                        _rightHaptics = hp;
                }
        }

        private void SendHaptic(string side, float amp, float dur)
        {
            var player = side == "left" ? _leftHaptics : _rightHaptics;
            if (player != null) player.SendHapticImpulse(amp, dur);
        }
    }
}
