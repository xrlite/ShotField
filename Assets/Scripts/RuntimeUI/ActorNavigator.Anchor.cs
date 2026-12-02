using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 脚底贴地持续不变量：Start / 重新激活 / 落位沉降后，按渲染体脚底实测值把根节点抬回地面。
    /// 对齐脚底时保留 NavMesh 水平落点，并让 Agent 维护修正后的垂直偏移。
    /// 脚底是 SkinnedMeshRenderer，Awake/首帧蒙皮姿态未更新、bounds 偏旧，故 0.25s 沉降后再校一次。
    /// </summary>
    public partial class ActorNavigator
    {
        private const float GroundTolerance = 0.002f;
        private Coroutine _anchorRoutine;
        private float _minLocalY = float.MaxValue;

        private void Start()
        {
            ScheduleGroundCheck();
        }

        private void ScheduleGroundCheck()
        {
            if (_anchorRoutine != null) StopCoroutine(_anchorRoutine);
            _anchorRoutine = StartCoroutine(AnchorAfterSettle());
        }

        private IEnumerator AnchorAfterSettle()
        {
            yield return new WaitForSeconds(0.25f);
            _anchorRoutine = null;
            RefreshFootLocalY();
            EnsureGroundContact();
        }

        /// <summary>实测各渲染体在根空间的脚底局部最小值。</summary>
        private void RefreshFootLocalY()
        {
            _minLocalY = float.MaxValue;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || r is LineRenderer || r.bounds.size.y < 0.1f) continue;
                float y = r is SkinnedMeshRenderer skin ? MeasureFoot(skin) : r.bounds.min.y - transform.position.y;
                if (y < _minLocalY) _minLocalY = y;
            }
        }

        private float MeasureFoot(SkinnedMeshRenderer skin)
        {
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh);
                float min = float.MaxValue;
                foreach (var vertex in mesh.vertices)
                    min = Mathf.Min(min, skin.transform.TransformPoint(vertex).y - transform.position.y);
                return min;
            }
            finally { Destroy(mesh); }
        }

        public void EnsureGroundContact()
        {
            if (_minLocalY == float.MaxValue) RefreshFootLocalY();
            if (_minLocalY == float.MaxValue) return;

            float groundY = SampleGroundY();
            if (float.IsNaN(groundY)) return;

            float footWorldY = transform.position.y + _minLocalY;
            if (Mathf.Abs(footWorldY - groundY) <= GroundTolerance) return;

            if (agent != null && agent.isOnNavMesh && agent.updatePosition)
            {
                agent.baseOffset += groundY - footWorldY;
                return;
            }
            Vector3 p = transform.position;
            p.y = groundY - _minLocalY;
            transform.position = p;
        }

        private float SampleGroundY()
        {
            // 物理贴地以射线打到的地板顶面为准；NavMesh 烘焙面可能整体上浮，仅作兜底。
            float nearest = float.PositiveInfinity;
            float ground = float.NaN;
            foreach (var hit in Physics.RaycastAll(transform.position + Vector3.up * 0.5f, Vector3.down,
                         2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.distance >= nearest ||
                    Vector3.Dot(hit.normal, Vector3.up) < 0.7f || hit.point.y > transform.position.y + 0.08f) continue;
                nearest = hit.distance;
                ground = hit.point.y;
            }
            if (!float.IsNaN(ground)) return ground;

            if (agent != null && agent.isOnNavMesh &&
                NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 1f, agent.areaMask))
                return navHit.position.y;

            return float.NaN;
        }
    }
}
