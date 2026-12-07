using System;
using System.Collections.Generic;
using ShotField.Core;
using ShotField.Constraints;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public partial class SpatialWorkbench
    {
        private readonly Dictionary<ShotData, Texture2D> referenceFrames = new Dictionary<ShotData, Texture2D>();
        public string LastSaveReceipt { get; private set; } = "";

        public Texture2D GetReferenceFrame(ShotData shot) =>
            shot != null && referenceFrames.TryGetValue(shot, out var texture) ? texture : null;

        internal Texture2D LoadReviewFrame(ShotData shot)
        {
            if (shot == null || library == null) return null;
            var cached = GetReferenceFrame(shot);
            if (cached != null) return cached;
            var frame = ShotReferenceFrameCapture.Capture(library, shot);
            StoreReferenceFrame(shot, frame);
            return frame;
        }

        public void SelectShot(ShotData shot)
        {
            if (library == null || shot == null) return;
            int index = library.IndexOf(shot);
            if (index < 0) return;
            currentShotIndex = index;
            var before = library.ShotCamera != null
                ? $"pos={library.ShotCamera.transform.position:F3} rot={library.ShotCamera.transform.eulerAngles:F1}"
                : "camera=none";
            library.ApplyShot(shot);
            var after = library.ShotCamera != null
                ? $"pos={library.ShotCamera.transform.position:F3} rot={library.ShotCamera.transform.eulerAngles:F1}"
                : "camera=none";
            Debug.Log($"[ReviewWall] SelectShot {shot.shotId} rev{shot.savedRevision:D3} {before} -> {after}");
            RefreshUI();
            ShowNotify($"已恢复机位：{shot.shotId}");
        }

        public void ShowReviewWall()
        {
            var workspace = GetComponent<ThreeCardWorkspace>() ?? FindAnyObjectByType<ThreeCardWorkspace>();
            var card = workspace != null ? workspace.GetCard(ThreeCardWorkspace.MonitorId) : null;
            var view = card != null ? card.GetComponent<MonitorCardView>() : FindAnyObjectByType<MonitorCardView>();
            if (workspace != null && card != null) workspace.ShowCard(ThreeCardWorkspace.MonitorId);
            if (view != null) view.ShowReviewWall(LastSaveReceipt);
            else ShowNotify("回看画面墙尚未装配");
        }

        public void SavePassport()
        {
            if (library == null || library.Count == 0) return;
            currentShotIndex = Mathf.Clamp(currentShotIndex, 0, library.Count - 1);
            var shot = library.Shots[currentShotIndex];
            try
            {
                EvaluateConstraints(shot);
                var specs = new List<ConstraintSpec>(rules?.Length ?? 0);
                if (rules != null)
                    foreach (var rule in rules)
                        if (IsApplicable(rule)) specs.Add(rule.ToSpec());
                shot.recordedConstraints = specs.ToArray();

                var table = FindAnyObjectByType<TabletopDirector>();
                if (shot.stageAssets == null && table != null && table.StageForQueries.Matches(shot.stage))
                    shot.stageAssets = StageShotPreview.DescribeAssets(table, shot.snapshot);
                var dto = ShotPassportMapper.FromShot(shot, library.SceneId, shot.recordedConstraints);
                ShotPassportStore.SaveNextRevision(dto, ShotPassportStore.ProjectFolder);
                shot.revision = dto.revision;
                shot.savedRevision = dto.revision;
                ForgetReferenceFrame(shot);
                bool hasFrame = false;
                try
                {
                    StoreReferenceFrame(shot, ShotReferenceFrameCapture.Capture(library, shot));
                    hasFrame = true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[镜场 ShotField] 参考帧生成失败: {ex.Message}");
                }

                PassportSaved?.Invoke(dto);
                RefreshUI();
                LastSaveReceipt = hasFrame
                    ? $"已保存镜头 {shot.shotId} · 第{dto.revision}版"
                    : "镜头已保存，参考帧生成失败，请重试";
                ShowNotify(LastSaveReceipt);
            }
            catch (Exception ex)
            {
                ShowNotify("保存失败，请检查存储空间后重试");
                Debug.LogError($"[镜场 ShotField] 护照保存异常: {ex}");
            }
        }

        private void StoreReferenceFrame(ShotData shot, Texture2D texture)
        {
            if (shot == null || texture == null) return;
            ForgetReferenceFrame(shot);
            referenceFrames.Add(shot, texture);
        }

        private void ForgetReferenceFrame(ShotData shot)
        {
            if (shot == null || !referenceFrames.Remove(shot, out var texture)) return;
            if (texture != null)
            {
                if (Application.isPlaying) Destroy(texture);
                else DestroyImmediate(texture);
            }
        }

        private void PruneReferenceFrames()
        {
            var stale = new List<ShotData>();
            foreach (var shot in referenceFrames.Keys)
                if (library == null || library.IndexOf(shot) < 0) stale.Add(shot);
            foreach (var shot in stale) ForgetReferenceFrame(shot);
        }

        private void ReleaseReferenceFrames()
        {
            foreach (var texture in referenceFrames.Values)
                if (texture != null)
                {
                    if (Application.isPlaying) Destroy(texture);
                    else DestroyImmediate(texture);
                }
            referenceFrames.Clear();
        }
    }
}
