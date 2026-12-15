// 调机位：导演在工具条上按一格，就把「当前机位」挪一格，写回同一条轨迹并压撤销。
//
// 为什么单独一层：机位数据只有一份（Sp01ShotRig 的 A/B 轨迹）。AI 改它走 ApplyDirectorTrajectory，
// 用户改它也必须走同一条 —— 否则用户刚挪完，下一次切机位又弹回原处。这里只做「按一下 = 一次轨迹变换」，
// 不新建第二套机位参数。
//
// 三个控制维度各算各的（任务书 §13）：
//   位置（推拉 / 横移 / 升降）→ 整条轨迹平移；
//   朝向（左转 / 右转 / 俯仰）→ 每个采样点的朝向绕当前机位转，路径形状不动；
//   视场（广角 / 长焦）→ 每个采样点的 fov。
// 时长不在这里改：它在剪辑台检查器里（改时长会重建 B 轨，属于剪辑而不是取景）。
//
// 自由朝向：机位默认锁主体（ApplyPlacementTo 每次落位都按主体重瞄）。用户一旦亲手转过机位，
// 这台机就转成自由朝向，否则转了也白转；「锁主体」一键可以再锁回去。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01TakeDirector
    {
        /// <summary>每次平移的步长（沙盘基准米）。</summary>
        public const float AdjustStep = 0.05f;
        /// <summary>每次转向的步长（度）。</summary>
        public const float AdjustTurn = 5f;
        /// <summary>每次改视场的步长（度）。</summary>
        public const float AdjustFov = 4f;

        /// <summary>按操作名改一次机位；cam 留空 = 当前机。turnStep 供气泡用更大的转向步长。返回给状态行的一句回执。</summary>
        public string Adjust(string op, string cam = null, float turnStep = AdjustTurn)
        {
            if (rig == null || library == null) return "调机位：机位未就绪";
            if (Sp01ToolRail.Recording) return "调机位：拍摄中，先点停止";
            if (IsReplaying || Sp01ExportBridge.FilmBusy) return "调机位：回看或出片中，先退出";
            string id = string.IsNullOrEmpty(cam) ? rig.ActiveCamera : (cam == "B" ? "B" : "A");
            var film = rig.CameraOf(id);
            if (film == null) return "调机位：无摄影机";
            // 调的不是当前机（点的是另一台机的机身）：先切过去，监视器才会显示正在调的那一台。
            if (rig.filmCamera != film) rig.Cut(id, rig.TimeOf(id));

            if (op == "swap")
            {
                string other = id == "B" ? "A" : "B";
                if (!rig.Cut(other, other == "B" ? rig.bDuration : 0f)) return "换机位：失败";
                LastVerdict = FrameVerdict();
                return $"机位{other} · {LastVerdict}";
            }
            if (op == "lock")
            {
                bool free = rig.ToggleFreeLook(id);
                // 解锁：把轨迹整体对齐到眼前这一帧的朝向（此前是锁主体的，落位朝向与轨迹里存的不同），
                // 否则一点「自由朝向」画面就跳回设计朝向。锁定则相反：落位重新按主体瞄。
                if (free) RebaseToView(id, film);
                rig.PlaceAt(id, rig.TimeOf(id));
                LastVerdict = FrameVerdict();
                return free ? $"机位{id} · 自由朝向（不再自动瞄主体）· {LastVerdict}"
                            : $"机位{id} · 已锁主体 · {LastVerdict}";
            }
            if (op == "reset")
            {
                var def = id == "B" ? rig.DefaultB : rig.DefaultA;
                if (def == null) return "调机位：无默认机位";
                rig.SetFreeLook(id, false);
                if (!ApplyDirectorTrajectory(id, def.Clone(), true)) return "调机位：复位失败";
                return $"机位{id} · 已复位 · {LastVerdict}";
            }

            var traj = rig.CaptureTrajectory(id);
            if (traj == null || traj.Count == 0) return "调机位：无轨迹";

            Quaternion view = film.transform.rotation;
            Vector3 fwd = view * Vector3.forward, right = view * Vector3.right;
            Vector3 move = Vector3.zero;
            float yaw = 0f, pitch = 0f, fov = 0f;
            string what;
            switch (op)
            {
                case "in":     move = fwd * AdjustStep;          what = "推近"; break;
                case "out":    move = -fwd * AdjustStep;         what = "拉远"; break;
                case "left":   move = -right * AdjustStep;       what = "左移"; break;
                case "right":  move = right * AdjustStep;        what = "右移"; break;
                case "up":     move = Vector3.up * AdjustStep;   what = "升高"; break;
                case "down":   move = Vector3.down * AdjustStep; what = "降低"; break;
                case "yawl":   yaw = turnStep;                   what = "左转"; break;
                case "yawr":   yaw = -turnStep;                  what = "右转"; break;
                case "pitchd": pitch = -turnStep;                what = "俯视"; break;
                case "pitchu": pitch = turnStep;                 what = "仰视"; break;
                case "wide":   fov = AdjustFov;                  what = "广角"; break;
                case "tele":   fov = -AdjustFov;                 what = "长焦"; break;
                default: return "调机位：未知操作";
            }

            // 亲手转过机位 → 这台机转自由朝向，否则落位时又被主体拉回去。
            // 第一次转之前机位是锁主体的：轨迹里存的朝向与用户眼前这一帧不同，先对齐再转，
            // 否则「转 5°」实际跳了十几度（2026-12-15 Editor 实测：点两次左转偏航变了 19°）。
            Quaternion rebase = Quaternion.identity;
            if (yaw != 0f || pitch != 0f)
            {
                rig.SetFreeLook(id, true);
                rebase = ViewRebase(traj, film, rig.Playhead);
            }

            // 轨迹存的是「沙盘基准坐标」：世界位移要先换算成基准位移（本地 × BaseScale）。
            var stage = film.transform.parent;
            Vector3 shift = move.sqrMagnitude > 0f
                ? (stage != null ? stage.InverseTransformVector(move) * Sp01ShotRig.BaseScale : move)
                : Vector3.zero;
            for (int i = 0; i < traj.points.Count; i++)
            {
                var p = traj.points[i];
                p.position += shift;
                if (yaw != 0f) p.rotation = Quaternion.Euler(0f, yaw, 0f) * rebase * p.rotation;
                if (pitch != 0f) p.rotation = p.rotation * Quaternion.Euler(pitch, 0f, 0f);
                if (fov != 0f) p.fieldOfView = Mathf.Clamp(p.fieldOfView + fov, 12f, 100f);
                traj.points[i] = p;
            }
            if (!ApplyDirectorTrajectory(id, traj, true)) return "调机位：失败";
            Debug.Log($"[SP01DIR] adjust cam={id} op={op} shift={shift.ToString("F3")} yaw={yaw:F0} pitch={pitch:F0} fov={fov:F0} verdict={LastVerdict}");
            return $"机位{id} · {what} · {LastVerdict}";
        }

        /// <summary>当前落位朝向相对「轨迹在播放头处存的那个朝向」的差：锁主体时两者不同。</summary>
        static Quaternion ViewRebase(CameraTrajectory traj, UnityEngine.Camera film, float playhead)
        {
            if (traj == null || traj.Count == 0 || film == null) return Quaternion.identity;
            return film.transform.rotation * Quaternion.Inverse(traj.Evaluate(playhead).rotation);
        }

        /// <summary>把整条轨迹的朝向对齐到眼前这一帧（只改朝向，不动位置与视场），走导演链可撤销。</summary>
        bool RebaseToView(string id, UnityEngine.Camera film)
        {
            var traj = rig.CaptureTrajectory(id);
            if (traj == null || traj.Count == 0) return false;
            Quaternion rebase = ViewRebase(traj, film, rig.Playhead);
            if (Quaternion.Angle(rebase, Quaternion.identity) < 0.05f) return false;
            for (int i = 0; i < traj.points.Count; i++)
            {
                var p = traj.points[i];
                p.rotation = rebase * p.rotation;
                traj.points[i] = p;
            }
            return ApplyDirectorTrajectory(id, traj, true);
        }
    }
}
