using System;
using System.Collections.Generic;
using System.Globalization;

namespace ShotField.SP01.Harness
{
    public enum HarnessProposalPhase
    {
        Idle, ReadingScene, Proposing, ReadyForReview, PartiallyApplied, Applied,
        TakenOverByDirector, RolledBack, Failed
    }

    public enum ProposalStepStatus { Pending, Locked, Skipped, Applied, RolledBack, Failed }

    [Serializable]
    public sealed class ProposalValues
    {
        public Point3Dto position;
        public float? yawDeg;
        public Point3Dto from, to;
        public List<TrajKeyDto> keys;
        public string summary;
    }

    [Serializable]
    public sealed class ProposalStepPreview
    {
        public int stepIndex;
        public string tool, targetId, targetName, action, rationale, lockReason, unavailableReason;
        public ProposalValues before, after;
        public HarnessRisk risk;
        public ProposalStepStatus status;
        public bool IsLocked => !string.IsNullOrEmpty(lockReason);
    }

    [Serializable]
    public sealed class HarnessProposalReview
    {
        public HarnessProposalPhase phase;
        public string adapterId, projectId, baseVersion, reviewVersion;
        public HarnessErrorDto error;
        public List<ProposalStepPreview> steps = new List<ProposalStepPreview>();
    }

    internal static class HarnessProposalPreview
    {
        internal static ProposalStepPreview Build(int index, ProposedStep step, SceneReadDataDto scene)
        {
            var intent = step.intent;
            var item = new ProposalStepPreview
            {
                stepIndex = index, tool = intent.tool, rationale = step.rationale, risk = HarnessToolNames.RiskOf(intent.tool),
                before = new ProposalValues { summary = "未设置" }, after = new ProposalValues { summary = "无变更" }
            };
            switch (intent.tool)
            {
                case HarnessToolNames.ObjectSpawn:
                    item.action = "添加道具";
                    item.targetId = intent.assetId;
                    item.targetName = intent.title;
                    item.before.summary = "尚未创建；实际 ID 由片场分配";
                    item.after = Pose(intent.position, intent.yawDeg);
                    item.after.summary += "（拟落点）";
                    break;
                case HarnessToolNames.ObjectMove:
                    item.action = "移动道具";
                    ApplyEntity(item, scene, intent.entityId);
                    item.after = Pose(intent.position, intent.yawDeg);
                    var entity = scene.entities.Find(e => e.entityId == intent.entityId);
                    if (entity != null && entity.kind != "prop") item.unavailableReason = "共驾只允许用该工具移动道具";
                    break;
                case HarnessToolNames.ActorSetRoute:
                    item.action = "调整演员走位";
                    ApplyEntity(item, scene, intent.actorId);
                    var previous = scene.entities.Find(e => e.entityId == intent.actorId);
                    if (previous != null && previous.kind != "actor") item.unavailableReason = "目标不是演员";
                    var route = scene.routes.Find(r => r.actorId == intent.actorId);
                    item.before = route != null ? Route(route.from, route.to) : new ProposalValues { summary = "未排走位" };
                    item.after = Route(intent.from, intent.to);
                    break;
                case HarnessToolNames.CameraSetTrajectory:
                    item.action = "调整机位轨迹";
                    item.targetId = intent.camera;
                    item.targetName = intent.camera + " 机";
                    var track = scene.tracks.Find(t => t.camera == intent.camera);
                    if (track == null || !track.CanReplaceFromSummary)
                        item.unavailableReason = "缺少完整可回读轨迹，或当前镜头含不支持的滚转/角度";
                    item.before = Track(track?.keys);
                    item.after = Track(intent.keys);
                    if (!string.IsNullOrEmpty(track?.lookTargetId))
                        item.after.summary += "；实际朝向受跟拍目标约束";
                    break;
                default:
                    item.action = "此工具不在共驾采纳范围";
                    item.unavailableReason = "保存、质检和单独读取不随提案写入，由导演另行发起";
                    break;
            }
            return item;
        }

        static void ApplyEntity(ProposalStepPreview item, SceneReadDataDto scene, string id)
        {
            var e = scene.entities.Find(x => string.Equals(x.entityId, id, StringComparison.Ordinal));
            item.targetId = id;
            item.targetName = e?.title ?? id;
            if (e == null) item.unavailableReason = "当前场次找不到目标";
            else item.before = Pose(e.position, e.yawDeg);
        }

        static ProposalValues Pose(Point3Dto p, float yaw) => new ProposalValues
        { position = Copy(p), yawDeg = yaw, summary = $"位置 {Point(p)} 米，朝向 {F(yaw)}°" };

        internal static ProposalValues Route(Point3Dto a, Point3Dto b) => new ProposalValues
        { from = Copy(a), to = Copy(b), summary = $"从 {Point(a)} 到 {Point(b)} 米（地面端点）" };

        static ProposalValues Track(List<TrajKeyDto> keys)
        {
            var values = new ProposalValues { keys = new List<TrajKeyDto>(), summary = "无轨迹" };
            if (keys == null || keys.Count == 0) return values;
            foreach (var k in keys)
                values.keys.Add(new TrajKeyDto { seconds = k.seconds, position = Copy(k.position),
                    yawDeg = k.yawDeg, pitchDeg = k.pitchDeg, fovDeg = k.fovDeg });
            var first = keys[0];
            var last = keys[keys.Count - 1];
            values.summary = $"{keys.Count} 点，{F(last.seconds)} 秒；起止 {Point(first.position)} → {Point(last.position)} 米，" +
                $"FOV {F(first.fovDeg)}° → {F(last.fovDeg)}°";
            return values;
        }

        static Point3Dto Copy(Point3Dto p) => p == null ? null : new Point3Dto { x = p.x, y = p.y, z = p.z };
        static string Point(Point3Dto p) => p == null ? "未知" : $"({F(p.x)}, {F(p.y)}, {F(p.z)})";
        static string F(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
