// 预设与时间轴底座：把 Core 的相机机位、运镜、表演、时间轴四套数据接进 SP01。
//
// 为什么先「读」再「装」：DeckDigest 只报账（有几套、每套叫什么、视场多少），
// 装的动作全部显式调用 LoadMotion / LoadCameraPreset，且装 B 之前先压一条镜头撤销，
// 免得导演点错一次预设就丢掉手上的机位。
//
// 时间轴两路：BuildChain 用 A/B 两条实拍快照成链（无 AI 也能看到时间轴长度），
// ChainFromProposal 走第 2 段留下的 AI 提案（lastChain → TimelineChainModel.FromProposal）。

using System.Text;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01PresetDeck : MonoBehaviour
    {
        [Tooltip("留空自动找")]
        public Sp01ShotRig rig;
        public Sp01TakeDirector director;
        public Sp01AiBridge ai;

        public string DeckDigest { get; private set; } = "预设：未读";
        public string ChainDigest { get; private set; } = "时间轴：未读";
        public string LastNote { get; private set; } = "预设：待命";
        public TimelineChainModel Chain { get; private set; } = new TimelineChainModel();

        void Awake()
        {
            if (rig == null) rig = FindAnyObjectByType<Sp01ShotRig>();
            if (director == null) director = FindAnyObjectByType<Sp01TakeDirector>();
            if (ai == null) ai = FindAnyObjectByType<Sp01AiBridge>();
        }

        /// <summary>报账：三套预设各有哪些条目、视场与默认时长。</summary>
        public bool ReadDeck()
        {
            var sb = new StringBuilder();

            sb.Append("运镜 ").Append(System.Enum.GetValues(typeof(CameraMotionType)).Length)
              .Append(" 种（").Append(CameraMotionPresets.DefaultDuration.ToString("F1")).Append("s / ")
              .Append(CameraMotionPresets.SampleRate).Append("Hz）：");
            foreach (CameraMotionType t in System.Enum.GetValues(typeof(CameraMotionType))) sb.Append(t).Append(' ');
            sb.AppendLine();

            sb.Append("机位 ").Append(CameraPreset.Count).Append(" 种：");
            for (int i = 0; i < CameraPreset.Count; i++)
            {
                var id = (CameraPresetId)i;
                sb.Append(CameraPreset.DisplayName(id)).Append('(').Append(CameraPreset.FieldOfViews[i].ToString("F0")).Append("°) ");
            }
            // Core 的 IsPlausible 按 SC01 房间约定（z∈[0,4]、机位在 +z 侧）判定；
            // SP01 片场机位在 -z 侧、单位也不同，所以不拿它当门禁，只报账条目数。
            sb.Append("· 护栏：Core 合理性判据按 SC01 房间坐标，本场景不适用（不据此拦预设）");
            sb.AppendLine();

            sb.Append("表演 ").Append(System.Enum.GetValues(typeof(ActorPoseType)).Length)
              .Append(" 种（默认 ").Append(ActorPosePresets.DefaultDuration.ToString("F1")).Append("s）：");
            foreach (ActorPoseType p in System.Enum.GetValues(typeof(ActorPoseType))) sb.Append(p).Append(' ');

            DeckDigest = sb.ToString().TrimEnd('\n');
            return true;
        }

        /// <summary>把 Core 运镜预设装进 B 机位并落位；装前压一条撤销。</summary>
        public bool LoadMotion(string kind)
        {
            if (rig == null) rig = FindAnyObjectByType<Sp01ShotRig>();
            if (director == null) director = FindAnyObjectByType<Sp01TakeDirector>();
            if (rig == null) { LastNote = "预设：缺 Sp01ShotRig"; return false; }

            CameraMotionType type;
            if (!System.Enum.TryParse(kind, true, out type))
            {
                LastNote = "预设：未知运镜 " + kind;
                return false;
            }

            var target = rig.lookTarget != null ? rig.lookTarget.position : rig.aLookAt;
            var traj = CameraMotionPresets.CreatePreset(type, target, Mathf.Max(1f, rig.bDuration));
            var before = director != null ? director.Snapshot("B") : null;
            if (before != null && director.library != null) director.library.RecordUndo(before);

            bool ok = rig.ApplyTrajectory("B", traj);
            LastNote = string.Format("装运镜 {0} → B，{1} 点 / {2:F1}s{3}",
                type, traj.Count, traj.totalDuration, ok ? "" : "（失败）");
            return ok;
        }

        /// <summary>把 Core 的机位预设装成 A 的单点轨迹（A 是固定机位，单点即语义正确）。</summary>
        public bool LoadCameraPreset(int index)
        {
            if (rig == null) rig = FindAnyObjectByType<Sp01ShotRig>();
            if (rig == null) { LastNote = "预设：缺 Sp01ShotRig"; return false; }
            if (index < 0 || index >= CameraPreset.Count) { LastNote = "预设：机位序号越界 " + index; return false; }

            var anchor = rig.lookTarget != null ? rig.lookTarget.position : rig.aLookAt;
            var state = CameraPreset.Build((CameraPresetId)index, anchor);
            var traj = new CameraTrajectory();
            traj.AddPoint(0f, state.position, state.rotation, state.fieldOfView);

            bool ok = rig.ApplyTrajectory("A", traj);
            LastNote = string.Format("装机位 A ← {0}（{1:F0}°）{2}",
                CameraPreset.DisplayName((CameraPresetId)index), state.fieldOfView, ok ? "" : "（失败）");
            return ok;
        }

        /// <summary>用 A/B 两条实拍快照成链，报段数与总时长。</summary>
        public bool BuildChain()
        {
            if (director == null) director = FindAnyObjectByType<Sp01TakeDirector>();
            var model = new TimelineChainModel();
            int added = 0;
            if (director != null)
            {
                if (model.AddCapture(director.Snapshot("B"))) added++;
                if (model.AddCapture(director.Snapshot("A"))) added++;
            }

            Chain = model;
            ChainDigest = string.Format("时间轴 {0} 段 / {1:F2}s：{2}", model.Count, model.TotalDuration, Describe(model));
            return added > 0;
        }

        /// <summary>第 2 段 AI 提案 → 时间轴模型（拒绝条目天然被过滤）。</summary>
        public bool ChainFromProposal()
        {
            if (ai == null) ai = FindAnyObjectByType<Sp01AiBridge>();
            if (ai == null || ai.lastChain == null)
            {
                ChainDigest = "时间轴：尚无 AI 提案（先跑一次 RequestProposal）";
                return false;
            }

            Chain = TimelineChainModel.FromProposal(ai.lastChain);
            ChainDigest = string.Format("提案时间轴 {0} 段 / {1:F2}s：{2}", Chain.Count, Chain.TotalDuration, Describe(Chain));
            return Chain.Count > 0;
        }

        static string Describe(TimelineChainModel model)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < model.clips.Count; i++)
            {
                var c = model.clips[i];
                if (i > 0) sb.Append(" → ");
                sb.Append(c.shotId).Append('(').Append(c.durationSeconds.ToString("F1")).Append("s)");
            }
            return sb.Length > 0 ? sb.ToString() : "空";
        }
    }
}
