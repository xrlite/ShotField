// 镜头交接文本：从「实际机位 + 实际动作 + 实际约束」生成一段可交给下游的中文说明。
//
// 不是模板填字：所有数字都从 Sp01ShotRig 的轨迹、Sp01Performance 的走位参数、
// 以及落盘护照的 revision / 采样数里现取。改一次机位，这段文字跟着变，能当交付凭据核对。
//
// 刻意不生成画面描述（"低机位、暖光、压迫感"这类）：那些没有数据支撑，写了就是编。
// 只写引擎里能被复核的事实，以及一条「这条镜头是怎么被导演改过的」修订线索。

using System.Text;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public static class Sp01HandoffText
    {
        public static string Build(Sp01ShotRig rig, Sp01Performance perf, ShotPassportDto a, ShotPassportDto b)
        {
            if (rig == null) return "[交接] 缺 Sp01ShotRig，无法生成。";
            var sb = new StringBuilder();
            sb.AppendLine("# 镜头交接 · SC01 · A/B 同一段表演");
            sb.AppendLine();

            sb.AppendLine("## 一、表演来源");
            if (perf != null)
            {
                sb.Append("主演 `").Append(perf.lead != null ? perf.lead.name : "Cast_Red_Protagonist").Append("`，");
                sb.Append("从本地 ").Append(perf.leadFrom.ToString("F3")).Append(" 走到 ").Append(perf.leadTo.ToString("F3")).Append("，");
                sb.Append("时长 ").Append(perf.duration.ToString("F1")).Append(" 秒。").AppendLine();
                sb.AppendLine("姿态来源：**归一化进度 → 位置/朝向的纯函数 + 三关键帧**（起点 / 中点 / 终点）。不是动作捕捉，也不是 Animator 采样。");
                sb.AppendLine("同一进度在任何帧率下得到同一姿态，因此 A/B 两机拍的是同一段表演，可确定性重播。");
            }
            else sb.AppendLine("缺 Sp01Performance，表演参数未取到。");
            sb.AppendLine();

            sb.AppendLine("## 二、两条镜头");
            AppendShot(sb, "A", a, rig.aEye, rig.aLookAt, rig.aFov, rig.aFov, 0f, false, rig);
            AppendShot(sb, "B", b, rig.bFrom, rig.bTo, rig.bFovFrom, rig.bFovTo, rig.bDuration, true, rig);
            sb.AppendLine();

            sb.AppendLine("## 三、共用与差异");
            sb.AppendLine("- 共用：同一 `SP01_MVP` 场景、同一段表演、同一套轨迹求值器（位置/朝向分开求值）。");
            // 差异必须从两条已落盘的轨迹现算：这里原先写死「A 推近 0.92 m、FOV 50°→38°；B 从街面推到橱窗前」，
            // 那是旧便利店的数字，换成车站项目后与实际轨迹对不上（2026-12-14 实测）。
            sb.Append("- 差异：").Append(DescribeMove("A", a)).Append("；").Append(DescribeMove("B", b)).AppendLine("。");
            sb.Append("- 物理上只有一台影视相机，A/B 是两套机位数据，切换机位不新增 RenderTexture。");
            sb.AppendLine();

            sb.AppendLine();
            sb.AppendLine("## 四、约束");
            sb.Append("- 尺度基准 ").Append(Sp01ShotRig.BaseScale.ToString("F2")).Append("：机位写入 Stage 本地空间，沙盘与 1:1 取景等比一致。").AppendLine();
            sb.AppendLine("- 设备端动态纹理通道不可用（6.3.0 原生崩溃）；监视器卡改为按 10 fps 直接抓拍摄机单帧，拖播放头或切 A/B 即换帧，画面随播放头走。");
            sb.AppendLine("- 表演结束必须 `Restore()`，否则演员布局被表演污染。");

            var ca = a != null ? a.revision : 0;
            var cb = b != null ? b.revision : 0;
            sb.AppendLine();
            sb.AppendLine("## 五、修订线索");
            sb.Append("- A ").Append(ShotIdOf(a, Sp01ShotRig.ShotIdA)).Append(" 当前 rev").Append(ca).Append("；");
            sb.Append("B ").Append(ShotIdOf(b, Sp01ShotRig.ShotIdB)).Append(" 当前 rev").Append(cb).AppendLine("。");
            if (cb > 1)
                sb.Append("B 当前为 rev").Append(cb).Append("，早期版本仍在同目录可回溯（自 rev001 起）。").AppendLine();
            return sb.ToString();
        }

        /// <summary>从已落盘轨迹现算一条镜头的时长、起止位移与视场范围；没有轨迹就直说没有。</summary>
        static string DescribeMove(string tag, ShotPassportDto d)
        {
            var s = d != null && d.cameraTrajectory != null ? d.cameraTrajectory.samples : null;
            if (s == null || s.Count == 0) return tag + " 无轨迹数据";
            var first = s[0];
            var last = s[s.Count - 1];
            float dist = Vector3.Distance(new Vector3(first.px, first.py, first.pz), new Vector3(last.px, last.py, last.pz));
            float fovMin = first.fov, fovMax = first.fov;
            for (int i = 1; i < s.Count; i++)
            {
                fovMin = Mathf.Min(fovMin, s[i].fov);
                fovMax = Mathf.Max(fovMax, s[i].fov);
            }
            string fov = Mathf.Abs(fovMax - fovMin) > 0.1f
                ? "FOV " + fovMin.ToString("F0") + "°→" + fovMax.ToString("F0") + "°"
                : "FOV " + fovMin.ToString("F0") + "° 恒定";
            return tag + " 时长 " + d.cameraTrajectory.duration.ToString("F1") + "s、起止位移 " + dist.ToString("F2") + " m、" + fov;
        }

        static string ShotIdOf(ShotPassportDto d, string fallback) =>
            d != null && !string.IsNullOrEmpty(d.shot_id) ? d.shot_id : fallback;

        static void AppendShot(StringBuilder sb, string tag, ShotPassportDto d,
            Vector3 from, Vector3 to, float fovFrom, float fovTo, float dur, bool lockTarget, Sp01ShotRig rig)
        {
            int samples = d != null && d.cameraTrajectory != null ? d.cameraTrajectory.samples.Count : 0;
            int frames = d != null && d.actorTake != null ? d.actorTake.keyframes.Count : 0;
            // 已落盘的轨迹优先：机位、视场与时长必须来自这一条实拍，
            // 否则 A 报的是 rig 的默认摆位（2026-12-14 实测：A 是静止条，文字却写了起止两个机位）。
            if (samples > 0)
            {
                var s = d.cameraTrajectory.samples;
                var first = s[0];
                var last = s[s.Count - 1];
                from = new Vector3(first.px, first.py, first.pz);
                to = new Vector3(last.px, last.py, last.pz);
                fovFrom = first.fov;
                fovTo = last.fov;
                dur = d.cameraTrajectory.duration;
            }
            sb.Append("**").Append(tag).Append(" 机 · ").Append(ShotIdOf(d, tag == "B" ? Sp01ShotRig.ShotIdB : Sp01ShotRig.ShotIdA))
              .Append(" · rev").Append(d != null ? d.revision : 0).AppendLine("**");
            sb.Append("- 机位：").Append(from.ToString("F2")).Append(" → ").Append(to.ToString("F2"));
            if (dur > 0f) sb.Append("，").Append(dur.ToString("F1")).Append(" 秒");
            sb.AppendLine();
            sb.Append("- 视场：").Append(fovFrom.ToString("F0"));
            if (Mathf.Abs(fovTo - fovFrom) > 0.1f) sb.Append("° → ").Append(fovTo.ToString("F0")).Append("°");
            else sb.Append("° 恒定");
            sb.AppendLine();
            sb.Append("- 朝向：").AppendLine(lockTarget && rig.lookTarget != null
                ? "全程锁 `" + rig.lookTarget.name + "`（改注意力就改这一处）"
                : "轨迹朝向（定机位看向桌心）");
            sb.Append("- 采样 ").Append(samples).Append(" 点，表演关键帧 ").Append(frames).AppendLine(" 帧。");
        }

        /// <summary>写盘；目录不存在时由调用方保证。返回实际路径。</summary>
        public static string Save(string text, string folder)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(folder)) return null;
            try
            {
                if (!System.IO.Directory.Exists(folder)) System.IO.Directory.CreateDirectory(folder);
                string path = System.IO.Path.Combine(folder, "SC01_AB_handoff.md");
                System.IO.File.WriteAllText(path, text, System.Text.Encoding.UTF8);
                return path;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[SP01RIG] 交接文本写盘失败：" + e.Message);
                return null;
            }
        }
    }
}
