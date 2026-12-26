using UnityEngine;

namespace ShotField.SP01
{
    // All placement calculations are in Stage coordinates, independent of display zoom.
    public static class Sp01WorldPlacement
    {
        const float Ground = .018f;
        static Bounds Local(Sp01WorldItem item)
        {
            var t = item.transform;
            var box = item.GetComponentInChildren<BoxCollider>();
            if (!box) return new Bounds(t.localPosition,Vector3.one*.1f);
            Matrix4x4 m = t.parent.worldToLocalMatrix * box.transform.localToWorldMatrix;
            var result = new Bounds(m.MultiplyPoint3x4(box.center),Vector3.zero);
            var half = box.size*.5f;
            for (int i=0;i<8;i++)
            {
                var corner = new Vector3((i&1)==0?-half.x:half.x,(i&2)==0?-half.y:half.y,(i&4)==0?-half.z:half.z);
                result.Encapsulate(m.MultiplyPoint3x4(box.center+corner));
            }
            return result;
        }
        public static void Land(Sp01WorldItem item, Sp01WorldItem[] all)
        {
            var t = item.transform;
            var pos = t.localPosition;
            float y = Ground;
            if (V5.V5AtollJellyCase.Instance is { } island)
            {
                var foot = island.WalkPoint(pos);
                if (item.Actor) { t.localPosition=foot; return; }
                y = Vector2.Distance(new Vector2(pos.x,pos.z),new Vector2(foot.x,foot.z)) < .015f
                    ? V5.V5AtollJellyCase.GroundTop : V5.V5AtollJellyCase.WaterTop;
            }
            if (item.Source != "ground")
                foreach (var obj in all)
                {
                    if (!obj || obj == item || obj.Source != "ground") continue;
                    var b = Local(obj);
                    if (pos.x >= b.min.x && pos.x <= b.max.x && pos.z >= b.min.z && pos.z <= b.max.z)
                        y = Mathf.Max(y, b.max.y);
                }
            pos.y += y - Local(item).min.y;
            t.localPosition = pos;
        }
        // Keep the requested pose when clear. Try nearby edges before leaving the work area.
        public static void MakeRoom(Sp01WorldItem item, Sp01WorldItem[] all)
        {
            var self = Local(item);
            var occupied = new System.Collections.Generic.List<Bounds>();
            var candidates = new System.Collections.Generic.List<Vector3> { Vector3.zero };
            foreach (var other in all)
            {
                if (!other || other == item || (other.Source=="ground") != (item.Source=="ground")) continue;
                var b = Local(other);
                b.Expand(new Vector3(.024f,0,.024f));
                occupied.Add(b);
                candidates.Add(Vector3.right * (b.max.x - self.min.x + .001f));
                candidates.Add(Vector3.left * (self.max.x - b.min.x + .001f));
                candidates.Add(Vector3.back * (self.max.z - b.min.z + .001f));
                candidates.Add(Vector3.forward * (b.max.z - self.min.z + .001f));
            }
            float best = float.PositiveInfinity;
            Vector3 shift = Vector3.zero;
            foreach (var d in candidates)
            {
                if (d.sqrMagnitude >= best) continue;
                var min = self.min + d;
                var max = self.max + d;
                bool clear = true;
                foreach (var b in occupied)
                    if (min.x < b.max.x && max.x > b.min.x && min.z < b.max.z && max.z > b.min.z)
                    { clear = false; break; }
                if (!clear) continue;
                best = d.sqrMagnitude;
                shift = d;
                if (best == 0) break;
            }
            item.transform.localPosition += shift;
        }

