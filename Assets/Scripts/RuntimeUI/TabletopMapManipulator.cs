using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// Pinch-to-scale and one-hand drag-pan for the expanded tabletop map.
    /// Two selecting interactors scale by their distance ratio; one selects and pans on the table plane.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TabletopMapManipulator : MonoBehaviour
    {
        public float minScale = 0.6f;
        public float maxScale = 3f;
        public float panLimit = 1.2f;

        private Transform _map;
        private XRSimpleInteractable _grab;
        private readonly List<IXRSelectInteractor> _selected = new List<IXRSelectInteractor>();
        private float _lastPinch;
        private Vector3 _lastPan;
        private Vector3 _basePos;
        /// <summary>绑定时的基准缩放（沙盘 root 是 0.05）。minScale/maxScale 是相对它的倍率。</summary>
        private float _baseScale = 1f;

        public void Bind(Transform map)
        {
            if (map == null || _map == map) return;
            _map = map;
            _basePos = map.localPosition;
            _baseScale = Mathf.Abs(map.localScale.x) > 1e-5f ? Mathf.Abs(map.localScale.x) : 1f;
            _grab = map.GetComponent<XRSimpleInteractable>();
            if (_grab == null) _grab = map.gameObject.AddComponent<XRSimpleInteractable>();
            _grab.selectMode = InteractableSelectMode.Multiple;
            _grab.selectEntered.AddListener(OnEnter);
            _grab.selectExited.AddListener(OnExit);
        }

        private void OnEnter(SelectEnterEventArgs args)
        {
            var interactor = args.interactorObject as IXRSelectInteractor;
            if (interactor == null) return;
            if (!_selected.Contains(interactor)) _selected.Add(interactor);
            _lastPinch = PinchDistance();
            _lastPan = PrimaryPose();
        }

        private void OnExit(SelectExitEventArgs args)
        {
            var interactor = args.interactorObject as IXRSelectInteractor;
            if (interactor == null) return;
            _selected.Remove(interactor);
            _lastPinch = PinchDistance();
            _lastPan = PrimaryPose();
        }

        private void Update()
        {
            if (_map == null || _selected.Count == 0) return;
            if (_selected.Count >= 2)
            {
                float d = PinchDistance();
                if (_lastPinch > 0.001f && d > 0.001f)
                {
                    // minScale/maxScale 是「相对基准的倍率」（默认 0.6×–3.0×），不是绝对 localScale。
                    // 原写法直接把 0.05 的基准 clamp 到 0.6–2.0，等于放大 12–40 倍，沙盘会飞出桌面。
                    ZoomBy(d / _lastPinch);
                }
                _lastPinch = d;
            }
            else
            {
                Vector3 p = PrimaryPose();
                Vector3 delta = p - _lastPan;
                delta.y = 0f;
                Vector3 next = _map.localPosition + (_map.parent != null ?
                    _map.parent.InverseTransformVector(delta) : delta);
                Vector3 off = next - _basePos;
                off.y = 0f;
                if (off.magnitude > panLimit) next = _basePos + off.normalized * panLimit + Vector3.up * (next.y - _basePos.y);
                _map.localPosition = next;
                _lastPan = p;
            }
        }

        public void ZoomBy(float ratio)
        {
            if (_map == null || ratio <= 0f) return;
            float scale = Mathf.Clamp(_map.localScale.x * ratio, _baseScale * minScale, _baseScale * maxScale);
            _map.localScale = Vector3.one * scale;
        }

        internal void GetMapProjection(Vector3 anchor, out Vector3 origin, out float ratio)
        {
            origin = anchor;
            ratio = 1f;
            if (_map == null) return;
            ratio = _map.localScale.x / _baseScale;
            var baseline = _map.parent != null ? _map.parent.TransformPoint(_basePos) : _basePos;
            origin = _map.position + (anchor - baseline) * ratio;
        }

        private float PinchDistance()
        {
            if (_selected.Count < 2) return 0f;
            return Vector3.Distance(PoseOf(_selected[0]), PoseOf(_selected[1]));
        }

        private Vector3 PrimaryPose() => _selected.Count > 0 ? PoseOf(_selected[0]) : Vector3.zero;

        private static Vector3 PoseOf(IXRSelectInteractor interactor)
        {
            var tf = interactor as Component;
            return tf != null ? tf.transform.position : Vector3.zero;
        }
    }
}
