using System;
using UnityEngine;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace ShotField.SP01
{
    // Capture a gesture on an ACT_ control without selecting or moving the scene entity behind it.
    [DisallowMultipleComponent]
    public sealed class Sp01ControlDrag : MonoBehaviour
    {
        Transform plane;
        Action<TouchPhase, Vector3> handler;
        Vector3 last;
        bool active;

        public void Bind(Transform plane, Action<TouchPhase, Vector3> handler)
        {
            Cancel();
            this.plane = plane;
            this.handler = handler;
        }

        public void Feed(TouchPhase phase, Vector3 world)
        {
            if (phase == TouchPhase.Canceled) { Cancel(); return; }
            if (!plane || !isActiveAndEnabled || handler == null) return;
            if (phase == TouchPhase.Began) { Cancel(); active = true; }
            if (!active) return;
            if (phase == TouchPhase.Ended) active = false;
            last = plane.InverseTransformPoint(world);
            handler(phase, last);
        }

        internal void FeedRay(TouchPhase phase, Ray ray)
        {
            if (plane && new Plane(plane.forward, plane.position).Raycast(ray, out var distance))
                Feed(phase, ray.GetPoint(distance));
            else Cancel();
        }

        internal void Finish()
        {
            if (!active) return;
            active = false;
            handler?.Invoke(TouchPhase.Ended, last);
        }

        internal void Cancel()
        {
            if (!active) return;
            active = false;
            handler?.Invoke(TouchPhase.Canceled, last);
        }

        void OnDisable() => Cancel();
    }
}
