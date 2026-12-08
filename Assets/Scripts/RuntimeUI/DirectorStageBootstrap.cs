using Unity.XR.CoreUtils;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 保留场景设置的 XR 出生位，启动时只纠正明显越界的水平位置，
    /// 并为晚于场景加载创建的工作台补接时间轴引用。
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class DirectorStageBootstrap : MonoBehaviour
    {
        private const string RigName = "XR_Origin";
        private static readonly Vector2 DefaultFloorPosition = new Vector2(0f, -0.90f);

        private TabletopDirector _tabletop;
        private Transform _rig;
        private bool _spawnChecked;
        private bool _originChecked;
        private float _wireDelay = 3f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            if (Object.FindAnyObjectByType<DirectorStageBootstrap>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("[DirectorStageBootstrap]");
            go.AddComponent<DirectorStageBootstrap>();
        }

        private void Update()
        {
            if (_rig == null) _rig = ResolveRig();
            if (!_originChecked) EnsureFloorTrackingOrigin();
            if (_tabletop == null) _tabletop = Object.FindAnyObjectByType<TabletopDirector>();
            if (_tabletop == null) return;

            if (!_spawnChecked) RecoverOutOfBoundsSpawn();

            // 视频对比播放器/工作台控件晚于 Awake 创建，3 秒后补一次时间轴接线。
            if (_wireDelay > 0f)
            {
                _wireDelay -= Time.deltaTime;
                if (_wireDelay <= 0f)
                {
                    var timeline = Object.FindAnyObjectByType<DirectorTimeline>(FindObjectsInactive.Include);
                    if (timeline != null) timeline.AutoWireReferences();
                    Debug.Log("[DirectorStage] 延迟补线 DirectorTimeline 完成");
                }
            }

        }

        private static Transform ResolveRig()
        {
            var go = GameObject.Find(RigName);
            return go != null ? go.transform : null;
        }

        private void EnsureFloorTrackingOrigin()
        {
            var origin = _rig != null ? _rig.GetComponent<XROrigin>() : null;
            if (origin == null) origin = Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin == null) return;
            _originChecked = true;
            if (origin.RequestedTrackingOriginMode == XROrigin.TrackingOriginMode.NotSpecified)
            {
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                Debug.Log("[DirectorStage] Enforced XROrigin.RequestedTrackingOriginMode = Floor");
            }
        }

        private void RecoverOutOfBoundsSpawn()
        {
            if (_rig == null) return;
            _spawnChecked = true;
            var position = _rig.position;
            if (new Vector2(position.x, position.z).sqrMagnitude <= 400f) return;

            // Rig 的 Y 是地面基准，头显和 CameraOffset 负责提供视高。
            _rig.position = new Vector3(DefaultFloorPosition.x, position.y, DefaultFloorPosition.y);
            Debug.Log($"[DirectorStage] 已恢复越界的出生位置 -> {_rig.position}");
        }
    }
}
