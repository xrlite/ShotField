using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 桌面边缘玻璃世界球（World Orb）：展示项目低面微缩核心与悬浮标签，
    /// 支持手柄/裸手抓取吸附与松手展开至沙盘。内部仅单 Draw Call 合并网格，禁用多相机 Portal。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SceneOrb : MonoBehaviour
    {
        public string orbId = "living";
        public string label = "桌上的信";
        public SceneOrbDirector director;

        private XRSimpleInteractable _interactable;
        private WorldOrbPreview _preview;

        public bool IsSelected => _interactable != null && _interactable.isSelected;
        public bool IsHovered { get; private set; }

        private void Awake()
        {
            _interactable = GetComponent<XRSimpleInteractable>();
            if (_interactable == null) _interactable = gameObject.AddComponent<XRSimpleInteractable>();
            _interactable.hoverEntered.AddListener(OnHoverEntered);
            _interactable.hoverExited.AddListener(OnHoverExited);
            _interactable.selectEntered.AddListener(OnSelectEntered);
            _interactable.selectExited.AddListener(OnSelectExited);
        }

        private void Start()
        {
            if (director == null)
            {
                var dir = FindAnyObjectByType<SceneOrbDirector>(FindObjectsInactive.Include);
                if (dir != null) dir.Register(this);
            }
            EnsurePreview();
        }

        public void EnsurePreview()
        {
            if (_preview == null) _preview = WorldOrbPreview.Attach(this);
            else _preview.EnsureVisual(this);
        }

        public void SetLabelVisible(bool visible, string overrideText = null)
        {
            if (_preview == null && Application.isPlaying) EnsurePreview();
            _preview?.SetLabelVisible(visible, overrideText);
            _preview?.SetSpinSpeed(visible ? 38f : 14f);
        }

        private void OnDestroy()
        {
            if (_interactable == null) return;
            _interactable.hoverEntered.RemoveListener(OnHoverEntered);
            _interactable.hoverExited.RemoveListener(OnHoverExited);
            _interactable.selectEntered.RemoveListener(OnSelectEntered);
            _interactable.selectExited.RemoveListener(OnSelectExited);
        }

        private void OnHoverEntered(HoverEnterEventArgs _)
        {
            IsHovered = true;
            SetLabelVisible(true);
        }

        private void OnHoverExited(HoverExitEventArgs _)
        {
            IsHovered = false;
            if (WorldOrbHandBridge.Instance == null || !WorldOrbHandBridge.Instance.IsHandling(this))
                SetLabelVisible(false);
        }

        private void OnSelectEntered(SelectEnterEventArgs args)
        {
            Debug.Log("[SceneOrb] Select " + orbId);
            if (WorldOrbHandBridge.Instance != null &&
                WorldOrbHandBridge.Instance.TryNotifyGrabbed(this, args.interactorObject?.transform))
                return;
            if (director != null) director.Activate(this);
        }

        private void OnSelectExited(SelectExitEventArgs _)
        {
            WorldOrbHandBridge.Instance?.NotifyGrabReleased(this);
        }
    }
}
