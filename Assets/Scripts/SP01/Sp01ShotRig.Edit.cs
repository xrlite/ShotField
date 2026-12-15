// Sp01ShotRig 的编辑接口（partial）：把 A/B 从「只读轨迹」变成「可改、可回退」。
//
// 为什么需要：Cut / PlayTo 只能沿轨道走，导演改一次机位（把 B 推近一档、收两度视场）没有入口，
// 撤销也就无处落。这里只做三件事：拷当前轨道当快照、把轨道写回去、沿 B 的视线推一格。
//
// 写回时参数（aEye / bTo / bFov…）由轨道反推，不另存一份：
// HandoffText 与 Inspector 看到的就是跑在相机上的那组数，避免「记录说推近了、相机没动」。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01ShotRig
    {
        /// <summary>拷出当前 A/B 轨道（快照用）。无轨道返回 null。</summary>
        public CameraTrajectory CaptureTrajectory(string id)
        {
            var traj = TrajectoryOf(id);
            return traj != null && traj.Count > 0 ? traj.Clone() : null;
        }

        /// <summary>
        /// 把一份轨道写回 A/B。place=false 只装轨道不动机位，
        /// 用于冷启动先把两条都装好、最后只落其中一个。
        /// </summary>
        public bool ApplyTrajectory(string id, CameraTrajectory traj, bool place = true)
        {
            if (traj == null || traj.Count == 0) return false;
            if (id != "A" && id != "B") return false;

            if (id == "B")
            {
                TrajectoryB = traj.Clone();
                SyncParamsB(traj);
            }
            else
            {
                TrajectoryA = traj.Clone();
                SyncParamsA(traj);
            }
            return place ? Cut(id, 0f) : true;
        }

        /// <summary>A 是单点轨迹：首点即机位，朝向取轨迹朝向前方 1m。</summary>
        void SyncParamsA(CameraTrajectory traj)
        {
            var p = traj.Evaluate(0f);
            aEye = p.position;
            aFov = p.fieldOfView;
            var fwd = p.rotation * Vector3.forward;
            aLookAt = p.position + (fwd.sqrMagnitude > 1e-6f ? fwd : Vector3.forward);
        }

        /// <summary>B 是首末两点线性推进：反推起点、终点、两端视场与时长。</summary>
        void SyncParamsB(CameraTrajectory traj)
        {
            float dur = traj.totalDuration > 0.01f ? traj.totalDuration : bDuration;
            var p0 = traj.Evaluate(0f);
            var p1 = traj.Evaluate(dur);
            bFrom = p0.position;
            bTo = p1.position;
            bFovFrom = p0.fieldOfView;
            bFovTo = p1.fieldOfView;
            bDuration = Mathf.Max(0.1f, dur);
            // 首点朝向相对「行进方向」的偏转要留成参数：之后改时长重建 B 轨时用户的转向才不丢。
            var dir = (bTo - bFrom).normalized;
            bTurn = dir.sqrMagnitude > 0.0001f
                ? p0.rotation * Quaternion.Inverse(Quaternion.LookRotation(dir, Vector3.up))
                : Quaternion.identity;
        }

        /// <summary>
        /// 只重建 B，不动 A。
        /// 为什么不能用 RebuildTrajectories：那个会拿 aEye/aFov 把 A 也重建一遍，
        /// 而 A 可能是从护照读回的多点轨迹（rev046 有 431 个采样），一重建就被压成单点，等于毁掉用户的 A。
        /// </summary>
        public void RebuildBOnly() => TrajectoryB = BuildB();

        /// <summary>
        /// 沿 B 的起点→终点方向推近（负值拉远），可选抬高机位、同步收/放视场；A 完全不动。
        /// rise 是给「主体出画」留的竖直通道：沙盘里演员比机位高，只靠推拉救不回来。
        /// 落位取 B 的终点（近景那一头），否则改完 bTo/bFovTo 画面毫无变化。
        /// </summary>
        public bool NudgeB(float dolly, float dFov, float rise = 0f)
        {
            var dir = bTo - bFrom;
            if (dir.sqrMagnitude < 1e-8f) dir = Vector3.forward;

            bTo += dir.normalized * dolly;
            bTo.y += rise;
            bFovTo = Mathf.Clamp(bFovTo + dFov, 12f, 90f);
            RebuildBOnly();
            bool ok = Cut("B", bDuration);
            Debug.Log($"[SP01RIG] nudge B dolly={dolly:F3} rise={rise:F3} fovTo={bFovTo:F1} bTo={bTo.ToString("F3")} ok={ok}");
            return ok;
        }

        /// <summary>
        /// 只改 A 的视场（起点与终点一起收/放），B 完全不动。
        /// 剪辑台检查器要的是「当前机位的视角加减」：A 是全景固定机位，推拉会把它变成推轨，
        /// 所以这里只给视场，不动位置。
        /// </summary>
        public bool NudgeA(float dFov)
        {
            aFov = Mathf.Clamp(aFov + dFov, 12f, 90f);
            aFovTo = Mathf.Clamp(aFovTo + dFov, 12f, 90f);
            TrajectoryA = BuildA();
            bool ok = Cut("A", 0f);
            Debug.Log($"[SP01RIG] nudge A fov={aFov:F1} fovTo={aFovTo:F1} ok={ok}");
            return ok;
        }

        /// <summary>
        /// 回看落位：按绝对秒把某机摆到位。与 Cut 的区别是不打日志（回看每帧都调用），
        /// 也不改轨迹本身——回放只借机位，不改导演的编辑结果。
        /// </summary>
        public bool PlaceAt(string id, float t)
        {
            var cam = CameraOf(id);
            var traj = TrajectoryOf(id);
            if (cam == null || traj == null || traj.Count == 0) return false;
            EvaluateAt(traj, Mathf.Clamp(t, 0f, traj.totalDuration), out var pos, out var rot, out var fov);
            if (filmCamera != cam) SetActiveCamera(cam);
            ApplyPlacementTo(cam, pos, rot, fov);
            m_Active = id == "B" ? "B" : "A";
            Playhead = t;
            RememberTime(m_Active, t);
            return true;
        }
    }
}
