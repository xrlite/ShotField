using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class CameraShootingConsole
    {
        private static readonly float[] CloseupAngles = { 0f, -45f, 45f, -90f, 90f, -135f, 135f, 180f };

        private static bool TryFrameCaseCloseup(Transform mark, out Vector3 position, out Vector3 lookAt)
        {
            position = default;
            lookAt = default;
            var actor = ActorSelection.Current;
            if (actor == null || !actor.gameObject.activeInHierarchy) return false;

            var animator = actor.animator;
            Transform head = animator != null && animator.isHuman
                ? animator.GetBoneTransform(HumanBodyBones.Head)
                : null;
            Vector3 face = head != null ? head.position + Vector3.up * 0.08f
                : actor.transform.position + Vector3.up * 1.58f;
            lookAt = face - Vector3.up * 0.12f;

            Vector3 front = Vector3.ProjectOnPlane(actor.transform.forward, Vector3.up).normalized;
            Vector3 authored = Vector3.ProjectOnPlane(mark.position - face, Vector3.up).normalized;
            Vector3 reference = Vector3.Dot(front, authored) > 0.1f ? authored : front;
            foreach (float angle in CloseupAngles)
            {
                var side = Quaternion.Euler(0f, angle, 0f) * reference;
                var eye = lookAt + side * 1.9f + Vector3.up * 0.08f;
                if (HasSetSurface(Physics.OverlapSphere(eye, 0.18f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore), actor.transform)) continue;
                if (BlocksFace(eye, face, actor.transform) || BlocksFace(eye, lookAt, actor.transform)) continue;
                position = eye;
                return true;
            }
            return false;
        }

        private static bool HasSetSurface(Collider[] colliders, Transform actor)
        {
            foreach (var collider in colliders)
                if (IsVisibleSurface(collider, actor)) return true;
            return false;
        }

        private static bool BlocksFace(Vector3 eye, Vector3 target, Transform actor)
        {
            var offset = target - eye;
            foreach (var hit in Physics.RaycastAll(eye, offset.normalized, offset.magnitude,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (IsVisibleSurface(hit.collider, actor)) return true;
            return false;
        }

        private static bool IsVisibleSurface(Collider collider, Transform actor)
        {
            if (collider.transform.IsChildOf(actor) || collider.gameObject.layer == LayerMask.NameToLayer("UI"))
                return false;
            return collider.TryGetComponent<Renderer>(out var surface) && surface.enabled &&
                   !surface.forceRenderingOff && surface.gameObject.activeInHierarchy;
        }
    }
}
