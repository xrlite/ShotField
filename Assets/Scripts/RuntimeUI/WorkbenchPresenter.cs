using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using TMPro;
using ShotField.Core;
using ShotField.Constraints;

namespace ShotField.RuntimeUI
{
    public partial class SpatialWorkbench
    {
        // 空间 UI 预留：由 SpatialWorkbenchBuilder 生成按钮对象后，BindHistoryButtons 自动接线
        public TextMeshProUGUI historyText;
        public Button undoBtn, redoBtn;

        private VideoComparisonPlayer reviewPlayer;
        private FiveActsProductionPipeline pipeline;
        private string aiStatus = "AI 故事圣经: 未运行";

        public string HistoryState => library == null
            ? "撤销栈 未知"
            : $"撤销 {library.UndoStack.UndoCount}/{library.UndoStack.Capacity} · 重做 {library.UndoStack.RedoCount}";

        public string AiState => aiStatus;
        public bool ReviewIsPlaying => reviewPlayer != null && reviewPlayer.IsPlaying;
        public string ReviewState => reviewPlayer != null && reviewPlayer.IsPlaying ? "成片播放中" : "成片未加载";
        public string CompareModeName => reviewPlayer != null ? reviewPlayer.displayMode.ToString() : "未初始化";

        public float ReviewProgress => reviewPlayer != null && reviewPlayer.Duration > 0
            ? (float)(reviewPlayer.CurrentTime / reviewPlayer.Duration) : 0f;

        public void BindHistoryButtons()
        {
            if (undoBtn != null) undoBtn.onClick.AddListener(UndoShot);
            if (redoBtn != null) redoBtn.onClick.AddListener(RedoShot);
        }

        // 场景未预置按钮时在世界画布下补建，保证 Android 头显里也有可点的撤销/重做。
        // Builder 生成的按钮会被优先沿用，不重复创建、不重复绑定。
        public void EnsureRuntimeButtons(Canvas canvas)
        {
            if (canvas == null) return;
            if (undoBtn == null) undoBtn = RuntimeUiFactory.CreateButton(canvas.transform, "UndoBtn", "Undo", new Vector2(-440f, -310f));
            if (redoBtn == null) redoBtn = RuntimeUiFactory.CreateButton(canvas.transform, "RedoBtn", "Redo", new Vector2(-330f, -310f));
            if (historyText == null) historyText = RuntimeUiFactory.CreateTmpLabel(canvas.transform, "HistoryText", "", 13, new Vector2(340f, -310f), new Vector2(320f, 30f));
            BindHistoryButtons();
        }

        public void UndoShot()
        {
            bool ok = library != null && library.Undo();
            RefreshUI();
            ShowNotify(ok ? "已撤销一步" : "无可撤销操作");
        }

        public void RedoShot()
        {
            bool ok = library != null && library.Redo();
            RefreshUI();
            ShowNotify(ok ? "已重做一步" : "无可重做操作");
        }

        public void ParseStoryBible()
        {
            if (pipeline == null) pipeline = new FiveActsProductionPipeline();
            var result = pipeline.ParseActScript(ProductionAct.Act2_Shooting);
            aiStatus = $"Offline outline: {result.sceneTitle} / {result.characters.Count} actors / {result.beats.Count} beats";
            ShowNotify(aiStatus);
        }

        public string LastExportPath { get; private set; }
        public void ExportReferencePackage()
        {
            LastExportPath = null;
            var shot = SelectedShot;
            if (shot == null) { ShowNotify("请先选择镜头"); return; }
            var folder = Path.Combine(SceneEditStateStore.ResolveFolder(), "ReferencePackages");
            var path = Path.Combine(folder, $"ShotField_{DateTime.Now:yyyyMMdd_HHmm_ssfff}_{Guid.NewGuid():N}.zip");
            try
            {
                Directory.CreateDirectory(folder);
                string msg = SpatialStudioLayout.ExportDynamicOrStatic(this, shot, monitor, path);
                LastExportPath = path;
                ShowNotify(msg);
            }
            catch (Exception) { ShowNotify("参考包未能保存，请检查存储空间后重试"); }
        }

