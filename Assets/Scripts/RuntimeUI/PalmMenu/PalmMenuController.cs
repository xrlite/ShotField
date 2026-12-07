using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace ShotField.RuntimeUI
{
    /// <summary>Near-field director controls for hand and controller input.</summary>
    public sealed partial class PalmMenuController : MonoBehaviour
    {
        [Header("挂载位姿")]
        public Transform menuAnchor;
        public Transform headAnchor;
        public Vector3 localOffset = new Vector3(0f, -0.12f, 0.18f);

        public Canvas menuCanvas;
        public RectTransform buttonRoot;
        public Button buttonPrefab;
        public TMP_Text statusLabel;
        public string labelChildName = "Label";

        public XRRayInteractor selectRay;
        public HapticImpulsePlayer leftController;
        public HapticImpulsePlayer rightController;
        public PropBrowserUI browser;
        public TabletopDirector tabletop;

        private PalmMenuState _state;
        private PalmMenuHaptics _haptics;
        private DirectorDockPanel _dock;
        private ThreeCardWorkspace _workspaces;
        private ActorPossessionController _performance;
        private readonly InputAction _toggle = new InputAction("PalmMenuToggle", InputActionType.Button);
        private readonly Button[] _buttons = new Button[5];
        private readonly TMP_Text[] _labels = new TMP_Text[3];
        private int _commandMode = -1;

        public PalmMenuState State => _state;

        private void Awake()
        {
            // menuCanvas 在 Inspector 里漏接是历史遗留问题：漏接时 Awake 里的隐藏失效，
            // 菜单会以场景默认可见状态常驻在手上。这里补一次自动查找，堵住该路径。
            if (menuCanvas == null)
                menuCanvas = buttonRoot != null
                    ? buttonRoot.GetComponentInParent<Canvas>(true)
                    : GetComponentInChildren<Canvas>(true);
            _state = new PalmMenuState
            {
                Browser = browser != null ? browser : FindAnyObjectByType<PropBrowserUI>(),
                Tabletop = tabletop != null ? tabletop : FindAnyObjectByType<TabletopDirector>()
            };
            RebindHaptics(leftController, rightController);
            if (Application.isEditor) _toggle.AddBinding("<Keyboard>/p");
            _state.Changed += RefreshVisibility;
            RefreshVisibility();
        }

        public void RebindHaptics(HapticImpulsePlayer left, HapticImpulsePlayer right)
        {
            leftController = left;
            rightController = right;
            _haptics = new PalmMenuHaptics(left, right);
        }

        private void OnEnable() => _toggle.Enable();

        private void OnDisable()
        {
            _toggle.Disable();
            Close();
        }

        private void OnDestroy()
        {
            _toggle.Dispose();
            if (_state != null) _state.Changed -= RefreshVisibility;
        }

        private void Update()
        {
            if (WelcomeHubOverlay.IsOpen)
            {
                Close();
                return;
            }
            if (_toggle.WasPressedThisFrame() && !TypingInEditor()) { ToggleFromUi(); return; }
            UpdateWristGesture();
            if (_state.IsOpen) RefreshCommandAvailability();
        }

        internal void ToggleFromUi()
        {
            if (_state.IsOpen) Close();
            else if (!WelcomeHubOverlay.IsOpen && TryControllerAnchor(out Vector3 position)) Open(position, false);
        }

        private void Open(Vector3 position, bool byWrist)
        {
            if (menuCanvas == null || buttonRoot == null || buttonPrefab == null) return;
            if (_workspaces == null) _workspaces = _state.Cards ?? FindAnyObjectByType<ThreeCardWorkspace>();
            if (_dock == null) _dock = FindAnyObjectByType<DirectorDockPanel>(FindObjectsInactive.Include);
            if (_performance == null) _performance = FindAnyObjectByType<ActorPossessionController>();
            PinMenu(position);
            _openedByWrist = byWrist;
            _state.SetOpen(true);
            _haptics.PulseOpen();
            if (_buttons[0] == null) BuildCommands();
            if (statusLabel != null) statusLabel.text = "导演快捷工具";
            RefreshCommandAvailability();
        }

        private void Close()
        {
            if (_state == null || !_state.IsOpen) return;
            _openedByWrist = false;
            if (_wristPoke != null) _wristPoke.enabled = false;
            _state.SetOpen(false);
            _haptics.PulseClose();
        }

        private void RefreshVisibility()
        {
            if (menuCanvas != null) menuCanvas.enabled = _state.IsOpen;
        }

        private static bool TypingInEditor()
        {
            if (!Application.isEditor) return false;
            var selected = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
            return selected != null && selected.TryGetComponent<TMP_InputField>(out var text) && text.isFocused;
        }
    }
}
