using System.Collections.Generic;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>Only miniature wall renderers are cut away. The full-scale set keeps its own geometry.</summary>
    internal sealed class TabletopRoomCutaway : MonoBehaviour
    {
        private sealed class Wall
        {
            public Transform plane;
            public Vector3 outward;
            public Renderer[] renderers;
            public bool[] originallyHidden;
            public bool cut;
        }

        // Local miniature units. Separate thresholds keep head jitter from toggling a wall at its edge.
        private const float HideMargin = 0.12f;
        private const float RestoreMargin = 0.04f;
        private readonly List<Wall> _walls = new List<Wall>();
        private Transform _observer;

        public void BindObserver(Transform observer) => _observer = observer;

        public void AddWall(Transform plane, Vector3 outward)
        {
            if (plane == null || _walls.Exists(wall => wall.plane == plane)) return;
            var renderers = plane.GetComponentsInChildren<Renderer>(true);
            var original = new bool[renderers.Length];
            for (int i = 0; i < renderers.Length; i++) original[i] = renderers[i].forceRenderingOff;
            _walls.Add(new Wall { plane = plane, outward = outward.normalized, renderers = renderers, originallyHidden = original });
        }

        private void LateUpdate()
        {
            var view = _observer != null ? _observer : Camera.main?.transform;
            if (view == null) return;
            UpdateView(view.position);
        }

        internal void UpdateView(Vector3 eyePosition)
        {
            var eye = transform.InverseTransformPoint(eyePosition);
            foreach (var wall in _walls)
            {
                if (wall.plane == null) continue;
                var fromWall = eye - transform.InverseTransformPoint(wall.plane.position);
                float side = Vector3.Dot(fromWall, wall.outward);
                SetCut(wall, side > (wall.cut ? RestoreMargin : HideMargin));
            }
        }

        private static void SetCut(Wall wall, bool cut)
        {
            if (wall.cut == cut) return;
            wall.cut = cut;
            for (int i = 0; i < wall.renderers.Length; i++)
                if (wall.renderers[i] != null)
                    wall.renderers[i].forceRenderingOff = cut || wall.originallyHidden[i];
        }

        private void OnDisable()
        {
            foreach (var wall in _walls) SetCut(wall, false);
        }
    }
}