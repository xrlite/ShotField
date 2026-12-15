// 设备端灯光兜底：把聚光灯改成点光源。
//
// PICO SpatialAdapter 6.3.0 的后端缺 UpdateSpotLightComponent 入口，场景里只要有一盏聚光灯，
// 每帧同步都会抛 EntryPointNotFoundException（2026-12-15 模拟器实测：两盏灯把日志缓冲刷到 2–3 秒一轮，
// 业务日志全被冲掉，SyncXROrigin 也每帧被跳过）。SDK 侧按 Light.type 实时判定后端类型，
// 所以运行期改类型立即生效；点光源与方向光本来就能正常同步。
// 边界：只改灯的 type 与阴影，不改颜色 / 强度 / 位置；桌面端完全不碰。

using UnityEngine;

namespace ShotField.SP01
{
    internal static class Sp01DeviceLights
    {
        static float s_Next;
        static int s_Converted;
        static bool s_Logged;

        public static void Sweep()
        {
            if (!Application.isMobilePlatform || Time.unscaledTime < s_Next) return;
            s_Next = Time.unscaledTime + 1f;
            var all = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                var l = all[i];
                if (l == null || l.type != LightType.Spot) continue;
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                s_Converted++;
            }
            if (s_Converted > 0 && !s_Logged)
            {
                s_Logged = true;
                Debug.Log("[SP01LIGHT] spot->point converted=" + s_Converted + "（后端缺 UpdateSpotLightComponent）");
            }
        }
    }
}
