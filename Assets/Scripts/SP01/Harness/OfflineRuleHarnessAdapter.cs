using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ShotField.SP01.Harness
{
    /// <summary>Offline suggestions are independent options, not an executable sequence.</summary>
    public sealed class OfflineRuleHarnessAdapter : IHarnessModelAdapter
    {
        public string AdapterId => "offline-rules:director-v1";
        public AdapterCapabilities Capabilities { get; } = new AdapterCapabilities
            { toolCall = false, structuredOutput = true };

        public Task<List<ProposedStep>> ProposeAsync(string userInstruction, SceneReadDataDto scene, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var result = new List<ProposedStep>();
            if (scene == null) return Task.FromResult(result);
            var actor = scene.entities?.Find(e => IsActor(e) && e.entityId.StartsWith("user.actor.", StringComparison.Ordinal))
                ?? scene.entities?.Find(IsActor);
            var prop = scene.entities?.Find(e => e != null && e.kind == "prop" && e.entityId != null &&
                e.entityId.StartsWith("user.prop.", StringComparison.Ordinal) && HarnessValidator.ValidatePoint(e.position));
            if (actor != null)
            {
                var origin = actor.position;
                var start = scene.routes?.Find(r => r != null && r.actorId == actor.entityId)?.from ?? origin;
                var destination = prop != null ? NudgeToward(start, prop.position) : Offset(start, 0.14f, 0.08f);
                if (destination.x == start.x && destination.z == start.z) destination = Offset(start, 0.12f, 0f);
                string instruction = userInstruction ?? "";
                string asset = instruction.Contains("手机") ? "phone" : instruction.Contains("包") ? "bag" : "umbrella";
                string title = asset == "phone" ? "手机" : asset == "bag" ? "手提包" : "雨伞";
                Add(result, "在演员附近补一个可独立采纳的叙事道具，实际落点由片场回读。",
                    new HarnessIntent { tool = HarnessToolNames.ObjectSpawn, assetId = asset, title = title, position = Offset(origin, -0.18f, 0.12f) });
                Add(result, "建议一段短走位，保留现有机位；可独立采纳，不依赖新增道具。",
                    new HarnessIntent { tool = HarnessToolNames.ActorSetRoute, actorId = actor.entityId, from = Copy(start), to = destination });
            }

            var track = scene.tracks?.Find(t => t != null && t.camera == "B" && t.CanReplaceFromSummary && t.keys != null && t.keys.Count >= 2);
            if (track != null)
            {
                var keys = new List<TrajKeyDto>();
                for (int i = 0; i < track.keys.Count; i++)
                {
                    var k = track.keys[i];
                    if (k == null || !HarnessValidator.ValidatePoint(k.position)) { keys.Clear(); break; }
                    float fov = Math.Max(12f, k.fovDeg - 5f * i / (track.keys.Count - 1));
                    keys.Add(new TrajKeyDto { seconds = k.seconds, position = Copy(k.position),
                        yawDeg = k.yawDeg, pitchDeg = k.pitchDeg, fovDeg = fov });
                }
                if (keys.Count >= 2 && keys[keys.Count - 1].fovDeg != track.keys[track.keys.Count - 1].fovDeg)
                    Add(result, "保持 B 机既有位置和时长，逐渐收窄视角以突出主体；不是移动机位。",
                        new HarnessIntent { tool = HarnessToolNames.CameraSetTrajectory, camera = "B", keys = keys });
            }
            if (result.Count < 3 && prop != null)
                Add(result, "微调现有道具的站位，让动作空间更容易在预览中辨认。",
                    new HarnessIntent { tool = HarnessToolNames.ObjectMove, entityId = prop.entityId,
                        position = Offset(prop.position, 0.12f, 0f), yawDeg = prop.yawDeg });
            return Task.FromResult(result);
        }

        static bool IsActor(EntitySummaryDto e) => e != null && e.kind == "actor" &&
            HarnessValidator.IsValidId(e.entityId) && HarnessValidator.ValidatePoint(e.position);

        static Point3Dto NudgeToward(Point3Dto a, Point3Dto b)
        {
            float x = b.x - a.x, z = b.z - a.z;
            float length = (float)Math.Sqrt(x * x + z * z);
            float fraction = length > 0.23f ? 0.23f / length : 1f;
            return Offset(a, x * fraction, z * fraction);
        }

        static Point3Dto Copy(Point3Dto a) => Offset(a, 0f, 0f);
        static Point3Dto Offset(Point3Dto a, float x, float z) =>
            new Point3Dto { x = a.x + x, y = a.y, z = a.z + z };

        static void Add(List<ProposedStep> dst, string reason, HarnessIntent intent)
        {
            if (HarnessValidator.ValidateIntent(intent, out _, out _))
                dst.Add(new ProposedStep { rationale = reason, intent = intent });
        }
    }
}