        public static void Place(Sp01WorldItem item, Sp01WorldItem[] all)
        {
            bool floor = item.Source == "ground", building = item.Source == "shop";
            var t = item.transform;
            if (building) t.localScale = Vector3.one * .46f;
            if (floor) t.localScale = new Vector3(1.3f,1,5f);
            var bounds = Local(item);
            var occupied = new System.Collections.Generic.List<Bounds>();
            foreach (var obj in all)
            {
                if (!obj || obj == item || floor != (obj.Source=="ground")) continue;
                var b = Local(obj);
                b.Expand(new Vector3(.025f,0,.025f));
                occupied.Add(b);
            }
            for (int i=0;i<=occupied.Count*64+64;i++)
            {
                float x = building ? -.94f-i*(bounds.size.x+.06f)
                    : floor ? -.28f-i*(bounds.size.x+.025f) : -.58f+(i%8)*.105f;
                float z = building ? -.12f : floor ? -.43f : -.39f-(i/8)*.12f;
                var p=new Vector3(x,Ground,z);
                var candidate=new Bounds(p,bounds.size);
                bool blocked=false;
                foreach (var b in occupied)
                    if (candidate.min.x<b.max.x && candidate.max.x>b.min.x &&
                        candidate.min.z<b.max.z && candidate.max.z>b.min.z) {blocked=true;break;}
                if (blocked) continue;
                t.localPosition=p;
                Land(item,all);
                ClampToTable(item);
                if (V5.V5OutdoorKit.Contains(item.Source)) V5.V5OutdoorKit.Land(item.GetComponent<Sp01Piece>());
                return;
            }
            t.localPosition=new Vector3(-1.6f-all.Length,Ground,0);
            ClampToTable(item);
        }

        /// <summary>桌面在 Stage 本地的水平范围；读不到有效包围盒时返回 false（不夹持）。</summary>
        static bool TryGetTable(out Rect rect)
        {
            rect = default;
            var go = GameObject.Find("Stage/SP01Root/SP01Static/Tabletop");
            if (go == null || !go.activeInHierarchy) go = GameObject.Find("Stage/ProjectPreview/Deck");
            var box = go != null ? go.GetComponent<BoxCollider>() : null;
            if (box == null) return false;
            var b = box.bounds;
            if (b.extents.sqrMagnitude < 1e-8f) return false;   // 退化盒不夹持，避免把物件吸到对角
            var stage = Sp01EntityRegistry.Stage;
            var lo = stage != null ? stage.InverseTransformPoint(b.min) : b.min;
            var hi = stage != null ? stage.InverseTransformPoint(b.max) : b.max;
            float minX = Mathf.Min(lo.x, hi.x), maxX = Mathf.Max(lo.x, hi.x);
            float minZ = Mathf.Min(lo.z, hi.z), maxZ = Mathf.Max(lo.z, hi.z);
            rect = new Rect(minX, minZ, maxX - minX, maxZ - minZ);
            return rect.width > 0.05f && rect.height > 0.05f;
        }

        /// <summary>把物件整体夹回桌面内。素材库落点原先只排格子不考虑尺寸，大件会整块伸出桌沿。</summary>
        public static void ClampToTable(Sp01WorldItem item)
        {
            if (item == null || item.Source == "ground" || item.Source == "shop") return;
            if (item.Actor && V5.V5AtollJellyCase.Instance is { } island)
            {
                item.transform.localPosition=island.WalkPoint(item.transform.localPosition);
                return;
            }
            if (!TryGetTable(out var table)) return;
            var t = item.transform;
            var pos = t.localPosition;
            var b = Local(item);
            const float Margin = .03f;
            float hx = b.size.x * .5f, hz = b.size.z * .5f;
            float minX = table.xMin + hx + Margin, maxX = table.xMax - hx - Margin;
            float minZ = table.yMin + hz + Margin, maxZ = table.yMax - hz - Margin;
            float offX = b.center.x - pos.x, offZ = b.center.z - pos.z;
            if (maxX > minX) pos.x = Mathf.Clamp(b.center.x, minX, maxX) - offX;
            if (maxZ > minZ) pos.z = Mathf.Clamp(b.center.z, minZ, maxZ) - offZ;
            t.localPosition = pos;
        }
    }
}
