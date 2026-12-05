using UnityEngine;
using UnityEngine.AI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 沙盘 NPC 自由演控制器：开启后，非当前手动选中的演员会在 NavMesh 安全区内自主漫步、
    /// 转向与短暂停留，配合 ActorLocomotionAnimator 播自然步态，让沙盘像游戏一样有生气。
    /// </summary>
    public sealed class ActorNpcRoamController : MonoBehaviour
    {
        public bool freeRoamEnabled = true;
        public float minWaitSeconds = 2.5f;
        public float maxWaitSeconds = 5.5f;
        public float roamRadius = 2.2f;
        /// <summary>与其它演员的最小水平间距。两具 radius=0.30 的代理靠得比这更近会互相挤占、
        /// 走到一起后谁也走不开，观感就是"两个人撞在一块卡住"。</summary>
        public float minActorSeparation = 0.90f;

        private const float ViewerClearance = 0.90f;
        private NavMeshPath _roamPath;
        private float _nextTick;
        private TabletopDirector _tabletop;
        private ActorPossessionController _possession;

        private void Awake()
        {
            // NavMeshPath 不能在 MonoBehaviour 构造/字段初始化阶段 new（Unity 会抛 InitializeNavMeshPath 异常），
            // 放在 Awake 也偶发被判成构造上下文，改为首次使用时惰性创建。
            _tabletop = FindAnyObjectByType<TabletopDirector>();
            _possession = FindAnyObjectByType<ActorPossessionController>();
            _nextTick = Time.time + 1.5f;
        }

        public bool ToggleFreeRoam()
        {
            freeRoamEnabled = !freeRoamEnabled;
            Debug.Log($"[NpcRoam] freeRoamEnabled={freeRoamEnabled}");
            return freeRoamEnabled;
        }

        private void Update()
        {
            if (!freeRoamEnabled || Time.time < _nextTick) return;
            if (_roamPath == null) _roamPath = new NavMeshPath();
            _nextTick = Time.time + Random.Range(minWaitSeconds, maxWaitSeconds);

            var all = ActorSelection.All;
            if (all == null || all.Count == 0) return;

            var selected = ActorSelection.Current;
            var possessed = _possession != null && _possession.IsPossessing ? _possession.possessedActor : null;

            for (int i = 0; i < all.Count; i++)
            {
                var nav = all[i];
                if (nav == null || !nav.isActiveAndEnabled || !nav.gameObject.activeInHierarchy) continue;
                if (ReferenceEquals(nav, selected) || nav.gameObject == possessed) continue;
                if (nav.IsMoving || nav.agent == null || !nav.agent.isOnNavMesh) continue;

                // 最多试 6 个候选：跳过落到别人身上、或站不稳（网格缺口/贴障碍）的落点。
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    Vector3 offset = new Vector3(Random.Range(-roamRadius, roamRadius), 0f, Random.Range(-roamRadius, roamRadius));
                    Vector3 candidate = nav.transform.position + offset;
                    if (!NavMesh.SamplePosition(candidate, out var hit, 1.5f, NavMesh.AllAreas)) continue;
                    if (!nav.CanStandAt(hit.position, 0.10f, out _)) continue;
                    if (Crowded(all, nav, hit.position) || CrossesViewer(nav, hit.position) ||
                        CrossesActor(nav, all, hit.position)) continue;
                    nav.MoveTo(hit.position, false);
                    break;
                }
            }
        }

        private bool CrossesViewer(ActorNavigator nav, Vector3 target)
        {
            if (_tabletop == null || _tabletop.currentMode != TabletopDirector.ScaleMode.Immersive1to1)
                return false;
            var camera = Camera.main;
            if (camera == null) return false;
            var viewer = Flat(camera.transform.position);
            var start = Flat(nav.transform.position);
            float startDistance = Vector3.Distance(start, viewer);
            var end = Flat(target);
            if ((end - viewer).sqrMagnitude < ViewerClearance * ViewerClearance) return true;
            if (!nav.agent.CalculatePath(target, _roamPath) || _roamPath.status != NavMeshPathStatus.PathComplete)
                return true;
            // If the viewer walked close to an actor, still allow the actor to move away.
            float clearance = Mathf.Min(ViewerClearance, Mathf.Max(0f, startDistance - .025f));
            foreach (var corner in _roamPath.corners)
            {
                end = Flat(corner);
                var segment = end - start;
                float distance = segment.sqrMagnitude;
                if (distance > .0001f)
                {
                    float t = Mathf.Clamp01(Vector3.Dot(viewer - start, segment) / distance);
                    if ((start + segment * t - viewer).sqrMagnitude < clearance * clearance) return true;
                }
                start = end;
            }
            return false;
        }

        /// <summary>落点够远还不够：去落点的路若从别的演员身边擦过去，观感仍是"两个人撞在一块"。
        /// 已经贴得很近时放行，让它走得出困境。</summary>
        private bool CrossesActor(ActorNavigator nav, System.Collections.Generic.IReadOnlyList<ActorNavigator> all, Vector3 target)
        {
            if (nav.agent == null || !nav.agent.CalculatePath(target, _roamPath) ||
                _roamPath.status != NavMeshPathStatus.PathComplete) return false;
            for (int i = 0; i < all.Count; i++)
            {
                var other = all[i];
                if (other == null || other == nav || !other.gameObject.activeInHierarchy) continue;
                var start = Flat(nav.transform.position);
                var otherFlat = Flat(other.transform.position);
                if ((start - otherFlat).sqrMagnitude < minActorSeparation * minActorSeparation) continue;
                foreach (var corner in _roamPath.corners)
                {
                    var end = Flat(corner);
                    var segment = end - start;
                    float length = segment.sqrMagnitude;
                    float t = length > .0001f ? Mathf.Clamp01(Vector3.Dot(otherFlat - start, segment) / length) : 0f;
                    if ((start + segment * t - otherFlat).sqrMagnitude < minActorSeparation * minActorSeparation) return true;
                    start = end;
                }
            }
            return false;
        }

        private static Vector3 Flat(Vector3 point) => new Vector3(point.x, 0f, point.z);

        private bool Crowded(System.Collections.Generic.IReadOnlyList<ActorNavigator> all, ActorNavigator self, Vector3 target)
        {
            for (int i = 0; i < all.Count; i++)
            {
                var other = all[i];
                if (other == null || other == self || !other.gameObject.activeInHierarchy) continue;
                var d = other.transform.position - target;
                d.y = 0f;
                if (d.sqrMagnitude < minActorSeparation * minActorSeparation) return true;
            }
            return false;
        }
    }
}
