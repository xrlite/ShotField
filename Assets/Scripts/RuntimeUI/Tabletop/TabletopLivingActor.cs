using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 活态沙盘微动作控制器：为沙盘 7 头身小人形提供呼吸起伏、微摆与行走步态，
    /// 让沙盘在未操作时也像“正在运转的微缩游戏世界”，彻底告别死板静态柱体。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TabletopLivingActor : MonoBehaviour
    {
        private TabletopProxyVisual _visual;
        private Vector3 _lastWorldPos;
        private float _phase;
        private float _walkPhase;
        private float _bodyBaseY;
        private bool _initialized;

        private void OnEnable()
        {
            _visual = GetComponent<TabletopProxyVisual>();
            _lastWorldPos = transform.position;
            _phase = (transform.GetSiblingIndex() + 1) * 0.73f;
            _initialized = false;
        }

        private void LateUpdate()
        {
            if (_visual == null) _visual = GetComponent<TabletopProxyVisual>();
            if (_visual == null || _visual.BodyRoot == null) return;

            if (!_initialized)
            {
                _bodyBaseY = _visual.BodyRoot.localPosition.y;
                _lastWorldPos = transform.position;
                _initialized = true;
            }

            float dt = Time.deltaTime;
            if (dt <= 0.0001f) return;

            Vector3 delta = transform.position - _lastWorldPos;
            delta.y = 0f;
            float speed = delta.magnitude / dt;
            _lastWorldPos = transform.position;

            float t = Time.time + _phase;
            bool moving = speed > 0.015f;

            if (moving)
            {
                _walkPhase += dt * Mathf.Clamp(speed * 18f, 6f, 14f);
                float swing = Mathf.Sin(_walkPhase) * 28f;
                SetSwing(_visual.LegL, swing);
                SetSwing(_visual.LegR, -swing);
                SetSwing(_visual.ArmL, -swing * 0.75f);
                SetSwing(_visual.ArmR, swing * 0.75f);
                SetBodyBob(Mathf.Abs(Mathf.Sin(_walkPhase)) * 0.03f, Mathf.Sin(_walkPhase * 0.5f) * 3f);
            }
            else
            {
                float breath = Mathf.Sin(t * 2.1f);
                float sway = Mathf.Sin(t * 0.9f) * 4.5f;
                SetSwing(_visual.LegL, 0f);
                SetSwing(_visual.LegR, 0f);
                SetSwing(_visual.ArmL, sway);
                SetSwing(_visual.ArmR, -sway * 0.8f);
                SetBodyBob(breath * 0.018f, Mathf.Sin(t * 0.65f) * 6f);
            }
        }

        private static void SetSwing(Transform part, float angleX)
        {
            if (part == null) return;
            part.localRotation = Quaternion.Lerp(part.localRotation, Quaternion.Euler(angleX, 0f, 0f), Time.deltaTime * 10f);
        }

        private void SetBodyBob(float offsetY, float yawDeg)
        {
            if (_visual.BodyRoot == null) return;
            var pos = _visual.BodyRoot.localPosition;
            pos.y = _bodyBaseY + offsetY;
            _visual.BodyRoot.localPosition = pos;
            _visual.BodyRoot.localRotation = Quaternion.Lerp(
                _visual.BodyRoot.localRotation, Quaternion.Euler(0f, yawDeg, 0f), Time.deltaTime * 4f);
        }
    }
}
