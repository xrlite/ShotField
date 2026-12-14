// Sp01ShotRig 的护照读写（partial）。
//
// 口径（与主文件一致）：护照里 cameraTrajectory 存的是「沙盘基准下的世界坐标」，
// 读回时由 ApplyPlacement 按当前 Stage 缩放换算成本地坐标，因此同一份护照在沙盘与 1:1 下
// 都能落到构图一致的位置。旧护照（rev044 / rev009）即按此口径写入，无需重存。
//
// shot.camera 存的是 ShotCameraState.FromCamera 抓到的真实相机状态，属于「当时那一眼」的记录，
// 会随尺度不同而不同，属正常，不作构图依据。

using ShotField.Core;
using System.IO;
using System.Linq;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01ShotRig
    {
        /// <summary>把 A 或 B 写成一条真实镜头记录（含机位状态与轨迹），返回落盘路径。</summary>
        public string RecordShot(string id, ActorTake take)
        {
            if (filmCamera == null) return null;
            var traj = TrajectoryOf(id);
            if (traj == null) return null;

            // 先把相机摆到起始机位，再取状态，保证记录的机位与轨迹首点一致。
            Cut(id, 0f);

            var shot = new ShotData
            {
                shotId = id == "B" ? ShotIdB : ShotIdA,
                cameraId = id == "B" ? CameraIdB : CameraIdA,
                trajectory = traj.Clone(),
                take = take != null ? take.Clone() : null,
                intent = id == "B" ? "B 低机位近景，沿路径推行，锁主演" : "A 全景固定，交代人物与空间"
            };
            shot.camera = ShotCameraState.FromCamera(filmCamera);
            // 护照要能回答「这条拍的是哪个项目」：缺了它，导出提示词会回退到旧场景预设名。
            shot.stage = new StageReference(string.IsNullOrEmpty(Sp01Projects.CurrentId) ? "SP01" : Sp01Projects.CurrentId, 1);
            shot.updatedBy = "SP01";

            // 场次口径固定 SC01：SP01 是空间版场景，拍的是同一场次的两个镜头。
            // 护照 ID 由 mapper 按 sceneId 拼，因此这里必须是 SC01，否则会拼出 SP01-xx 这种非法 ID。
            var dto = ShotPassportMapper.FromShot(shot, "SC01", null, shot.cameraId);
            string folder = Sp01Root.SaveDirOverride;
            string path = ShotPassportStore.SaveNextRevision(dto, folder);
            Debug.Log($"[SP01RIG] record {shot.shotId} camera={shot.cameraId} trajSamples={traj.Count} path={path}");
            return path;
        }

        static bool HasActorTake(ShotPassportDto saved) =>
            saved?.actorTake != null &&
            (!string.IsNullOrEmpty(saved.actorTake.takeId) ||
             (saved.actorTake.keyframes != null && saved.actorTake.keyframes.Count > 0));

        static bool IsDefaultEmptyShell(ShotPassportDto saved) =>
            !HasActorTake(saved) &&
            (saved.intent == "A 全景固定，交代人物与空间" || saved.intent == "B 低机位近景，沿路径推行，锁主演");

        /// <summary>最近一次 LoadShot 匹配到几条可用记录（换 Take 的循环范围；不含默认空壳）。</summary>
        public int LastMatchCount { get; private set; }

        /// <summary>重开后按 id 读回镜头记录；返回 null 表示没有。take = 0 取最新一条，n 取第 n 条更早的记录（换 Take 用，历史记录不覆盖）。</summary>
        public ShotPassportDto LoadShot(string id, int take = 0)
        {
            bool customCam = id != "A" && id != "B";
            string shotId = id == "B" ? ShotIdB : ShotIdA;
            string folder = Sp01Root.SaveDirOverride;
            ShotPassportDto dto = null;
            string camera = customCam ? id : (id == "B" ? CameraIdB : CameraIdA);
            var matches = new System.Collections.Generic.List<ShotPassportDto>();
            // ShotLibrary numbers takes chronologically. The first take can be B.
            if (Directory.Exists(folder))
            {
                var files = new DirectoryInfo(folder).EnumerateDirectories("SC01-S*")
                    .Where(dir => System.Text.RegularExpressions.Regex.IsMatch(dir.Name, @"^SC01-S[0-9]+$"))
                    .SelectMany(dir => dir.EnumerateFiles("rev*.json"))
                    .Where(file => System.Text.RegularExpressions.Regex.IsMatch(file.Name, @"^rev[0-9]{3,}\.json$"))
                    .OrderByDescending(file => file.LastWriteTimeUtc).ThenByDescending(file => file.Name);
                foreach (var file in files)
                {
                    ShotPassportDto saved;
                    try { saved = ShotPassportStore.Load(file.FullName); }
                    catch (System.Exception ex) when (ex is IOException || ex is System.FormatException ||
                        ex is System.ArgumentException || ex is System.UnauthorizedAccessException)
                    {
                        Debug.LogWarning($"[SP01RIG] 跳过无法读取的记录 {file.Directory.Name}/{file.Name}");
                        continue;
                    }
                    if (saved == null || saved.cameraTrajectory == null) continue;
                    bool match = customCam
                        ? saved.cameraId == camera
                        : (saved.cameraId == camera || (string.IsNullOrEmpty(saved.cameraId) && saved.shot_id == shotId));
                    if (match)
                    {
                        if (IsDefaultEmptyShell(saved)) { dto ??= saved; continue; }
                        matches.Add(saved);
                    }
                }
            }
            if (matches.Count > 0) dto = matches[Mathf.Clamp(take, 0, matches.Count - 1)];
            LastMatchCount = matches.Count;
            if (dto == null)
                Debug.Log($"[SP01RIG] load {camera} 没有记录 folder={folder}");
            else
                Debug.Log($"[SP01RIG] load {dto.shot_id} rev={dto.revision} samples={(dto.cameraTrajectory != null ? dto.cameraTrajectory.samples.Count : 0)} takeFrames={(dto.actorTake != null ? dto.actorTake.keyframes.Count : 0)}");
            return dto;
        }

        /// <summary>把读回的镜头摆到相机上（导演重开后回看某一机）。t 为绝对秒。</summary>
        public bool ApplyLoaded(ShotPassportDto dto, float t = 0f)
        {
            if (dto == null || dto.cameraTrajectory == null || filmCamera == null) return false;
            var traj = CameraTrajectory.FromDto(dto.cameraTrajectory);
            if (traj == null || traj.Count == 0) return false;

            var p = traj.Evaluate(t);
            ApplyPlacement(p.position, p.rotation, p.fieldOfView);
            m_Active = dto.cameraId == CameraIdB || (string.IsNullOrEmpty(dto.cameraId) && dto.shot_id == ShotIdB) ? "B" : "A";
            return true;
        }
    }
}
