// Sp01ExportBridge 的交付包出口（partial）：交接文本 + 静态参考包 + 动态参考包 + 链清单。
//
// 四个产物全部调用 Core 既有导出器，本文件只负责「把 SP01 的镜头数据喂进去」。
// 护照里的场次口径固定 SC01，与 Sp01ShotRig / Sp01Root 一致；Core 导出器内部同样写死 SC01，
// 因此 SP01 导出的参考包与护照同源，不会出现第二套场次口径。

using System.IO;
using ShotField.Core;

namespace ShotField.SP01
{
    public sealed partial class Sp01ExportBridge
    {
        /// <summary>交接文本：此前从未被调用，这里按 A/B 实际机位与表演参数生成并落盘。</summary>
        public void WriteHandoffText()
        {
            if (rig == null)
            {
                Note("[SP01EXP] 交接文本：缺 Sp01ShotRig，跳过。");
                return;
            }
            var a = rig.LoadShot("A");
            var b = rig.LoadShot("B");
            string text = Sp01HandoffText.Build(rig, perf, a, b);
            NoteArtifact("交接文本", Sp01HandoffText.Save(text, ExportRoot));
        }

        /// <summary>A/B 各打一个静态参考包：护照 + 提示词 + 一张白模参考帧 + 清单。</summary>
        public void ExportReferenceZips()
        {
            ExportOneReferenceZip("A");
            ExportOneReferenceZip("B");
        }

        void PlaceRecorded(string cam, ShotData shot, float time, bool pose = true)
        {
            string takeId = shot.take?.takeId;
            bool localTake = takeId != null && (takeId.StartsWith("SP01_Local") || takeId == "SP01_AB_Perf01");
            if (pose && localTake && !string.IsNullOrEmpty(shot.take.actorId))
            {
                UnityEngine.Transform target = perf && perf.lead && perf.lead.GetComponent<Sp01WorldItem>()?.Id == shot.take.actorId
                    ? perf.lead : null;
                if (target == null)
                    foreach (var wi in FindObjectsByType<Sp01WorldItem>())
                        if (wi != null && wi.Id == shot.take.actorId) { target = wi.transform; break; }
                if (target != null)
                {
                    var key = shot.take.Evaluate(time);
                    target.SetLocalPositionAndRotation(key.position, key.rotation);
                }
            }
            var point = shot.trajectory.Evaluate(time);
            rig.SetActiveCamera(rig.CameraOf(cam));
            rig.ApplyPlacement(point.position, point.rotation, point.fieldOfView);
        }

        /// <summary>
        /// 导出的镜头必须带着当前项目的舞台引用：没有它，Core 的提示词会回退到旧场景预设，
        /// 把车站镜头告诉成「室内客厅 IndoorLiving」（2026-12-14 实测动态参考包提示词）。
        /// </summary>
        static void EnsureStage(ShotData shot)
        {
            if (shot == null || (shot.stage != null && shot.stage.IsValid)) return;
            shot.stage = new StageReference(string.IsNullOrEmpty(Sp01Projects.CurrentId) ? "SP01" : Sp01Projects.CurrentId, 1);
        }

        void ExportOneReferenceZip(string cam)
        {
            var shot = rig ? rig.LoadShot(cam)?.ToShot() : null;
            if (shot == null)
            {
                Note("[SP01EXP] 静态参考包 " + cam + "：无镜头数据，跳过。");
                return;
            }
            EnsureStage(shot);

            string path = Path.Combine(ExportRoot, "SP01_" + cam + "_ref.zip");
            try
            {
                // 先把相机摆到该机位起点再抓帧，保证参考帧与包里的机位是同一眼。
                PlaceRecorded(cam, shot, 0f, false);
                ShotPackageExporter.ExportPackageToFile(shot, GrabClayFrame(), path, "clay_" + cam + ".png");
                NoteArtifact("静态参考包 " + cam, path);
            }
            catch (System.Exception e)
            {
                Note("[SP01EXP] 静态参考包 " + cam + " 失败：" + e.Message);
            }
        }

        /// <summary>动态参考包：护照 + 提示词 + 轨迹 + 白模序列帧 + 清单。</summary>
        public void ExportDynamicZip(string cam)
        {
            var shot = rig ? rig.LoadShot(cam)?.ToShot() : null;
            if (shot == null)
            {
                Note("[SP01EXP] 动态参考包 " + cam + "：无镜头数据，跳过。");
                return;
            }
            EnsureStage(shot);

            var frames = CollectClayFrames(cam);
            string path = Path.Combine(ExportRoot, "SP01_" + cam + "_dynamic.zip");
            try
            {
                ShotPackageDynamicExporter.ExportDynamicPackageToFile(shot, frames, path, clayFps);
                NoteArtifact("动态参考包 " + cam + "（" + frames.Count + " 帧）", path);
            }
            catch (System.Exception e)
            {
                Note("[SP01EXP] 动态参考包 " + cam + " 失败：" + e.Message);
            }
        }

        /// <summary>链清单：把各镜头按 TimelineChainModel.AddCapture 收进同一份离线链。</summary>
        public void ExportChainManifest()
        {
            var model = new TimelineChainModel();
            var added = new System.Collections.Generic.HashSet<string>();
            var a = rig.LoadShot("A")?.ToShot();
            var b = rig.LoadShot("B")?.ToShot();
            if (a != null && added.Add(a.shotId)) model.AddCapture(a);
            if (b != null && added.Add(b.shotId)) model.AddCapture(b);
            string folder = Sp01Root.SaveDirOverride;
            if (Directory.Exists(folder))
            {
                foreach (var dir in Directory.GetDirectories(folder, "SC01-S*"))
                {
                    string sid = Path.GetFileName(dir);
                    if (added.Contains(sid)) continue;
                    var extra = ShotPassportStore.LoadLatest(sid, folder)?.ToShot();
                    if (extra != null && added.Add(extra.shotId)) model.AddCapture(extra);
                }
            }

            var proposal = new ChainProposalDto
            {
                sceneTitle = Sp01Projects.Title(Sp01Projects.CurrentId),
                sourceScript = Sp01Projects.ReadMeta(Sp01Projects.CurrentId)?.story ?? ""
            };
            try
            {
                var manifest = ChainExporter.BuildManifest(model, proposal, "sp01_ab_chain");
                NoteArtifact("链清单", ChainExporter.SaveManifest(manifest));
            }
            catch (System.Exception e)
            {
                Note("[SP01EXP] 链清单失败：" + e.Message);
            }
        }
    }
}
