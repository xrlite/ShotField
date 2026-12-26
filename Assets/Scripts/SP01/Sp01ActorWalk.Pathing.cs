// Sp01ActorWalk 的避障寻路层（partial）：局部 2D 网格、A*、视线拉直、障碍过滤与台面边界。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01ActorWalk
    {
        struct ObstacleFootprint
        {
            public Collider col;
            public Vector2 min, max;
        }

        static List<Vector3> BuildPath(Transform actor, Transform space, Vector3 startLocal, Vector3 goalLocal, V5.V5AtollJellyCase atoll)
        {
            float radius = atoll != null ? 0.028f : 0.030f;
            var obstacles = CollectObstacles(actor, space, startLocal.y, atoll);
            GetWalkBounds(space, startLocal, goalLocal, atoll, out float minX, out float maxX, out float minZ, out float maxZ);
            float cell = Mathf.Max(0.024f, Mathf.Max(maxX - minX, maxZ - minZ) / 72f);
            int nx = Mathf.Clamp(Mathf.CeilToInt((maxX - minX) / cell) + 1, 2, 80);
            int nz = Mathf.Clamp(Mathf.CeilToInt((maxZ - minZ) / cell) + 1, 2, 80);
            int total = nx * nz;
            bool[] walk = new bool[total];
            Vector2 CellPos(int gx, int gz) => new Vector2(minX + (gx + 0.5f) * cell, minZ + (gz + 0.5f) * cell);
            int ToIndex(Vector2 p) => Mathf.Clamp(Mathf.FloorToInt((p.x - minX) / cell), 0, nx - 1) + Mathf.Clamp(Mathf.FloorToInt((p.y - minZ) / cell), 0, nz - 1) * nx;
            float Heuristic(int a, int b) => Vector2.Distance(new Vector2(a % nx, a / nx), new Vector2(b % nx, b / nx)) * cell;

            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++) walk[z * nx + x] = IsClearPoint(CellPos(x, z), space, obstacles, radius, atoll);
            Vector2 startXZ = new Vector2(startLocal.x, startLocal.z), goalXZ = new Vector2(goalLocal.x, goalLocal.z);
            int sIdx = ToIndex(startXZ), gIdx = ToIndex(goalXZ);
            walk[sIdx] = true;
            bool goalDirectClear = IsClearPoint(goalXZ, space, obstacles, radius, atoll);
            if (!goalDirectClear)
            {
                goalXZ = BackOffFromGoal(startXZ, goalXZ, space, obstacles, radius, atoll);
                gIdx = ToIndex(goalXZ);
                goalDirectClear = IsClearPoint(goalXZ, space, obstacles, radius, atoll);
            }

            var cameFrom = new int[total]; var gScore = new float[total]; var visited = new bool[total];
            for (int i = 0; i < total; i++) { cameFrom[i] = -1; gScore[i] = float.PositiveInfinity; }
            gScore[sIdx] = 0f;
            var open = new List<int> { sIdx };
            int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 }, dz = { 0, 0, 1, -1, 1, -1, 1, -1 };
            bool reached = false;
            while (open.Count > 0)
            {
                int bestPos = 0; float bestF = gScore[open[0]] + Heuristic(open[0], gIdx);
                for (int i = 1; i < open.Count; i++) { float f = gScore[open[i]] + Heuristic(open[i], gIdx); if (f < bestF) { bestF = f; bestPos = i; } }
                int cur = open[bestPos]; open.RemoveAt(bestPos);
                if (visited[cur]) continue;
                visited[cur] = true;
                if (cur == gIdx && walk[gIdx]) { reached = true; break; }
                int cx = cur % nx, cz = cur / nx;
                for (int k = 0; k < 8; k++)
                {
                    int nbx = cx + dx[k], nbz = cz + dz[k];
                    if (nbx < 0 || nbx >= nx || nbz < 0 || nbz >= nz) continue;
                    int nb = nbz * nx + nbx;
                    if (visited[nb] || !walk[nb] || (k >= 4 && (!walk[cz * nx + nbx] || !walk[nbz * nx + cx]))) continue;
                    float tent = gScore[cur] + (k < 4 ? cell : cell * 1.4142f);
                    if (tent < gScore[nb]) { cameFrom[nb] = cur; gScore[nb] = tent; open.Add(nb); }
                }
            }
            if (!reached || !walk[gIdx])
            {
                int bestFb = -1; float bestScore = float.MaxValue;
                for (int i = 0; i < total; i++)
                {
                    if (!visited[i] || i == sIdx) continue;
                    Vector2 p = CellPos(i % nx, i / nx);
                    float sc = Vector2.Distance(p, goalXZ) + 0.05f * Vector2.Distance(p, startXZ);
                    if (sc < bestScore) { bestScore = sc; bestFb = i; }
                }
                if (bestFb < 0) return null;
                gIdx = bestFb; goalXZ = CellPos(gIdx % nx, gIdx / nx); goalDirectClear = false;
            }
            var raw = new List<Vector2>();
            for (int c = gIdx; c != -1; c = cameFrom[c]) raw.Add(CellPos(c % nx, c / nx));
            raw.Reverse();
            if (raw.Count == 0) return null;
            raw[0] = startXZ;
            if (goalDirectClear) raw[raw.Count - 1] = goalXZ;

            var pulled = StringPull(raw, space, obstacles, radius, atoll, cell * 0.4f);
            var result = new List<Vector3>(pulled.Count);
            float prevY = startLocal.y;
            for (int i = 0; i < pulled.Count; i++)
            {
                Vector3 pt = new Vector3(pulled[i].x, prevY, pulled[i].y);
                pt = atoll != null ? atoll.WalkPoint(pt) : new Vector3(pt.x, ProbeGroundLocalY(actor, space, pt, prevY), pt.z);
                prevY = pt.y;
                result.Add(pt);
            }
            return result;
        }

        static Vector2 BackOffFromGoal(Vector2 start, Vector2 goal, Transform space, List<ObstacleFootprint> obstacles, float radius, V5.V5AtollJellyCase atoll)
        {
            Vector2 d = start - goal; float len = d.magnitude;
            if (len < 1e-4f) return start;
            Vector2 dir = d / len;
            for (float s = 0.01f; s <= len; s += 0.01f)
            {
                Vector2 p = goal + dir * s;
                if (!IsClearPoint(p, space, obstacles, radius, atoll)) continue;
                Vector2 padded = goal + dir * Mathf.Min(len, s + 0.015f);
                return IsClearPoint(padded, space, obstacles, radius, atoll) ? padded : p;
            }
            return start;
        }

        static List<Vector2> StringPull(List<Vector2> pts, Transform space, List<ObstacleFootprint> obstacles, float radius, V5.V5AtollJellyCase atoll, float step)
        {
            var outPts = new List<Vector2> { pts[0] };
            for (int cur = 0; cur < pts.Count - 1;)
            {
                int next = cur + 1;
                for (int cand = pts.Count - 1; cand > cur + 1; cand--)
                    if (HasLineOfSight(pts[cur], pts[cand], space, obstacles, radius, atoll, step)) { next = cand; break; }
                outPts.Add(pts[next]);
                cur = next;
            }
            return outPts;
        }

        static bool HasLineOfSight(Vector2 a, Vector2 b, Transform space, List<ObstacleFootprint> obstacles, float radius, V5.V5AtollJellyCase atoll, float step)
        {
            int samples = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(a, b) / Mathf.Max(0.008f, step)));
            for (int i = 1; i < samples; i++)
                if (!IsClearPoint(Vector2.Lerp(a, b, i / (float)samples), space, obstacles, radius, atoll)) return false;
            return true;
        }

        static bool IsClearPoint(Vector2 pt, Transform space, List<ObstacleFootprint> obstacles, float radius, V5.V5AtollJellyCase atoll)
        {
            if (atoll != null)
            {
                bool near = false;
                for (int i = 0; i < atoll.WalkColliderCount; i++)
                {
                    var wc = atoll.WalkColliderAt(i);
                    if (wc != null && wc.enabled && DistanceXZToCollider(wc, space, pt) < 0.006f) { near = true; break; }
                }
                if (!near) return false;
            }
            for (int i = 0; i < obstacles.Count; i++)
            {
                var ob = obstacles[i];
                if (pt.x < ob.min.x - radius || pt.x > ob.max.x + radius || pt.y < ob.min.y - radius || pt.y > ob.max.y + radius) continue;
                if (DistanceXZToCollider(ob.col, space, pt) < radius) return false;
            }
            return true;
        }

        static float DistanceXZToCollider(Collider col, Transform space, Vector2 pt)
        {
            Vector3 pWorld = space != null ? space.TransformPoint(new Vector3(pt.x, 0f, pt.y)) : new Vector3(pt.x, 0f, pt.y);
            if (col is BoxCollider box)
            {
                Vector3 q = box.transform.InverseTransformPoint(pWorld) - box.center, h = box.size * 0.5f;
                Vector3 surf = box.transform.TransformPoint(new Vector3(Mathf.Clamp(q.x, -h.x, h.x), 0f, Mathf.Clamp(q.z, -h.z, h.z)) + box.center);
                Vector3 sl = space != null ? space.InverseTransformPoint(surf) : surf;
                return Vector2.Distance(pt, new Vector2(sl.x, sl.z));
            }
            Vector3 bMin = col.bounds.min, bMax = col.bounds.max;
            Vector3 cw = new Vector3(Mathf.Clamp(pWorld.x, bMin.x, bMax.x), pWorld.y, Mathf.Clamp(pWorld.z, bMin.z, bMax.z));
            Vector3 cl = space != null ? space.InverseTransformPoint(cw) : cw;
            return Vector2.Distance(pt, new Vector2(cl.x, cl.z));
        }

        static List<ObstacleFootprint> CollectObstacles(Transform actor, Transform space, float groundLocalY, V5.V5AtollJellyCase atoll)
        {
            var list = new List<ObstacleFootprint>();
            float scaleY = ScaleY(space);
            float actorWorldY = space != null ? space.TransformPoint(new Vector3(0f, groundLocalY, 0f)).y : groundLocalY;
            var cols = FindObjectsByType<Collider>(FindObjectsInactive.Exclude);
            for (int i = 0; i < cols.Length; i++)
            {
                var col = cols[i];
                if (IsIgnoredObstacle(col, actor, atoll, scaleY, actorWorldY, false)) continue;
                Bounds lb = LocalBounds(col, space);
                if (lb.size.y < 0.004f || lb.max.y <= groundLocalY + 0.004f || lb.min.y > groundLocalY + 0.18f) continue;
                list.Add(new ObstacleFootprint { col = col, min = new Vector2(lb.min.x, lb.min.z), max = new Vector2(lb.max.x, lb.max.z) });
            }
            return list;
        }

        static bool IsIgnoredObstacle(Collider col, Transform actor, V5.V5AtollJellyCase atoll, float scaleY, float actorWorldY, bool dynamicCheck)
        {
            if (col == null || !col.enabled || !col.gameObject.activeInHierarchy || col.isTrigger || col.gameObject.layer == 5) return true;
            if (col.transform == actor || col.transform.IsChildOf(actor) || actor.IsChildOf(col.transform)) return true;
            if (col.GetComponentInParent<V5.V5WaterSurface>() != null) return true;
            if (atoll != null) for (int i = 0; i < atoll.WalkColliderCount; i++) if (col == atoll.WalkColliderAt(i)) return true;
            var piece = col.GetComponentInParent<Sp01Piece>();
            if (piece != null)
            {
                string id = piece.pieceId ?? "";
                if (id.StartsWith("ACT_", StringComparison.Ordinal) || id.StartsWith("TRK_", StringComparison.Ordinal)
                    || id.StartsWith("WIN_", StringComparison.Ordinal) || id.StartsWith("V5_", StringComparison.Ordinal)
                    || id.StartsWith("user.actor.", StringComparison.Ordinal) || IsGroundPiece(piece)) return true;
            }
            else if (IsWalkableTerrainName(col.gameObject.name)) return true;
            var wb = col.bounds;
            return wb.extents.sqrMagnitude < 1e-9f || wb.size.y < 0.004f * scaleY || (dynamicCheck && wb.min.y > actorWorldY + 0.18f * scaleY);
        }

        static bool IsWalkableTerrainName(string n) => !string.IsNullOrEmpty(n) && (
            n.StartsWith("Walk_", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Sand", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("Grass", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Foam", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("Plank", StringComparison.OrdinalIgnoreCase) || n.Equals("Boardwalk", StringComparison.OrdinalIgnoreCase)
            || n.Equals("Road", StringComparison.OrdinalIgnoreCase) || n.Equals("Platform", StringComparison.OrdinalIgnoreCase)
            || n.Equals("Deck", StringComparison.OrdinalIgnoreCase) || n.Equals("MainDeck", StringComparison.OrdinalIgnoreCase)
            || n.Equals("Tabletop", StringComparison.OrdinalIgnoreCase) || n.Equals("Floor", StringComparison.OrdinalIgnoreCase)
            || n.Equals("Ground", StringComparison.OrdinalIgnoreCase) || n.Equals("StageGround", StringComparison.OrdinalIgnoreCase)
            || n.Equals("Pavement", StringComparison.OrdinalIgnoreCase));

        static Bounds LocalBounds(Collider col, Transform space)
        {
            var b = col.bounds;
            if (space == null) return b;
            Vector3 c = b.center, e = b.extents;
            var r = new Bounds(space.InverseTransformPoint(c), Vector3.zero);
            for (int i = 0; i < 8; i++)
                r.Encapsulate(space.InverseTransformPoint(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z)));
            return r;
        }

        static void GetWalkBounds(Transform space, Vector3 start, Vector3 goal, V5.V5AtollJellyCase atoll,
            out float minX, out float maxX, out float minZ, out float maxZ)
        {
            if (atoll != null && atoll.WalkColliderCount > 0)
            {
                Bounds b = LocalBounds(atoll.WalkColliderAt(0), space);
                for (int i = 1; i < atoll.WalkColliderCount; i++) if (atoll.WalkColliderAt(i) is { } wc) b.Encapsulate(LocalBounds(wc, space));
                minX = b.min.x - 0.04f; maxX = b.max.x + 0.04f; minZ = b.min.z - 0.04f; maxZ = b.max.z + 0.04f;
                return;
            }
            if (TryGetWalkBoxBounds(space, out float wx0, out float wx1, out float wz0, out float wz1))
            {
                minX = Mathf.Min(wx0, start.x, goal.x); maxX = Mathf.Max(wx1, start.x, goal.x);
                minZ = Mathf.Min(wz0, start.z, goal.z); maxZ = Mathf.Max(wz1, start.z, goal.z);
                return;
            }
            minX = Mathf.Min(start.x, goal.x) - 0.35f; maxX = Mathf.Max(start.x, goal.x) + 0.35f;
            minZ = Mathf.Min(start.z, goal.z) - 0.35f; maxZ = Mathf.Max(start.z, goal.z) + 0.35f;
        }

        static bool TryGetWalkBoxBounds(Transform space, out float minX, out float maxX, out float minZ, out float maxZ)
        {
            minX = maxX = minZ = maxZ = 0f;
            var go = GameObject.Find("Stage/ProjectPreview/Deck");
            if (go == null || !go.activeInHierarchy) go = GameObject.Find("Stage/SP01Root/SP01Static/Tabletop");
            var box = go != null ? go.GetComponent<BoxCollider>() : null;
            if (box == null || space == null || box.bounds.extents.sqrMagnitude < 1e-8f) return false;
            Bounds lb = LocalBounds(box, space);
            minX = lb.min.x + 0.04f; maxX = lb.max.x - 0.04f; minZ = lb.min.z + 0.04f; maxZ = lb.max.z - 0.04f;
            return maxX > minX && maxZ > minZ;
        }
    }
}
