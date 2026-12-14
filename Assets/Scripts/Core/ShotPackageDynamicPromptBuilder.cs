using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>
    /// 动态参考包 generation_prompt.txt 构建器：
    /// 输出中英双语、结构化且可直接喂给 Seedance 等视频生成模型的提示词规格（> 300B）。
    /// </summary>
    public static class ShotPackageDynamicPromptBuilder
    {
        public static string Build(ShotData shot, CameraTrajectory trajectory, float duration, int fps, int frameCount)
        {
            var cam = shot.camera ?? new ShotCameraState();
            float normAspect = ShotCameraState.NormalizeAspect(cam.aspect);
            string aspectStr = normAspect < 1f ? "9:16" : "16:9";
            string stageName = ResolveStageLabel(shot);
            string cameraMotion = DescribeCameraMotion(cam, trajectory);
            string actorSummary = DescribeActorTake(shot);
            string constraintSummary = DescribeConstraints(shot);
            string intentText = string.IsNullOrWhiteSpace(shot.intent)
                ? "Maintain subject framing and spatial blocking continuity"
                : shot.intent.Trim();

            var sb = new StringBuilder(1024);
            sb.AppendLine($"# Dynamic Shot Reference Spec / 动态分镜参考规格: {shot.shotId} rev{shot.revision}");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Duration: {0:F2}s | FPS: {1} | Frames: {2} | Aspect: {3} ({4:F4})",
                duration, fps, frameCount, aspectStr, normAspect));
            sb.AppendLine($"Stage / 舞台环境: {stageName}");
            sb.AppendLine($"Camera / 机位参数: Size={cam.shotSize}, Angle={cam.angle}, FOV={cam.fieldOfView:F1}deg");
            sb.AppendLine($"Camera Motion / 运镜摘要: {cameraMotion}");
            sb.AppendLine($"Actor Take / 演员表演: {actorSummary}");
            sb.AppendLine($"Constraints / 约束规则: {constraintSummary}");
            sb.AppendLine($"Director Intent / 导演意图: {intentText}");
            sb.AppendLine();
            sb.AppendLine("## Video Model Prompt / 视频生成提示词");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Prompt: @Clay Render 1, {0} aspect ratio, {1} shot ({2}, FOV {3:F0}deg), {4}, {5}. Scene: {6}. Intent: {7}. Consistent clay blocking and lighting.",
                aspectStr, cam.shotSize, cam.angle, cam.fieldOfView,
                cameraMotion, actorSummary, stageName, intentText));
            return sb.ToString();
        }

        private static string ResolveStageLabel(ShotData shot)
        {
            var current = StagePresetCatalog.Current;
            bool hasStage = shot.stage != null && shot.stage.IsValid;
            // 预设名只在它就是这条镜头的舞台时才能报：SP01 的镜头舞台是用户项目，
            // 报成「室内客厅 (IndoorLiving)」会把车站镜头告诉成客厅（2026-12-14 实测动态参考包提示词）。
            bool presetMatches = current != null && hasStage &&
                string.Equals(current.presetId.ToString(), shot.stage.Id, System.StringComparison.OrdinalIgnoreCase);
            string presetLabel = current != null && (!hasStage || presetMatches)
                ? $"{current.displayName} ({current.presetId}, {current.environmentMode})"
                : null;
            if (hasStage)
                return presetLabel != null
                    ? $"{presetLabel} | Ref={shot.stage.Id}_v{shot.stage.Version}"
                    : $"Ref={shot.stage.Id}_v{shot.stage.Version}";
            return presetLabel ?? "unspecified stage";
        }

        private static string DescribeCameraMotion(ShotCameraState cam, CameraTrajectory traj)
        {
            if (traj == null || traj.Count == 0)
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "Locked static camera at ({0:F2}, {1:F2}, {2:F2})",
                    cam.position.x, cam.position.y, cam.position.z);
            }
            var first = traj.points[0];
            var last = traj.points[traj.Count - 1];
            float dist = Vector3.Distance(first.position, last.position);
            float angle = Quaternion.Angle(first.rotation, last.rotation);
            string kind = dist >= 0.02f || angle >= 1.5f ? "6DoF dynamic camera move" : "Static hold camera";
            return string.Format(CultureInfo.InvariantCulture,
                "{0} ({1} pts, start=({2:F2},{3:F2},{4:F2}) -> end=({5:F2},{6:F2},{7:F2}), delta={8:F2}m / {9:F1}deg)",
                kind, traj.Count,
                first.position.x, first.position.y, first.position.z,
                last.position.x, last.position.y, last.position.z,
                dist, angle);
        }

        private static string DescribeActorTake(ShotData shot)
        {
            var take = shot.take;
            if (take == null || take.Count == 0)
                return "No recorded actor motion (static staging pose)";

            var first = take.keyframes[0];
            var last = take.keyframes[take.Count - 1];
            float disp = Vector3.Distance(first.position, last.position);
            float yawDelta = Quaternion.Angle(first.rotation, last.rotation);
            string ikSummary = SummarizeIkTargets(take);
            return string.Format(CultureInfo.InvariantCulture,
                "Actor={0}, Take={1}, Keyframes={2}, IK=[{3}], Displacement={4:F2}m, RotDelta={5:F1}deg",
                take.actorId, take.takeId, take.Count, ikSummary, disp, yawDelta);
        }

        private static string SummarizeIkTargets(ActorTake take)
        {
            if (take.performanceFrames == null || take.performanceFrames.Count == 0) return "RootOnly";
            PerformanceTargets combined = PerformanceTargets.None;
            for (int i = 0; i < take.performanceFrames.Count; i++)
                combined |= take.performanceFrames[i].Targets;
            if (combined == PerformanceTargets.None) return "RootOnly";
            var parts = new List<string>(3);
            if ((combined & PerformanceTargets.Head) != 0) parts.Add("Head");
            if ((combined & PerformanceTargets.LeftHand) != 0) parts.Add("LHand");
            if ((combined & PerformanceTargets.RightHand) != 0) parts.Add("RHand");
            return parts.Count > 0 ? string.Join("+", parts) : "RootOnly";
        }

        private static string DescribeConstraints(ShotData shot)
        {
            int count = shot.recordedConstraints != null ? shot.recordedConstraints.Length : 0;
            int locked = shot.lockedRules != null ? shot.lockedRules.Count : 0;
            if (count == 0 && locked == 0) return "No active constraint overrides (default framing safety)";
            var names = new List<string>();
            if (shot.recordedConstraints != null)
            {
                for (int i = 0; i < shot.recordedConstraints.Length && names.Count < 4; i++)
                {
                    string rule = shot.recordedConstraints[i]?.ruleName;
                    if (!string.IsNullOrEmpty(rule)) names.Add(rule);
                }
            }
            return $"{count} specs ({string.Join(", ", names)}), {locked} locked rules";
        }
    }
}
