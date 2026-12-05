using System.Collections;
using ShotField.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class DirectorDockPanel
    {
        private static readonly string[] PoseTargetNames = { "全身位置", "头部朝向", "左手", "右手" };
        private readonly Button[] _poseTargetButtons = new Button[4];
        private GameObject _poseSheet;
        private TMP_Text _poseReading;
        private Button _poseNear;
        private Button _poseFar;
        private PuppetPoseTarget _poseTarget;
        private bool _openingTakePose;

        private void BuildPoseSheet(Transform page)
        {
            var sheet = RuntimeUiFactory.CreatePanel(page, "PoseRefinementSheet", BgColor,
                Vector2.zero, new Vector2(700f, 254f));
            SpatialGlass.Apply(sheet.GetComponent<Image>(), BgColor, 28f);
            sheet.GetComponent<Image>().raycastTarget = true;
            var root = sheet.transform;
            _poseSheet = sheet;
            _poseReading = RuntimeUiFactory.CreateTmpLabel(root, "PoseFrameReading", "", 23,
                new Vector2(0f, 100f), new Vector2(650f, 34f), WarmWhite);
            _poseReading.alignment = TextAlignmentOptions.Center;
            _poseReading.raycastTarget = false;

            PoseButton(root, "PoseFramePrev", "上一帧", -270f, 54f, () => StepPoseFrame(-1), 124f);
            PoseButton(root, "PoseFrameNext", "下一帧", 270f, 54f, () => StepPoseFrame(1), 124f);
            for (int i = 0; i < _poseTargetButtons.Length; i++)
            {
                var target = (PuppetPoseTarget)i;
                _poseTargetButtons[i] = PoseButton(root, "PoseTarget" + target, PoseTargetNames[i],
                    (i - 1.5f) * 101f, 54f, () => SelectPoseTarget(target));
            }

            PoseButton(root, "PoseLeft", "向左", -270f, 5f, () => NudgePose(Vector3.left));
            PoseButton(root, "PoseRight", "向右", -162f, 5f, () => NudgePose(Vector3.right));
            PoseButton(root, "PoseUp", "向上", -54f, 5f, () => NudgePose(Vector3.up));
            PoseButton(root, "PoseDown", "向下", 54f, 5f, () => NudgePose(Vector3.down));
            _poseFar = PoseButton(root, "PoseForward", "向前", 162f, 5f, () => NudgePose(Vector3.forward));
            _poseNear = PoseButton(root, "PoseBack", "向后", 270f, 5f, () => NudgePose(Vector3.back));

            PoseButton(root, "PoseTurnLeft", "转身左 5°", -204f, -46f, () => _perf.PoseEditor?.NudgeRoot(Vector3.zero, -5f), 130f);
            PoseButton(root, "PoseTurnRight", "转身右 5°", -64f, -46f, () => _perf.PoseEditor?.NudgeRoot(Vector3.zero, 5f), 130f);
            PoseButton(root, "PoseGround", "脚底贴地", 76f, -46f, SnapPoseToGround, 130f);
            PoseButton(root, "PoseCancel", "取消", 75f, -96f, () => ClosePoseSheet(), 135f);
            CreateDockButton(root, "PoseSave", "保存姿势", new Vector2(235f, -96f), new Vector2(155f, 44f),
                TabActive, SavePoseSheet);
            sheet.SetActive(false);
            DockBackLayer.Register(() => _poseSheet != null && _poseSheet.activeInHierarchy, () => ClosePoseSheet());
        }

        private static Button PoseButton(Transform parent, string id, string text, float x, float y,
            UnityEngine.Events.UnityAction clicked, float width = 94f) =>
            CreateDockButton(parent, id, text, new Vector2(x, y), new Vector2(width, 44f), onClick: clicked);

        private void TogglePoseSheet()
        {
            if (_poseSheet == null) return;
            if (_poseSheet.activeSelf) { ClosePoseSheet(); return; }
            ShowPoseSheet(_perf.BeginPuppetRefine());
        }

        internal bool OpenPoseForTimelineClip(DirectorTimeline timeline, TimelineClipDto clip, float time)
        {
            if (_openingTakePose || _poseSheet == null || timeline == null ||
                timeline.ResolveRefinementActor(clip) == null || !isActiveAndEnabled) return false;
            var transition = FindAnyObjectByType<StudioFadeTransition>();
            if (transition != null && transition.IsRunning) return false;

            _openingTakePose = true;
            StartCoroutine(OpenSelectedPose(timeline, clip, time, transition));
            return true;
        }

        private IEnumerator OpenSelectedPose(DirectorTimeline timeline, TimelineClipDto clip, float time,
            StudioFadeTransition transition)
        {
            try
            {
                var tabletop = FindAnyObjectByType<TabletopDirector>();
                var target = TabletopDirector.ScaleMode.Immersive1to1;
                if (tabletop != null && tabletop.currentMode != target)
                {
                    if (transition != null && transition.tabletop == tabletop)
                    {
                        transition.TransitionTo(target);
                        while (transition != null && transition.IsRunning) yield return null;
                    }
                    else tabletop.SwitchMode(target);
                }
                if (timeline == null) yield break;
                var actor = timeline.ResolveRefinementActor(clip);
                OpenTab(2);
                if (actor == null || (tabletop != null && tabletop.currentMode != target))
                {
                    SetStatus("当前片场找不到这段表演");
                    yield break;
                }
                ClosePoseSheet(false);
                ShowPoseSheet(_perf.BeginPuppetRefine(timeline, actor, clip.actorTake, time));
            }
            finally { _openingTakePose = false; }
        }

        private void ShowPoseSheet(string status)
        {
            SetStatus(status);
            if (_perf.PoseEditor?.IsEditing != true) return;
            ShowMoreSheet(false);
            _poseSheet.SetActive(true);
            SelectPoseTarget(PuppetPoseTarget.Root);
        }

        private void SelectPoseTarget(PuppetPoseTarget target)
        {
            _poseTarget = target;
            for (int i = 0; i < _poseTargetButtons.Length; i++)
                _poseTargetButtons[i].image.color = i == (int)target ? TabActiveSoft : TabNormal;
            bool translate = target != PuppetPoseTarget.Head;
            _poseNear.gameObject.SetActive(translate);
            _poseFar.gameObject.SetActive(translate);
            UpdatePoseReading();
        }

        private void StepPoseFrame(int delta)
        {
            _perf.PoseEditor?.StepFrame(delta);
            UpdatePoseReading();
        }

        private void NudgePose(Vector3 direction) => _perf.PoseEditor?.NudgeLocal(_poseTarget, direction);

        private void SnapPoseToGround()
        {
            bool grounded = _perf.PoseEditor?.SnapFeetToGround() == true;
            SetStatus(grounded ? "已将当前帧贴到脚下地面" : "脚下附近没有可贴合的地面");
        }

        private void UpdatePoseReading()
        {
            var editor = _perf.PoseEditor;
            if (editor?.IsEditing != true) return;
            string step = _poseTarget == PuppetPoseTarget.Head ? "每次 5°" : "每次 2 cm";
            _poseReading.text = $"{PoseTargetNames[(int)_poseTarget]}  ·  {editor.FrameNumber}/{editor.FrameCount} 帧  ·  {editor.FrameTime:0.00} s  ·  {step}";
        }

        private void SavePoseSheet()
        {
            SetStatus(_perf.SavePuppetRefine(_scriptField != null ? _scriptField.text : null));
            if (_perf.PoseEditor?.IsEditing != true) _poseSheet.SetActive(false);
        }

        private void ClosePoseSheet(bool showReceipt = true)
        {
            if (_poseSheet == null || !_poseSheet.activeSelf) return;
            _perf.CancelPuppetRefine();
            _poseSheet.SetActive(false);
            if (showReceipt) SetStatus("已取消姿势精修");
        }

        private void OnDisable()
        {
            _openingTakePose = false;
            ClosePoseSheet(false);
        }
    }
}
