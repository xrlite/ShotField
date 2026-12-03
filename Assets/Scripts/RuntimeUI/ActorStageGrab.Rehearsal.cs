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
            if (tabletop.IsWalkingInTabletop(_rehearseActor)) return;
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh && agent.pathPending) return;
            float d = Flat(new Vector3(_rehearseActor.transform.position.x, 0, _rehearseActor.transform.position.z),
                           new Vector3(_rehearseTarget.x, 0, _rehearseTarget.z));
            if (d > 0.02f)
            {
                if (!_rehearseActor.IsMoving)
                {
                    LastRehearsalError = "未到达落点，剩余 " + d.ToString("F2") + " 米";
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
