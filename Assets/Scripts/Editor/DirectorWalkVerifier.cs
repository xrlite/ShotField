using System;
using System.Collections;
using System.Linq;
using ShotField.RuntimeUI;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace ShotField.EditorTools
{
    internal static class DirectorWalkVerifier
    {
        [MenuItem("ShotField/Verifiers/RC2/Check director walking")]
        private static void CheckDirectorWalking()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Use Play Mode.");
            var table = Object.FindAnyObjectByType<TabletopDirector>();
            table.StartCoroutine(Check(table));
        }

        private static IEnumerator Check(TabletopDirector table)
        {
            table.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
            yield return new WaitForSeconds(0.5f);
            var actors = Object.FindObjectsByType<ActorNavigator>()
                .Where(actor => actor.agent != null && actor.agent.isOnNavMesh).ToArray();
            Debug.Log("[WALK-VERIFY] immersive agents on mesh=" + string.Join(", ", actors.Select(actor => actor.name)));
            var path = new NavMeshPath();
            var floor = table.sceneRoot1to1.GetComponentInChildren<ActorWalkTarget>();
            if (floor == null) throw new InvalidOperationException("[WALK-VERIFY] missing floor input");
            var coffeeTable = table.sceneRoot1to1.GetComponentsInChildren<Collider>()
                .FirstOrDefault(collider => collider.GetComponentInParent<NavMeshObstacle>()?.name == "CoffeeTable");
            if (coffeeTable == null) throw new InvalidOperationException("[WALK-VERIFY] missing tea table obstacle");
            var blocked = coffeeTable.bounds.center;
            blocked.y = table.sceneRoot1to1.position.y;
            foreach (var actor in actors)
            {
                var start = actor.transform.position;
                var origin = new Vector3(start.x, table.sceneRoot1to1.position.y, start.z);
                var candidates = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right,
                    (Vector3.forward + Vector3.left).normalized, (Vector3.back + Vector3.right).normalized };
                foreach (var direction in candidates)
                {
                    var point = origin + direction * 0.45f;
                    if (!actor.TryPlanWalk(point, path))
                    {
                        bool stands = actor.CanStandAt(point, 0.08f, out var sample);
                        Debug.Log($"[WALK-VERIFY] reject {actor.name} from={origin:F3} to={point:F3} stand={stands} sample={sample:F3} path={path.status}");
                        continue;
                    }
                    var destination = path.corners.Last();
                    if (!floor.TryWalkPoint(actor, point, false)) continue;
                    float deadline = Time.time + 3f;
                    while (actor.IsMoving && Time.time < deadline) yield return null;
                    float immersiveError = Flat(actor.transform.position, destination);
                    Debug.Log($"[WALK-VERIFY] 1:1 actor={actor.name} moved={Flat(actor.transform.position, start):F3} error={immersiveError:F3}");
                    if (immersiveError > 0.17f || Flat(actor.transform.position, start) < 0.2f)
                        throw new InvalidOperationException("[WALK-VERIFY] immersive arrival failed");
                    table.SwitchMode(TabletopDirector.ScaleMode.TabletopMini);
                    yield return null;
                    var marker = GameObject.Find("Table_Inset")?.GetComponent<ActorWalkTarget>();
                    if (marker == null) throw new InvalidOperationException("[WALK-VERIFY] missing tabletop input");
                    if (marker.TryPlanPoint(actor, table.WorldToTabletop(origin + Vector3.right * 50f), path))
                        throw new InvalidOperationException("[WALK-VERIFY] outside point accepted");
                    if (marker.TryPlanPoint(actor, table.WorldToTabletop(blocked), path))
                        throw new InvalidOperationException("[WALK-VERIFY] furniture point accepted");
                    var beforeZoom = table.WorldToTabletop(origin);
                    if (!table.ZoomTabletop(1.25f) ||
                        Vector3.Distance(beforeZoom, table.WorldToTabletop(origin)) < 0.001f)
                        throw new InvalidOperationException("[WALK-VERIFY] zoom did not move the projected point");
                    if (!marker.TryWalkPoint(actor, table.WorldToTabletop(origin), false))
                        throw new InvalidOperationException("[WALK-VERIFY] tabletop return path unavailable");
                    if (!marker.TryWalkPoint(actor, table.WorldToTabletop(origin), false))
                        throw new InvalidOperationException("[WALK-VERIFY] second command was ignored during movement");
                    yield return new WaitForSeconds(2f);
                    float miniatureError = Flat(actor.transform.position, origin);
                    if (miniatureError > 0.09f)
                        throw new InvalidOperationException($"[WALK-VERIFY] tabletop arrival error={miniatureError:F3}");
                    table.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
                    yield return new WaitForSeconds(0.3f);
                    Debug.Log($"[WALK-VERIFY] PASS miniature return={miniatureError:F3} afterSwitch={Flat(actor.transform.position, origin):F3} outsideRejected=True furnitureRejected=True zoom=1.25 commandReplaced=True");
                    yield break;
                }
            }
            throw new InvalidOperationException("[WALK-VERIFY] no reachable 0.45 m target");
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.x, a.z), new(b.x, b.z));
    }
}
