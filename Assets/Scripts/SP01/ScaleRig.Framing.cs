// ScaleRig 的取景分支：沙盘俯瞰 ⇄ 1:1 片场。
//
// 1:1 机位有两条路：
//   ① 主演在场（最常见）：站在主演「背离店面中心」的那一侧 1.5 m、地面往上 1.55 m 的眼高，看向主演胸腰。
//      为什么不按「两配角中点」当锚：1:1 里配角同样被舞台放大，实测被拉到距主演 6.7 m，
//      机位被推到了店背后，整屏是店面外墙（2026-12-12 17:26 实测 cam 距主演 8.32 m、均值亮度 24/255）。
//   ② 主演不在场：按店面激活渲染器的包围盒摆在街面外（oneToOneStandoff），看向店面中心。
//
// 边界：只读包围盒与演员位姿、只写主相机，不改项目状态。

using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class ScaleRig
    {
        [Header("1:1 站位（相对店面包围盒，正数=往街面外退）")]
        public float oneToOneStandoff = 0.55f;
        public float oneToOneEyeHeight = 1.55f;
        public float oneToOneAimHeight = 0.85f;

        [Header("1:1 主演机位（离主演的水平距离 / 瞄点高度）")]
        public float oneToOneLeadStandoff = 1.5f;
        public float oneToOneLeadAimHeight = 0.36f;

        /// <summary>店面低于这个高度就说明比例还没到人能用，机位不按包围盒推。</summary>
        const float k_MinStoreHeightForEyePose = 2.4f;

        void ApplyCamera(float k)
        {
            var onePos = oneToOneCameraPosition;
            var oneLook = oneToOneLookAt;

            var lead = Sp01EntityRegistry.FindLeadActor();
            var lagoon = V5.V5AtollJellyCase.Instance;
            if (lagoon != null) lagoon.BridgeView(out onePos, out oneLook);
            else if (lead != null) TryLeadPose(lead, out onePos, out oneLook);
            else if (TryStoreFrontPose(out var storePos, out var storeLook))
            {
                onePos = storePos;
                oneLook = storeLook;
            }

            var home = Sp01Projects.Atoll && stage ? stage.position + new Vector3(-.22f, 1.12f, -1.48f) : sandboxCameraPosition;
            var pos = Vector3.Lerp(home, onePos, k);
            var sandboxRot = Sp01Projects.Atoll && stage
                ? Quaternion.LookRotation(stage.position + Vector3.up * .07f - home) : Quaternion.Euler(sandboxCameraEuler);
            var toLook = oneLook - onePos;
            var oneRot = toLook.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toLook, Vector3.up) : sandboxRot;
            targetCamera.transform.SetPositionAndRotation(pos, Quaternion.Slerp(sandboxRot, oneRot, k));
        }

        /// <summary>主演在场时的机位：绕着主演找一个「站得下、看得见」的位置，看向主演胸腰。</summary>
        void TryLeadPose(Transform lead, out Vector3 pos, out Vector3 look)
        {
            pos = oneToOneCameraPosition;
            look = oneToOneLookAt;
            if (lead == null) return;

            float floorY = lead.position.y;
            var env = (stage != null ? stage : transform).Find("EnvStore");
            if (env != null && TryActiveBounds(env, out var eb)) floorY = eb.min.y;

            // 眼高跟着演员走，不写死 1.55 m：本场景演员只有 0.73 m 高、店内净高 1.25 m，
            // 按真人眼高站进去会直接站到吊顶里（实测整屏 18/255 全黑，最近面 Ceiling 0.26 m）。
            // 用演员自身高度当人体尺度，导演才和演员同一世界里。
            float bodyH = 0.73f;
            if (TryActiveBounds(lead, out var lb)) bodyH = Mathf.Max(0.2f, lb.size.y);
            float eyeY = floorY + bodyH * 0.92f;
            float aimY = floorY + bodyH * 0.55f;

            var aim = new Vector3(lead.position.x, aimY, lead.position.z);
            pos = lead.position + Vector3.back * oneToOneLeadStandoff;
            pos.y = eyeY;
            look = aim;

            // 只按「店面中心 → 主演」定一侧不够：1:1 下店面是 6.5×7.2 m 的大盒子，
            // 那一侧可能是墙/天花板（实测 cam 落在离 Ceiling 0.26 m 的角落里，整屏 18/255）。
            // 所以绕主演扫 8 个方向，取第一个「人不嵌进墙、视线首撞就是演员自己」的站位。
            float bestClear = -1f;
            var bestPos = pos;
            for (int i = 0; i < 8; i++)
            {
                var dir = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                var p = lead.position + dir * oneToOneLeadStandoff;
                p.y = eyeY;
                if (Physics.CheckSphere(p, 0.18f, ~0, QueryTriggerInteraction.Ignore)) continue;
                float clear = Vector3.Distance(p, aim);
                if (Physics.Linecast(p, aim, out var hit, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.collider.transform.IsChildOf(lead)) { clear = 0.01f; }
                }
                // 界面区（机位前方 0.6 m、略低于视线）被道具占住的站位排到最后：
                // 1:1 的开拍键与退出口就摆在那里，道具贴在镜头前会把界面射线整个挡掉
                // （2026-12-15 模拟器实测：点「回沙盘」先命中店内道具 TabletopProxy_…StripedTowel）。
                if (UiZoneBlocked(p, (aim - p).normalized)) clear = Mathf.Min(clear, 0.02f);
                if (clear > bestClear) { bestClear = clear; bestPos = p; }
                if (clear > 1.4f) break;
            }
            pos = bestPos;
        }

        /// <summary>界面区是否被场景道具占住（界面自己的热区垫片不算）。</summary>
        static bool UiZoneBlocked(Vector3 eye, Vector3 forward)
        {
            var center = eye + forward * 0.6f + Vector3.down * 0.15f;
            var hits = Physics.OverlapSphere(center, 0.2f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
                if (!IsUiCollider(hits[i].transform)) return true;
            return false;
        }

        static bool IsUiCollider(Transform t)
        {
            for (int i = 0; i < 6 && t != null; i++, t = t.parent)
            {
                var n = t.name;
                if (n.StartsWith("Hit_") || n == "Sp01ToolRail" || n == "Sp01StatusLinePlate" || n == "OnSite_Return") return true;
            }
            return false;
        }

        /// <summary>按 EnvStore 激活渲染器的包围盒算「站在街面看店」的机位。算不出就返回 false。</summary>
        bool TryStoreFrontPose(out Vector3 pos, out Vector3 look)
        {
            pos = oneToOneCameraPosition;
            look = oneToOneLookAt;
            var env = (stage != null ? stage : transform).Find("EnvStore");
            if (env == null || !TryActiveBounds(env, out var b)) return false;
            // 店面还没做到真人尺度就别硬凑：退回作者位姿，至少不会把导演糊进外墙。
            if (b.size.y < k_MinStoreHeightForEyePose) return false;
            pos = new Vector3(b.center.x, b.min.y + oneToOneEyeHeight, b.min.z - Mathf.Abs(oneToOneStandoff));
            look = new Vector3(b.center.x, b.min.y + oneToOneAimHeight, b.center.z);
            return true;
        }

        /// <summary>激活渲染器的合并包围盒；一个都没有就返回 false。</summary>
        static bool TryActiveBounds(Transform root, out Bounds b)
        {
            b = new Bounds(root.position, Vector3.zero);
            var rs = root.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            return has && b.size.sqrMagnitude > 0.01f;
        }
    }
}
