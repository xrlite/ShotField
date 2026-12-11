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

        /// <summary>当前布局与进入审片前的那一个布局（退出审片据此还原）。</summary>
        public static Sp01WorkspaceHost.Mode Layout = Sp01WorkspaceHost.Mode.Scene;
        public static Sp01WorkspaceHost.Mode PrevLayout = Sp01WorkspaceHost.Mode.Scene;

        public static void Tick(float dt)
        {
            if (!Playing) return;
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
            float d = Mathf.Max(1f, rig.bDuration);
            Duration = d;
            float fov = rig.filmCamera != null ? rig.filmCamera.fieldOfView : 52f;
            Cam = $"机位 {rig.ActiveCamera} · FOV {fov:F1}°";
        }

        public static string Timecode()
        {
            return $"{Playhead:F1}s";
        }

        public static string StateLine()
        {
            return (Playing ? "● 录制中" : "○ 待录制") + "     " + Timecode();
        }

        /// <summary>进入审片前调用：记住来时的布局，退出时原路返回。</summary>
        public static void RememberLayout()
        {
            if (Layout != Sp01WorkspaceHost.Mode.Review) PrevLayout = Layout;
        }
    }
}
