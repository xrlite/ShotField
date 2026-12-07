using System;
using UnityEngine;

namespace ShotField.Core
{
    public partial class ShotLibrary
    {
        /// <summary>
        /// 新建镜头。继承时深拷贝上一镜；首镜没有可继承对象时捕获当前场景。
        /// </summary>
        public ShotData CreateShot(SceneCaptureMode captureMode, string intent)
        {
            var shot = new ShotData();
            shot.shotId = NextShotId();
            shot.revision = 1;
            shot.updatedAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).ToString("O");
            shot.updatedBy = defaultUpdatedBy;
            shot.intent = intent ?? "";

            shot.snapshot = captureMode switch
            {
                SceneCaptureMode.InheritLatestOrCapture when Latest != null => Latest.snapshot.Clone(),
                SceneCaptureMode.Empty => new SceneSnapshot(),
                _ => CaptureSnapshot()
            };

            shot.camera = CaptureCamera();
            var project = UnifiedProjectState.Current;
            bool inherited = captureMode == SceneCaptureMode.InheritLatestOrCapture && Latest != null;
            shot.stage = inherited ? Latest.stage : project.ActiveStage;
            if (inherited && Latest.stageAssets != null)
                shot.stageAssets = (ShotStageAsset[])Latest.stageAssets.Clone();
            if (!inherited && captureMode != SceneCaptureMode.Empty)
                project.SyncFromSnapshot(shot.snapshot, shot.camera);
            shot.baseSceneRevision = inherited ? Latest.baseSceneRevision : project.SceneRevision;
            shot.isStale = false;
            shots.Add(shot);
            RecordUndo(shot);
            MarkDirty();
            return shot;
        }

        /// <summary>把当前机位写回某个镜头的独立机位状态（不动场景快照）。</summary>
        public void UpdateCameraOf(ShotData shot)
        {
            RecordUndo(shot);
            shot.camera = CaptureCamera();
            shot.revision += 1;
            shot.lastCheck.Clear();
            shot.checkedAt = null;
            shot.recordedCheck = null;
            shot.updatedAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).ToString("O");
            shot.updatedBy = defaultUpdatedBy;
        }

        /// <summary>把当前场景状态写回某个镜头（会改快照）。</summary>
        public void UpdateSnapshotOf(ShotData shot)
        {
            RecordUndo(shot);
            shot.snapshot = CaptureSnapshot();
            shot.stage = UnifiedProjectState.Current.ActiveStage;
            shot.stageAssets = null;
            UnifiedProjectState.Current.SyncFromSnapshot(shot.snapshot, shot.camera);
            shot.baseSceneRevision = UnifiedProjectState.Current.SceneRevision;
            shot.isStale = false;
            shot.revision += 1;
            shot.lastCheck.Clear();
            shot.checkedAt = null;
            shot.recordedCheck = null;
            shot.updatedAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).ToString("O");
            shot.updatedBy = defaultUpdatedBy;
        }

        private string NextShotId()
        {
            // 不用 Count+1 作基线：删掉高号镜头后 Count 变小会让新建反复撞旧高号并 n++ 膨胀。
            int n = Mathf.Max(lastShotSequence, shots.Count) + 1;
            string id;
            while (true)
            {
                id = sceneId + "-S" + n.ToString("00");
                if (Find(id) == null && Find(id.Substring(sceneId.Length + 1)) == null) break;
                n++;
            }
            lastShotSequence = n;
            return id;
        }
    }
}
