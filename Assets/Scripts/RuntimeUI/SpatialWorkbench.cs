using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using TMPro;
using ShotField.Core;
using ShotField.Constraints;

namespace ShotField.RuntimeUI
{
    public partial class SpatialWorkbench : MonoBehaviour
    {
        [Header("核心引用")]
        public ShotLibrary library;
        public SpatialMonitor monitor;

        [Header("UI 文本组件")]
        public TextMeshProUGUI shotTitleText;
        public TextMeshProUGUI shotInfoText;
        public TextMeshProUGUI visibilityStatusText;
        public TextMeshProUGUI axisStatusText;
        public TextMeshProUGUI notificationText;

        [Header("质检状态指示卡")]
        public Image visibilityPill;
        public Image axisPill;

        public Button prevBtn, nextBtn, newShotBtn, toggleAspectBtn, savePassportBtn, captureViewBtn;

        public Button playMotion, toggleBoard, playActor, screenShot;
        public event System.Action<ShotPassportDto> PassportSaved;
        public ShotData SelectedShot => library != null && library.Count > 0 ? library.Shots[Mathf.Clamp(currentShotIndex, 0, library.Count - 1)] : null;

        private int currentShotIndex = 0;
        private ShotConstraint[] rules;
        private StudioFadeTransition _transition;
        private readonly InputAction captureAction = new InputAction("CaptureView", InputActionType.Button);

        void Awake()
        {
            captureAction.AddBinding("<XRController>{RightHand}/triggerPressed");
            captureAction.AddBinding("<Keyboard>/space");
        }

        void OnEnable() => captureAction.Enable();
        void OnDisable() => captureAction.Disable();
        void OnDestroy()
        {
            captureAction.Dispose();
            ReleaseReferenceFrames();
        }

        void Start()
        {
            if (library == null) library = Object.FindAnyObjectByType<ShotLibrary>();
            rules = Object.FindObjectsByType<ShotConstraint>(FindObjectsInactive.Include);
            if (prevBtn != null) prevBtn.onClick.AddListener(PreviousShot);
            if (nextBtn != null) nextBtn.onClick.AddListener(NextShot);
            if (newShotBtn != null) newShotBtn.onClick.AddListener(CreateNewShot);
            if (captureViewBtn != null) captureViewBtn.onClick.AddListener(CaptureCurrentViewToShot);
            if (toggleAspectBtn != null && monitor != null) toggleAspectBtn.onClick.AddListener(ToggleAspect);
            if (savePassportBtn != null) savePassportBtn.onClick.AddListener(SavePassport);
            RefreshUI();
            EnsureRuntimeButtons(GetComponent<Canvas>());
            var motion = GetComponent<CameraMotionRecorder>();
            var board = GetComponent<TabletopDirector>();
            var actor = GetComponent<ActorTakePlayer>();
            var lab = GetComponent<AudienceLab>();
            _transition = EnsureBoardTransition(board);
            EnsureAdvancedControls(GetComponent<Canvas>());
            if (motion && playMotion) playMotion.onClick.AddListener(motion.StartPlayback);
            if (actor && playActor) playActor.onClick.AddListener(() => actor.StartPlayback());
            if (board && toggleBoard) toggleBoard.onClick.AddListener(() =>
            {
                var target = board.currentMode == TabletopDirector.ScaleMode.TabletopMini
                    ? TabletopDirector.ScaleMode.Immersive1to1 : TabletopDirector.ScaleMode.TabletopMini;
                _transition.TransitionTo(target);
            });
            if (lab && screenShot) screenShot.onClick.AddListener(() =>
            {
                if (lab.isScreeningActive) lab.StopScreeningSession();
                else { lab.StartScreeningSession(library.ShotCamera); motion.StartPlayback(); }
            });
        }

        private StudioFadeTransition EnsureBoardTransition(TabletopDirector board)
        {
            var transition = GetComponent<StudioFadeTransition>();
            if (transition == null) transition = gameObject.AddComponent<StudioFadeTransition>();
            var budget = transition.actorBudget;
            if (budget == null) budget = GetComponent<TabletopActorBudget>();
            if (budget == null) budget = FindAnyObjectByType<TabletopActorBudget>();
            var head = Camera.main;
            if (head != null) transition.headAnchor = head.transform;
            transition.Bind(board, budget, transition.headAnchor);
            return transition;
        }

        void LateUpdate()
        {
            if (reviewProgressSlider != null && reviewPlayer != null)
                reviewProgressSlider.SetValueWithoutNotify(ReviewProgress);
            if (!captureAction.WasPressedThisFrame()) return;
            var device = captureAction.activeControl?.device;
            if (device != null && !(device is Keyboard) && EventSystem.current != null &&
                EventSystem.current.IsPointerOverGameObject(device.deviceId)) return;
            CaptureCurrentViewToShot();
        }

        public void CaptureCurrentViewToShot()
        {
            // BUG-02/05 定因修复：这里原来把 Camera.main（头显）位姿写进 ShotCamera，
            // 与「三机位各拍一镜」同帧触发时三份护照都会变成头显位姿，成片回放也是头显空镜。
            // 导演摄影机位姿只允许由 CameraShootingConsole 设置；本入口只负责拍下当前导演机位。
            if (library == null || library.ShotCamera == null) return;
            CreateNewShot();
            ShowNotify("[扳机捕获] 已用导演机位拍下当前构图");
            ShotField.Core.AudioDirector.PlaySfx(ShotField.Core.SfxId.Shutter, library.ShotCamera.transform.position);
        }



        public void NextShot() => StepShot(1);
        public void PreviousShot() => StepShot(-1);

        private void StepShot(int direction)
        {
            if (SelectedShot == null) return;
            currentShotIndex = (currentShotIndex + direction + library.Count) % library.Count;
            library.ApplyShot(SelectedShot);
            RefreshUI();
        }

        public void CreateNewShot()
        {
            if (library == null) return;
            var newShot = library.CreateShot(SceneCaptureMode.Current, "空间创建");
            currentShotIndex = library.Count - 1;
            ShowNotify($"已创建分镜: {newShot.shotId}");
            RefreshUI();
        }

        private void ToggleAspect()
        {
            monitor.ToggleAspect();
            if (library == null || library.Count == 0) return;
            var shot = library.Shots[currentShotIndex];
            shot.camera.aspect = monitor.IsPortrait ? ShotCameraState.PortraitAspect : ShotCameraState.DefaultAspect;
            RefreshUI();
        }



        private bool IsApplicable(ShotConstraint rule) =>
            rule != null && rule.isActiveAndEnabled && rule.gameObject.scene == library.gameObject.scene;

        /// <summary>供走位等外部入口复用同一条通知通道，避免失败静默。</summary>
        public void Notify(string msg) => ShowNotify(msg);

        private void ShowNotify(string msg)
        {
            if (notificationText != null)
            {
                notificationText.text = msg;
                CancelInvoke(nameof(ClearNotify));
                Invoke(nameof(ClearNotify), 2.5f);
            }
        }

        private void ClearNotify()
        {
            if (notificationText != null) notificationText.text = "";
        }
    }
}
