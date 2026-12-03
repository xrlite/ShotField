using UnityEngine;
using UnityEngine.AI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 落点校验与显式摆位（M1 编辑链）。与既有 MoveTo 的 2m 兜底半径无关：
    /// 这里是面板拖拽/恢复时的显式导航区域判据，半径由调用方传入（≤0.6m）。
    /// </summary>
    public partial class ActorNavigator
    {
        public bool TryPlanWalk(Vector3 destination, NavMeshPath path)
        {
            const float horizontalTolerance = 0.08f;
            if (agent == null || !CanStandAt(destination, horizontalTolerance, out var end) ||
                Mathf.Abs(end.y - destination.y) > 0.22f) return false;
            if (agent.isActiveAndEnabled && agent.isOnNavMesh)
                return agent.CalculatePath(end, path) && path.status == NavMeshPathStatus.PathComplete;

            var filter = BuildFilter();
            return NavMesh.SamplePosition(transform.position, out var start, 1.2f, filter) &&
                Vector2.Distance(new Vector2(start.position.x, start.position.z),
                    new Vector2(transform.position.x, transform.position.z)) <= horizontalTolerance &&
                NavMesh.CalculatePath(start.position, end, filter, path) &&
                path.status == NavMeshPathStatus.PathComplete;
        }

        public bool WalkPlannedPath(NavMeshPath path, bool run)
        {
            // BUG-01：TryPlanWalk 在 agent 离网时也能算出合法路径并画绿落点，
            // 旧实现在这里因 !isOnNavMesh 静默 return false，才出现"绿点出现人不动"。
            // 先原地吸附回网格，再照常 SetPath 走完整条路径——不是把人直接搬到终点。
            if (agent == null || !agent.isActiveAndEnabled || !EnsureOnNavMesh() ||
                path.status != NavMeshPathStatus.PathComplete || path.corners.Length == 0 ||
                !agent.SetPath(path)) return false;
            _isRunning = run;
            _isMoving = true;
            agent.speed = run ? runSpeed : walkSpeed;
            _path = path;
            RefreshPathLine();
            OnDestinationSet?.Invoke(path.corners[path.corners.Length - 1]);
            return true;
        }

        /// <summary>只采样不改状态：落点能否站得住。snapped 为采样吸附点。</summary>
        public bool CanStandAt(Vector3 worldPos, float sampleRadius, out Vector3 snapped)
        {
            snapped = worldPos;
            if (agent == null) return false;
            var filter = BuildFilter();
            // 采样半径要覆盖演员枢轴（约 0.8m 高）到导航网格面的垂直落差；水平贴近度仍由网格面本身判定。
            float probeRadius = Mathf.Max(sampleRadius, 1.2f);
            if (!NavMesh.SamplePosition(worldPos, out var hit, probeRadius, filter)) return false;
            // 探针半径只该吃掉垂直落差：松开在水平方向的实际偏差必须仍受调用方半径约束，
            // 否则 1.2m 的探针会把 0.9m 外的网格点也判成"站得住"。
            var flat = new Vector2(hit.position.x - worldPos.x, hit.position.z - worldPos.z).magnitude;
            if (flat > Mathf.Max(0.01f, sampleRadius)) return false;
            if (OverlapsFurniture(hit.position, Mathf.Max(agent.radius, 0.3f) + 0.05f)) return false;
            snapped = hit.position;
            return true;
        }

        /// <summary>落点是否陷进带 NavMeshObstacle 的家具（跳过演员自身）。</summary>
        private static bool OverlapsFurniture(Vector3 pos, float radius)
        {
            var hits = Physics.OverlapSphere(pos, radius, ~0, QueryTriggerInteraction.Ignore);
            foreach (var col in hits)
            {
                if (col.GetComponentInParent<ActorNavigator>() != null) continue;
                if (col.GetComponentInParent<NavMeshObstacle>() != null) return true;
            }
            return false;
        }

        /// <summary>
        /// 校验通过后 Warp 到吸附点并 Stop()；采样失败或 Warp 失败返回 false 且不改状态。
        /// </summary>
        public bool TryPlace(Vector3 worldPos, float sampleRadius, out Vector3 snapped)
        {
            snapped = worldPos;
            if (agent == null || !isActiveAndEnabled) return false;
            if (!CanStandAt(worldPos, sampleRadius, out snapped)) return false;
            if (!EnsureOnNavMesh() || !agent.Warp(snapped)) return false;
            Stop();
            return true;
        }

        /// <summary>
        /// 恢复态兜底：agent 离网时在原地附近吸附回导航网格（不是搬去目标点），
        /// 让后续的 SetPath 仍沿路径自然走过去。吸附失败则明确拒绝，不静默吞掉。
        /// </summary>
        private bool EnsureOnNavMesh()
        {
            if (agent == null) return false;
            if (!agent.enabled) agent.enabled = true;
            if (agent.isOnNavMesh) return true;
            var filter = BuildFilter();
            if (!NavMesh.SamplePosition(transform.position, out var start, 1.2f, filter)) return false;
            float flat = Vector2.Distance(new Vector2(start.position.x, start.position.z),
                new Vector2(transform.position.x, transform.position.z));
            return flat <= 0.55f && agent.Warp(start.position);
        }

        private NavMeshQueryFilter BuildFilter()
        {
            return new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };
        }

        internal bool TryClearEntrance(Vector3 eyePosition, Vector3 forward)
        {
            var right = Vector3.Cross(Vector3.up, forward);
            foreach (float distance in new[] { 1.75f, 2.15f, 2.55f })
            {
                foreach (float offset in new[] { 0f, -0.85f, 0.85f, -1.45f, 1.45f })
                {
                    var candidate = eyePosition + forward * distance + right * offset;
                    candidate.y = transform.position.y;
                    if (!CanStandAt(candidate, 0.12f, out var landing)) continue;
                    var occupied = Physics.OverlapSphere(landing + Vector3.up * 0.5f, 0.45f,
                        ~0, QueryTriggerInteraction.Ignore);
                    bool otherActor = false;
                    foreach (var hit in occupied)
                    {
                        var actor = hit.GetComponentInParent<ActorNavigator>();
                        if (actor != null && actor != this) { otherActor = true; break; }
                    }
                    if (otherActor) continue;
                    if (!agent.enabled) agent.enabled = true;
                    if (!agent.Warp(landing)) continue;
                    Stop();
                    Debug.Log($"[StageEntry] actor={name} landing={landing:F3}");
                    return true;
                }
            }
            return false;
        }
    }
}
