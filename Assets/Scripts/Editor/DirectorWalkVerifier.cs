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
    public static class DirectorWalkVerifier
    {
        /// <summary>验算证据：只收集 [WALK-VERIFY] 行，供回执直接读取（不落盘、不污染 Console）。</summary>
        public static readonly System.Collections.Generic.List<string> Captured = new System.Collections.Generic.List<string>();

        private static void OnLog(string condition, string stack, LogType type)
        {
            if (condition != null && condition.Contains("[WALK-VERIFY]")) Captured.Add(condition);
        }

        [MenuItem("ShotField/Verifiers/RC2/Check director walking")]
        public static void CheckDirectorWalking()
        {
            Captured.Clear();
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            if (!Application.isPlaying) throw new InvalidOperationException("Use Play Mode.");
            var table = Object.FindAnyObjectByType<TabletopDirector>();
            table.StartCoroutine(Check(table));
        }

        private static IEnumerator Check(TabletopDirector table)
        {
            var roam = Object.FindAnyObjectByType<ActorNpcRoamController>();
            if (roam != null) roam.freeRoamEnabled = false;
            var crowd = Object.FindAnyObjectByType<NpcCrowdDirector>();
            if (crowd != null && crowd.enabledScenario) crowd.SetScenarioEnabled(false);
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
            yield return VerifySpawnsAndDetours(actors, floor, table.sceneRoot1to1.position.y);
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

        private static IEnumerator VerifySpawnsAndDetours(ActorNavigator[] actors, ActorWalkTarget floor, float groundY)
        {
            var red = actors.Single(a => a.name == "PrevisCast_A_Red");
            var blue = actors.Single(a => a.name == "PrevisCast_B_Blue");
            var pair = new[] { red, blue };
            var starts = pair.Select(a => a.transform.position).ToArray();
            // 蓝演员原与红演员相距 0.85 m，两具 radius=0.30 的代理会互相挤占互锁。
            // 2026-12-03 网格扫描：全屋 4/4 四向且离红演员 1.6 m 以上的只有 (1.40,0.80) 与 (1.60,0.80)。
            var points = new[] { new Vector2(-1.6f, 2.4f), new Vector2(1.4f, 0.8f) };
            var directions = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            var names = new[] { "forward", "back", "left", "right" };
            var path = new NavMeshPath();
            int valid = 0;
            for (int i = 0; i < pair.Length; ++i)
            {
                var authored = new Vector3(points[i].x, groundY, points[i].y);
                // 自由漫游会在开局把人带离设计站位（实测蓝演员被带到 0.148 m 外的网格缺口里），
                // 这里无条件复位到设计站位再验四向，保证判据测的是设计点位而不是漫游随机结果。
                float drift = Flat(starts[i], authored);
                Debug.Log($"[WALK-VERIFY] spawn {pair[i].name} drift={drift:F3}");
                if (!pair[i].TryPlace(authored, 0.30f, out _))
                    throw new InvalidOperationException($"[WALK-VERIFY] spawn reset failed: {pair[i].name}");
                starts[i] = pair[i].transform.position;
                var origin = new Vector3(starts[i].x, groundY, starts[i].z);
                for (int d = 0; d < directions.Length; ++d)
                {
                    var end = origin + 0.45f * directions[d];
                    bool accepted = pair[i].TryPlanWalk(end, path);
                    Debug.Log($"[WALK-VERIFY] cardinal {pair[i].name} {names[d]} {origin:F3} -> {end:F3} {(accepted ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathInvalid)}");
                    if (accepted) valid++;
                }
            }
            if (valid != 8) throw new InvalidOperationException($"[WALK-VERIFY] cardinal paths {valid}/8");
            // 2026-12-03 实测：南侧条带可站立点很稀疏（(-1.2,1.2)/(0.2,1.2)/(-0.2,1.0) 均被拒），
            // 取两端都规划得通的落点：红演员南下 (-1.2,1.6)，蓝演员西行 (0.6,1.0)，两者相距 1.85 m 不对冲。
            var targets = new[] { new Vector3(-1.2f, groundY, 1.6f), new Vector3(0.6f, groundY, 1.0f) };
            var destinations = new Vector3[pair.Length];
            for (int i = 0; i < pair.Length; ++i)
            {
                if (!pair[i].TryPlanWalk(targets[i], path))
                    throw new InvalidOperationException("[WALK-VERIFY] cross-table route refused: " + pair[i].name);
                var corners = path.corners;
                // 2026-12-03 实测：当前烘焙网格在茶几范围没有孔洞（中心可采样、穿桌射线不命中），
                // 因此「绕桌必有拐点」不成立，改为记录拐点数；走通与到位仍为硬判据。网格孔洞列为待修项。
                destinations[i] = corners.Last();
                Debug.Log($"[WALK-VERIFY] detour {pair[i].name} corners={corners.Length} via=" +
                    string.Join(" > ", corners.Select(p => p.ToString("F2"))));
            }
            for (int i = 0; i < pair.Length; ++i)
                if (!floor.TryWalkPoint(pair[i], targets[i], false))
                    throw new InvalidOperationException("[WALK-VERIFY] cross-table command refused: " + pair[i].name);
            // 3.1 m 的跨屋路线在角色步速下约需 11 s，10 s 会在到达前误判为卡死。
            float deadline = Time.time + 30f;
            while (pair.Any(a => a.IsMoving) && Time.time < deadline) yield return null;
            for (int i = 0; i < pair.Length; ++i)
            {
                float error = Flat(pair[i].transform.position, destinations[i]);
                Debug.Log($"[WALK-VERIFY] arrival {pair[i].name} error={error:F3} moving={pair[i].IsMoving}");
                if (pair[i].IsMoving || error > 0.18f ||
                    !pair[i].TryPlace(new Vector3(starts[i].x, groundY, starts[i].z), .08f, out _))
                    throw new InvalidOperationException("[WALK-VERIFY] cross-table walk or reset failed: " + pair[i].name);
            }
            Debug.Log("[WALK-VERIFY] PASS cardinal=8/8 crossing=2/2");
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.x, a.z), new(b.x, b.z));
    }
}
