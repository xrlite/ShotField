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
        private GameObject _poseSheet, _poseStep1, _poseStep2;
        private TMP_Text _poseReading;
        private Button _poseNear;
        private Button _poseFar;
        private PuppetPoseTarget _poseTarget;
        private bool _openingTakePose;

        private void BuildPoseSheet(Transform page)
        {
            var sheet = SpatialUiKit.Surface(page, "PoseRefinementSheet", Vector2.zero,
                new Vector2(780f, 232f), SpatialUiKit.CornerCard, SpatialUiKit.Card,
                border: true, shadow: true, useGlass: true, role: SpatialUiKit.TokenRole.Card);
            sheet.GetComponent<Image>().raycastTarget = true;
            var root = sheet.transform;
            _poseSheet = sheet;
            _poseReading = RuntimeUiFactory.CreateTmpLabel(root, "PoseFrameReading", "",
                (int)SpatialUiKit.Body, new Vector2(0f, 88f), new Vector2(736f, 34f),
                SpatialUiKit.TextPrimary);
            _poseReading.alignment = TextAlignmentOptions.Center;
            _poseReading.raycastTarget = false;

            _poseStep1 = CreatePoseStep(root, "PoseStep1");
            for (int i = 0; i < _poseTargetButtons.Length; i++)
            {
                var target = (PuppetPoseTarget)i;
                _poseTargetButtons[i] = SpatialUiKit.Chip(_poseStep1.transform, "PoseTarget" + target, PoseTargetNames[i],
                    i == 0, new Vector2(-288f + i * 192f, 32f), new Vector2(180f, SpatialUiKit.MinTouchHeight),
                    () => SelectPoseTarget(target));
            }
            PoseButton(_poseStep1.transform, "PoseFramePrev", "上一帧", -286f, -42f, () => StepPoseFrame(-1), 166f);
            PoseButton(_poseStep1.transform, "PoseFrameNext", "下一帧", -108f, -42f, () => StepPoseFrame(1), 166f);
            PoseButton(_poseStep1.transform, "PoseCancel", "取消", 96f, -42f, () => ClosePoseSheet(), 148f, SpatialUiKit.Emphasis.Ghost);
            PoseButton(_poseStep1.transform, "PoseNextStep", "下一步 · 微调", 284f, -42f, () => SetPoseStep(2), 196f, SpatialUiKit.Emphasis.Primary);

            _poseStep2 = CreatePoseStep(root, "PoseStep2");
            PoseButton(_poseStep2.transform, "PoseLeft", "左", -332f, 32f, () => NudgePose(Vector3.left), 82f);
            PoseButton(_poseStep2.transform, "PoseRight", "右", -242f, 32f, () => NudgePose(Vector3.right), 82f);
            PoseButton(_poseStep2.transform, "PoseUp", "上", -152f, 32f, () => NudgePose(Vector3.up), 82f);
            PoseButton(_poseStep2.transform, "PoseDown", "下", -62f, 32f, () => NudgePose(Vector3.down), 82f);
            _poseFar = PoseButton(_poseStep2.transform, "PoseForward", "前", 28f, 32f, () => NudgePose(Vector3.forward), 82f);
            _poseNear = PoseButton(_poseStep2.transform, "PoseBack", "后", 118f, 32f, () => NudgePose(Vector3.back), 82f);
            PoseButton(_poseStep2.transform, "PoseTurnLeft", "左转5°", 218f, 32f, () => _perf.PoseEditor?.NudgeRoot(Vector3.zero, -5f), 102f);
            PoseButton(_poseStep2.transform, "PoseTurnRight", "右转5°", 328f, 32f, () => _perf.PoseEditor?.NudgeRoot(Vector3.zero, 5f), 102f);
            PoseButton(_poseStep2.transform, "PosePrevStep", "← 选部位", -290f, -42f, () => SetPoseStep(1), 164f, SpatialUiKit.Emphasis.Ghost);
            PoseButton(_poseStep2.transform, "PoseGround", "脚底贴地", -92f, -42f, SnapPoseToGround, 194f);
            PoseButton(_poseStep2.transform, "PoseCancel2", "取消", 98f, -42f, () => ClosePoseSheet(), 148f, SpatialUiKit.Emphasis.Ghost);
            PoseButton(_poseStep2.transform, "PoseSave", "保存姿势", 284f, -42f, SavePoseSheet, 192f, SpatialUiKit.Emphasis.Primary);
            sheet.SetActive(false);
            DockBackLayer.Register(() => _poseSheet != null && _poseSheet.activeInHierarchy, () => ClosePoseSheet());
        }

        private static GameObject CreatePoseStep(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(0f, -18f);
            rt.sizeDelta = new Vector2(780f, 176f);
            return go;
        }

        private void SetPoseStep(int step)
        {
            if (_poseStep1 != null) _poseStep1.SetActive(step == 1);
            if (_poseStep2 != null) _poseStep2.SetActive(step == 2);
        }

        private static Button PoseButton(Transform parent, string id, string text, float x, float y,
            UnityEngine.Events.UnityAction clicked, float width = 96f,
            SpatialUiKit.Emphasis emphasis = SpatialUiKit.Emphasis.Secondary)
        {
            var btn = SpatialUiKit.Button(parent, id, text, new Vector2(x, y),
                new Vector2(width, SpatialUiKit.MinTouchHeight), emphasis, clicked);
            var lbl = btn.GetComponentInChildren<TMP_Text>();
            if (lbl != null) lbl.fontSize = SpatialUiKit.Subtitle;
            return btn;
        }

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
            SetPoseStep(1);
            SelectPoseTarget(PuppetPoseTarget.Root);
        }

        private void SelectPoseTarget(PuppetPoseTarget target)
        {
            _poseTarget = target;
            for (int i = 0; i < _poseTargetButtons.Length; i++)
                SpatialUiKit.SetChipSelected(_poseTargetButtons[i], i == (int)target);
            bool translate = target != PuppetPoseTarget.Head;
            _poseNear.gameObject.SetActive(translate);
            _poseFar.gameObject.SetActive(translate);
            UpdatePoseReading();
        }

        private void StepPoseFrame(int delta) { _perf.PoseEditor?.StepFrame(delta); UpdatePoseReading(); }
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

        private void OnDisable() { _openingTakePose = false; ClosePoseSheet(false); }
    }
}
