// SP01 唯一会话状态：镜头 / 机位 / 播放头 / 上一布局。
// 为什么单独成一个静态门面：施工令 §06 要求「三种布局共享同一份项目、选中镜头、播放位置和业务状态」。
// 之前监视器文本写死在 FillMonitor 里、审片条自持 Time 并在进入审片时 Reset，切布局就丢进度；
// 现在所有层都只读这一份，切布局只换摆位与可见性，不动数据。

using UnityEngine;

namespace ShotField.SP01
{
    internal static class Sp01Session
    {
        public static string Shot = "SC01 · 镜头 01 / 01";
        public static string Cam = "机位 A · FOV 52.0°";
        public static float Duration = 3f;
        public static float Playhead;
        public static bool Playing;

        /// <summary>回看中：播放头推进的是「拍下来的这一条」，由 Sp01TakeDirector 驱动画面。</summary>
        public static bool Replaying;
        static int s_ResumeFrame = -1;
        static double s_LastPlaybackTick;

        /// <summary>当前布局与进入审片前的那一个布局（退出审片据此还原）。</summary>
        public static Sp01WorkspaceHost.Mode Layout = Sp01WorkspaceHost.Mode.Scene;
        public static Sp01WorkspaceHost.Mode PrevLayout = Sp01WorkspaceHost.Mode.Scene;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Shot = "SC01 · 镜头 01 / 01";
            Cam = "机位 A · FOV 52.0°";
            Duration = 3f;
            Playhead = 0f;
            Playing = false;
            Replaying = false;
            s_ResumeFrame = -1;
            s_LastPlaybackTick = 0;
            Layout = Sp01WorkspaceHost.Mode.Scene;
            PrevLayout = Sp01WorkspaceHost.Mode.Scene;
        }

        public static void Play()
        {
            if (Playhead >= Duration - 0.01f) Playhead = 0f;
            s_ResumeFrame = Time.frameCount;
            s_LastPlaybackTick = Time.realtimeSinceStartupAsDouble;
            Playing = true;
        }

        public static void Tick(float dt)
        {
            // A tap may precede the workspace Update. Don't skip the first pose or charge the previous frame.
            if (!Playing || (Replaying && s_ResumeFrame == Time.frameCount)) return;
            // Frame delta may include a long wait before the tap. Charge only time since Play/resume.
            if (Replaying)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                dt = dt > 0f ? Mathf.Max(0f, (float)(now - s_LastPlaybackTick)) * Time.timeScale : 0f;
                s_LastPlaybackTick = now;
            }
            Playhead += dt;
            if (Playhead >= Duration) { Playhead = Duration; Playing = false; }
        }

        public static void Seek(float delta)
        {
            Playhead = Mathf.Repeat(Playhead + delta, Duration);
        }

        public static void SyncFromRig(Sp01ShotRig rig)
        {
            if (rig == null) return;
            // 回看时长度归「这一条」所有：按 rig.bDuration 盖回去会把长镜头截在 3s 就停住。
            // 0.2.4：非回看时也以当前机位轨迹的真实时长为准（A 机实拍后 bDuration 仍是默认 3s，
            // 会导致剪辑台/回看把 59s 的实拍只显示 3s；B 机轨迹与 bDuration 同步）。
            if (!Replaying)
            {
                var traj = rig.TrajectoryOf(rig.ActiveCamera);
                float trajDur = traj != null ? traj.totalDuration : 0f;
                Duration = Mathf.Max(1f, trajDur > 0.05f ? trajDur : rig.bDuration);
            }
            float fov = rig.filmCamera != null ? rig.filmCamera.fieldOfView : 52f;
            Cam = $"机位 {rig.ActiveCamera} · FOV {fov:F1}°";
        }

        public static string Timecode()
        {
            return $"{Playhead:F1}s";
        }

        public static string StateLine()
        {
            // 回看与录制是两件事：回看时写着「录制中」会让人以为机器还在拍。
            // 停在半路（点进度轨定位）要写「暂停」：原来一律写「回看完毕」，定位到 0.2s 也显示完毕。
            string badge = Replaying
                ? (Playing ? "▶ 回看中" : (Playhead >= Duration - 0.01f ? "■ 回看完毕" : "回看暂停"))
                : (Playing ? "● 播放中" : "○ 待录制");
            return badge + "     " + Timecode();
        }

        /// <summary>进入审片前调用：记住来时的布局，退出时原路返回。</summary>
        public static void RememberLayout()
        {
            if (Layout != Sp01WorkspaceHost.Mode.Review) PrevLayout = Layout;
        }
    }
}
