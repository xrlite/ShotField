using System.Collections;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace ShotField.RuntimeUI
{
    public partial class TabletopDirector
    {
        private NavMeshDataInstance _miniNavigation;
        private GameObject _miniObstacles;
        private readonly List<Bounds> _miniObstacleBounds = new();
        private readonly Dictionary<ActorNavigator, int> _miniWalkers = new();
        private int _walkVersion;

        internal void UpdateTabletopNavigation(bool miniature)
        {
            if (miniature && !Application.isPlaying) return;
            if (!miniature)
            {
                if (_miniNavigation.valid) _miniNavigation.Remove();
                if (_miniObstacles != null)
                {
                    _miniObstacles.SetActive(false);
                    Destroy(_miniObstacles);
                    _miniObstacles = null;
                }
                _miniObstacleBounds.Clear();
                return;
            }
            if (_miniNavigation.valid || sceneRoot1to1 == null) return;
            var surface = CaseStage != null ? CaseStage.navigation :
                sceneRoot1to1.GetComponentInChildren<NavMeshSurface>(true);
            if (surface != null && !surface.isActiveAndEnabled && surface.navMeshData != null)
            {
                _miniNavigation = NavMesh.AddNavMeshData(surface.navMeshData,
                    surface.transform.position, surface.transform.rotation);
                BuildMiniObstacles();
            }
        }

        private void BuildMiniObstacles()
        {
            _miniObstacles = new GameObject("TabletopNavigationObstacles");
            _miniObstacles.transform.SetParent(transform, true);
            var geometry = CaseStage != null ? CaseStage.fullScale : sceneRoot1to1;
            foreach (var source in geometry.GetComponentsInChildren<NavMeshObstacle>(true))
            {
                if (!source.enabled) continue;
                var node = new GameObject(source.name);
                node.transform.SetParent(_miniObstacles.transform, true);
                node.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                node.transform.localScale = source.transform.lossyScale;
                var obstacle = node.AddComponent<NavMeshObstacle>();
                obstacle.shape = source.shape;
                obstacle.center = source.center;
                if (source.shape == NavMeshObstacleShape.Box) obstacle.size = source.size;
                else
                {
                    obstacle.radius = source.radius;
                    obstacle.height = source.height;
                }
                obstacle.carveOnlyStationary = false;
                obstacle.carving = source.carving;
                var bounds = new Bounds(node.transform.TransformPoint(source.center), Vector3.zero);
                Vector3 extents = source.shape == NavMeshObstacleShape.Box ? source.size * 0.5f :
                    new Vector3(source.radius, source.height * 0.5f, source.radius);
                foreach (int x in new[] { -1, 1 })
                    foreach (int z in new[] { -1, 1 })
                        bounds.Encapsulate(node.transform.TransformPoint(source.center + new Vector3(x * extents.x, 0f, z * extents.z)));
                bounds.Expand(new Vector3(0.12f, 4f, 0.12f));
                _miniObstacleBounds.Add(bounds);
            }
        }

        public bool TryPlanTabletopWalk(ActorNavigator actor, Vector3 point, NavMeshPath path)
        {
            if (actor == null) return false;
            UpdateTabletopNavigation(currentMode == ScaleMode.TabletopMini);
            var world = TabletopToWorld(point);
            world.y = sceneRoot1to1 != null ? sceneRoot1to1.position.y : 0f;
            if (!actor.TryPlanWalk(world, path)) return false;
            var corners = path.corners;
            foreach (var obstacle in _miniObstacleBounds)
            {
                if (obstacle.Contains(world)) return false;
                for (int i = 1; i < corners.Length; i++)
                {
                    Vector3 segment = corners[i] - corners[i - 1];
                    if (segment.sqrMagnitude > 0.000001f && obstacle.IntersectRay(
                        new Ray(corners[i - 1], segment.normalized), out float distance) &&
                        distance < segment.magnitude) return false;
                }
            }
            return true;
        }

        public bool IsWalkingInTabletop(ActorNavigator actor) => actor != null && _miniWalkers.ContainsKey(actor);

        public bool ZoomTabletop(float ratio)
        {
            if (currentMode != ScaleMode.TabletopMini || tabletopProxyRoot == null) return false;
            var manipulator = GetMapManipulator();
            if (manipulator == null) return false;
            manipulator.Bind(tabletopProxyRoot);
            manipulator.ZoomBy(ratio);
            return true;
        }

        public bool TryStartPlannedWalk(ActorNavigator actor, NavMeshPath path, bool run)
        {
            if (actor == null || path.status != NavMeshPathStatus.PathComplete) return false;
            var corners = path.corners;
            if (corners.Length == 0) return false;
            if (currentMode == ScaleMode.Immersive1to1)
                return actor.WalkPlannedPath(path, run);
            int version = ++_walkVersion;
            _miniWalkers[actor] = version;
            StartCoroutine(WalkHiddenActor(actor, corners, run, version));
            return true;
        }

        private IEnumerator WalkHiddenActor(ActorNavigator actor, Vector3[] corners, bool run, int version)
        {
            float speed = run ? actor.runSpeed : actor.walkSpeed;
            try
            {
                for (int i = 0; i < corners.Length && actor != null;)
                {
                    if (_miniWalkers[actor] != version) yield break;
                    if (currentMode != ScaleMode.TabletopMini)
                    {
                        var remaining = new NavMeshPath();
                        if (actor.TryPlanWalk(corners[corners.Length - 1], remaining))
                            actor.WalkPlannedPath(remaining, run);
                        yield break;
                    }
                    var from = actor.transform.position;
                    var target = new Vector3(corners[i].x, from.y, corners[i].z);
                    var next = Vector3.MoveTowards(from, target, speed * Time.deltaTime);
                    if ((next - from).sqrMagnitude > 0.000001f)
                        actor.transform.rotation = Quaternion.LookRotation(next - from);
                    actor.transform.position = next;
                    if (next == target) ++i;
                    yield return null;
                }
            }
            finally
            {
                if (_miniWalkers[actor] == version) _miniWalkers.Remove(actor);
            }
        }

        private void OnDestroy() => UpdateTabletopNavigation(false);
    }
}
