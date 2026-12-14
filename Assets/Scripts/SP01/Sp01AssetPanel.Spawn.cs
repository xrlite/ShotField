// 素材库面板的生成链路：详情卡「放入场景」、桌面拖出、设备端拖出。
// 三条路都落到 Sp01WorldItem.Spawn + Sp01WorldPlacement.Land，与工具条命令页同一套摆位与存档；
// 拖出的预览件不存档、不进撤销，松手才落盘（由输入层负责）。

using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01AssetPanel
    {
        /// <summary>详情卡「放入场景」：把当前选中条目放进沙盘，走 Sp01WorldTools 的同一套链路。</summary>
        public string PlaceSelected()
        {
            var all = Sp01AssetCatalog.All;
            if (m_Selected < 0 || m_Selected >= all.Count) return "素材库：先点选一个素材";
            var tools = FindAnyObjectByType<Sp01WorldTools>();
            if (tools == null) return "素材库：工具未就绪";
            return tools.SpawnFromCatalog(all[m_Selected].id);
        }

        /// <summary>桌面拖出：在屏幕指针处生成预览件（不存档、不进撤销），交给输入层继续拖动。</summary>
        public Sp01Piece SpawnForDrag(string pieceId, Vector2 screen)
        {
            var e = EntryOf(pieceId);
            if (e == null) return null;
            var obj = SpawnEntry(e);
            if (obj == null) return null;
            var cam = Camera.main;
            if (cam != null)
            {
                var ray = cam.ScreenPointToRay(screen);
                var plane = new Plane(Vector3.up, obj.transform.position);
                if (plane.Raycast(ray, out float d)) obj.transform.position = ray.GetPoint(d);
            }
            Sp01WorldPlacement.Land(obj, FindObjectsByType<Sp01WorldItem>());
            return obj.GetComponent<Sp01Piece>();
        }

        /// <summary>设备端拖出：空间输入给的是世界坐标，直接在指针处生成预览件。</summary>
        public Sp01Piece SpawnForDragAtWorld(string pieceId, Vector3 world)
        {
            var e = EntryOf(pieceId);
            if (e == null) return null;
            var obj = SpawnEntry(e);
            if (obj == null) return null;
            obj.transform.position = world;
            Sp01WorldPlacement.Land(obj, FindObjectsByType<Sp01WorldItem>());
            return obj.GetComponent<Sp01Piece>();
        }

        /// <summary>ACT_ASSET_&lt;序号&gt; → 统一目录第 N 条（序号是目录序号，不是网格位置，过滤后也不串号）。</summary>
        static Sp01AssetEntry EntryOf(string pieceId)
        {
            if (string.IsNullOrEmpty(pieceId) || !pieceId.StartsWith("ACT_ASSET_")) return null;
            int idx;
            if (!int.TryParse(pieceId.Substring(10), out idx)) return null;
            var all = Sp01AssetCatalog.All;
            return idx >= 0 && idx < all.Count ? all[idx] : null;
        }

        static Sp01WorldItem SpawnEntry(Sp01AssetEntry e)
        {
            var items = FindObjectsByType<Sp01WorldItem>();
            string source = e.sourceKind == "prefab" ? e.id : e.sourceKey;
            string kind = e.rigged ? "actor" : "prop";
            return Sp01WorldItem.Spawn(source, "user." + kind + "." + System.Guid.NewGuid().ToString("N"),
                                       e.displayName + "·" + (items.Length + 1));
        }
    }
}
