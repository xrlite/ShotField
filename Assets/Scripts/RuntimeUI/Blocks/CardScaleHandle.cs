using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ShotField.RuntimeUI
{
    /// <summary>卡片右缘缩放手柄：拖动改变窗口逻辑宽高（内容自适应），而非只推拉距离。</summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public sealed class CardScaleHandle : MonoBehaviour
    {
        private SpatialBlockCard _card;
        private XRGrabInteractable _grab;
        private bool _scaling;
        private Vector2 _startSize;
        private float _startLocalX;

        public void Bind(SpatialBlockCard card)
        {
            _card = card;
            _grab = GetComponent<XRGrabInteractable>();
        }

        private void OnEnable()
        {
            if (_grab == null) _grab = GetComponent<XRGrabInteractable>();
            _grab.selectEntered.AddListener(OnSelectEnter);
            _grab.selectExited.AddListener(OnSelectExit);
        }

        private void OnDisable()
        {
            if (_grab == null) return;
            _grab.selectEntered.RemoveListener(OnSelectEnter);
            _grab.selectExited.RemoveListener(OnSelectExit);
        }

        private void Update()
        {
            if (!_scaling || _card == null) return;
            float localX = _card.transform.InverseTransformPoint(transform.position).x;
            float deltaW = (localX - _startLocalX) * 2f;
            float aspect = _startSize.y / Mathf.Max(1f, _startSize.x);
            _card.SetSize(new Vector2(_startSize.x + deltaW, _startSize.y + deltaW * aspect));
        }

        private void OnSelectEnter(SelectEnterEventArgs args)
        {
            _scaling = true;
            if (_card != null)
            {
                _startSize = _card.PixelSize;
                _startLocalX = _card.transform.InverseTransformPoint(transform.position).x;
            }
        }
        private void OnSelectExit(SelectExitEventArgs args)
        {
            _scaling = false;
            var rt = (RectTransform)transform;
            rt.anchoredPosition = new Vector2(-28f, 24f);
        }
    }
}
