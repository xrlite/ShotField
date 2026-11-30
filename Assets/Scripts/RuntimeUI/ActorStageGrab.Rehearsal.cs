using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class ActorStageGrab
    {
        private void StepRehearsal()
        {
            if (_rehearseActor == null) { FinishRehearsal(); return; }
            _sampleTimer += Time.deltaTime;
            if (_sampleTimer >= 0.2f && RehearsalSamples.Count < 12)
            {
                _sampleTimer = 0f;
                var p0 = _rehearseActor.transform.position;
                RehearsalSamples.Add(new Vector3(p0.x, 0, p0.z));
            }
            var agent = _rehearseActor.agent;
            if (_directMove)
            {
                var cur = _rehearseActor.transform.position;
                var nxt = Vector3.MoveTowards(cur, _rehearseTarget, 1.2f * Time.deltaTime);
                nxt.y = cur.y;
                _rehearseActor.transform.position = nxt;
                if (Flat(new Vector3(nxt.x, 0, nxt.z), new Vector3(_rehearseTarget.x, 0, _rehearseTarget.z)) <= 0.02f)
                {
                    LastRehearsalError = "已到达，但走的是直线降级路径（本场景 NavMesh 不连通）";
                    FinishRehearsal();
                }
                return;
            }
            if (agent != null && agent.pathPending) return;
            float d = Flat(new Vector3(_rehearseActor.transform.position.x, 0, _rehearseActor.transform.position.z),
                           new Vector3(_rehearseTarget.x, 0, _rehearseTarget.z));
            if (d > 0.02f)
            {
                if (agent != null && !agent.hasPath)
                {
                    LastRehearsalError = "落点不可达（NavMesh 吸附到最近可走点），误差 " + d.ToString("F2") + " m";
                    FinishRehearsal();
                }
                return;
            }
            LastRehearsalError = "";
            FinishRehearsal();
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
