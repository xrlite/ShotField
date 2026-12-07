using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 道具摆位的唯一写入口（1:1 与沙盘共用）。1:1 实例是权威位姿，沙盘代理只是镜像。
    /// 任何移动都经这里：写权威坐标 → 写入 UnifiedProjectState → 推进场景修订 → 刷新沙盘镜像。
    /// </summary>
    public static class PropPlacement
    {
        public static string EntityIdOf(GameObject prop)
        {
            var marker = prop.GetComponent<SemanticMarker>();
            var id = marker != null ? marker.markerId : "";
            return "prop:" + (string.IsNullOrWhiteSpace(id) ? prop.name : id);
        }

        /// <summary>按 1:1 世界坐标摆位。返回 false 只在实例已销毁时发生。</summary>
        public static bool Move(GameObject prop, Vector3 position, Quaternion rotation, string reason = "prop-edit")
        {
            if (prop == null) return false;
            prop.transform.SetPositionAndRotation(position, rotation);
            var body = prop.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            var state = UnifiedProjectState.Current;
            state.UpsertEntity(EntityIdOf(prop), "prop", position, rotation, prop.transform.localScale);
            state.BumpSceneRevision(null, reason);
            var mirror = prop.GetComponent<PropDualScale>();
            if (mirror != null) mirror.RefreshMirror();
            return true;
        }

        /// <summary>只登记现状，不推进修订号。用于打开项目、恢复已保存道具：读盘不是用户改动，
        /// 若在此推进修订，下一次保存会把全部镜头误标为过期。</summary>
        public static void Register(GameObject prop)
        {
            if (prop == null) return;
            UnifiedProjectState.Current.UpsertEntity(EntityIdOf(prop), "prop",
                prop.transform.position, prop.transform.rotation, prop.transform.localScale);
        }

        /// <summary>从沙盘发起：把沙盘坐标换算成 1:1 坐标后，走与 1:1 抓放完全相同的 Move。</summary>
        public static bool MoveFromTabletop(Transform proxy, Vector3 tabletopPosition, Quaternion tabletopRotation,
            string reason = "prop-edit-tabletop")
        {
            var grab = proxy != null ? proxy.GetComponent<TabletopPropGrab>() : null;
            var director = UnityEngine.Object.FindAnyObjectByType<TabletopDirector>();
            if (grab == null || grab.Authority == null || director == null) return false;
            return Move(grab.Authority.gameObject, director.TabletopToWorld(tabletopPosition),
                director.TabletopToWorldRot(tabletopRotation), reason);
        }
    }
}
