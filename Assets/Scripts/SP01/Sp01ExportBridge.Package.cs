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

        void ExportOneReferenceZip(string cam)
        {
            var shot = director != null ? director.Snapshot(cam) : null;
            if (shot == null)
            {
                Note("[SP01EXP] 静态参考包 " + cam + "：无镜头数据，跳过。");
                return;
            }
            shot.take = perf != null ? perf.BuildTake() : null;
            string path = Path.Combine(ExportRoot, "SP01_" + cam + "_ref.zip");
            try
            {
                // 先把相机摆到该机位起点再抓帧，保证参考帧与包里的机位是同一眼。
                if (rig != null) rig.Cut(cam, 0f);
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
            var shot = director != null ? director.Snapshot(cam) : null;
            if (shot == null)
            {
                Note("[SP01EXP] 动态参考包 " + cam + "：无镜头数据，跳过。");
                return;
            }
            shot.take = perf != null ? perf.BuildTake() : null;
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

        /// <summary>链清单：把 A/B 两条镜头按 TimelineChainModel.AddCapture 收进同一份离线链。</summary>
        public void ExportChainManifest()
        {
            var model = new TimelineChainModel();
            var a = director != null ? director.Snapshot("A") : null;
            var b = director != null ? director.Snapshot("B") : null;
            if (a != null) model.AddCapture(a);
            if (b != null) model.AddCapture(b);

            var proposal = new ChainProposalDto
            {
                sceneTitle = "SC01 · 五毛钱的微光",
                sourceScript = "SP01_MVP 空间导演台：A/B 双机位现场记录"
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