        public void PlayReviewVideo(string source)
        {
            var player = EnsureReview();
            string resolved = !string.IsNullOrWhiteSpace(source)
                ? source : SpatialStudioLayout.ResolveReferenceClipPath("sc01_seedance.mp4");
            if (!string.IsNullOrWhiteSpace(resolved)) player.LoadVideo(resolved);
            if (!player.HasSource) { ShowNotify("还没有可播放的成片"); return; }
            player.Play();
            SpatialStudioLayout.ApplyDualScreenLayout(this, true);
            ShowNotify("正在播放成片");
        }

        public void CycleCompareMode()
        {
            var player = EnsureReview();
            var next = (ComparisonDisplayMode)(((int)player.displayMode + 1) % 3);
            player.SetMode(next);
            reviewPanel?.ApplyMode(next);
            ShowNotify("比对模式: " + next);
        }

        public void SeekReview(float t)
        {
            if (reviewPlayer != null) reviewPlayer.SeekNormalized(t);
        }

        public void RefreshUI()
        {
            PruneReferenceFrames();
            if (historyText != null) historyText.text = HistoryState;
            if (library == null || library.Count == 0)
            {
                WorkbenchStatus.UpdatePill(visibilityPill, visibilityStatusText, null, ResolveVisibilityLabel());
                WorkbenchStatus.UpdatePill(axisPill, axisStatusText, null, "轴线");
                if (shotTitleText != null) shotTitleText.text = "暂无镜头";
                if (shotInfoText != null) shotInfoText.text = "点击下方按钮以当前机位创建分镜";
                return;
            }

            currentShotIndex = Mathf.Clamp(currentShotIndex, 0, library.Count - 1);
            var shot = library.Shots[currentShotIndex];
            if (monitor != null)
            {
                bool portrait = shot.camera.aspect < 1f;
                if (monitor.IsPortrait != portrait) monitor.SetAspect(portrait);
                monitor.RequestRender();
            }

            if (shotTitleText != null) shotTitleText.text = $"分镜 [{shot.shotId}] (第 {currentShotIndex + 1}/{library.Count} 镜)";
            if (shotInfoText != null) shotInfoText.text = $"意图: {shot.intent}\n机位: {shot.camera.position}";

            EvaluateConstraints(shot);
        }

        private void EvaluateConstraints(ShotData shot)
        {
            shot.lastCheck.Clear();
            ConstraintResult vis = null, axis = null;
            var previous = currentShotIndex > 0 ? library.Shots[currentShotIndex - 1] : null;
            foreach (var rule in rules)
            {
                if (!IsApplicable(rule)) continue;
                var result = rule.Evaluate(shot, previous);
                shot.lastCheck.Add(result);
                if (rule is VisibilityConstraint && vis == null) vis = result;
                if (rule is AxisConstraint && axis == null) axis = result;
            }
            WorkbenchStatus.UpdatePill(visibilityPill, visibilityStatusText, vis?.status, ResolveVisibilityLabel(vis));
            WorkbenchStatus.UpdatePill(axisPill, axisStatusText, axis?.status, "轴线");
            shot.checkedAt = System.DateTimeOffset.UtcNow.ToString("O");
        }

        private string ResolveVisibilityLabel(ConstraintResult vis = null)
        {
            if (vis != null && !string.IsNullOrEmpty(vis.targetId))
            {
                var m = SemanticMarker.Find(vis.targetId);
                if (m != null && !string.IsNullOrEmpty(m.displayName)) return m.displayName;
            }
            if (rules != null)
            {
                for (int i = 0; i < rules.Length; i++)
                {
                    if (rules[i] is VisibilityConstraint vc && !string.IsNullOrEmpty(vc.targetMarkerId))
                    {
                        var m = SemanticMarker.Find(vc.targetMarkerId);
                        if (m != null && !string.IsNullOrEmpty(m.displayName)) return m.displayName;
                    }
                }
            }
            var all = SemanticMarker.All();
            SemanticMarker firstHidden = null;
            int hiddenCount = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].criticalFaceMustStayHidden)
                {
                    if (firstHidden == null) firstHidden = all[i];
                    hiddenCount++;
                }
            }
            if (hiddenCount == 1 && !string.IsNullOrEmpty(firstHidden.displayName))
                return firstHidden.displayName;
            if (hiddenCount > 1) return $"关键面({hiddenCount})";
            return "核心道具";
        }
    }
}
