using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 沙盘着装器（2026-12-01）：把台面上"几个胶囊"改成"一个正在拍摄的微缩片场"。
    ///
    /// 只做三件用户看得见的事，全部走 RuntimeInitializeOnLoadMethod，**场景文件零改动**：
    ///   1) 代理的 Capsule 占位体 → 7 头身人形，按身份上高饱和色（白盘上才读得出）；
    ///   2) 现有客厅套件各件 → 统一压到深色系（原暖白 0.84 与白盘 0.95 只差 1.2:1，等于隐形）；
    ///   3) 台面补一组片场陈设（机位/灯架/轨道/背景板/场记板/导演椅/摇臂/器材箱），见 .FilmSet.cs。
    ///
    /// 单位纪律：一切挂在 TabletopProxyRoot 下（localScale 0.05），所以本地 1 = 5 cm，
    /// 人身高 1.7 本地 = 8.5 cm。台面中心在本地 (GridCenterX, 0, GridCenterZ)，半径约 5.3 本地。
    /// 回滚：删掉本文件两个即恢复胶囊与白盘，不产生任何残留资产。
    /// </summary>
    public static partial class TabletopProxyDresser
    {
        // 演员色板：高饱和、互相可区分，且都与白盘拉开≥4:1（白盘 L*≈96）。
        private static readonly Color[] ActorPalette =
        {
            new Color32(190, 58, 52, 255),   // 砖红
            new Color32(42, 92, 172, 255),   // 靛蓝
            new Color32(206, 148, 36, 255),  // 赭黄
            new Color32(52, 132, 84, 255),   // 松绿
            new Color32(116, 78, 164, 255),  // 紫
            new Color32(48, 140, 150, 255),  // 青
        };

        private static readonly Color SetFloor = new Color32(34, 32, 31, 255);
        private static readonly Color SetWall = new Color32(127, 109, 91, 255);
        private static readonly Color SetTextile = new Color32(58, 82, 66, 255);  // 墨绿
        private static readonly Color SetPlant = new Color32(36, 74, 44, 255);
        private static readonly Color SetWood = new Color32(66, 44, 30, 255);

        private const float Cx = TabletopSetComposer.GridCenterX;   // 1.5
        private const float Cz = TabletopSetComposer.GridCenterZ;   // 0.5

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            var director = Object.FindAnyObjectByType<TabletopDirector>(FindObjectsInactive.Include);
            if (director == null || director.tabletopProxyRoot == null) return;
            var root = director.tabletopProxyRoot;
            DressActors(root);
            DressSet(root);
            DressFilmCrew(root);
            var hall = Object.FindAnyObjectByType<WarmHallVisualController>(FindObjectsInactive.Include);
            if (hall != null) DressTableRim(hall.transform.Find("DirectorTable"));
        }

        private static void DressTableRim(Transform table)
        {
            if (table == null) return;
            SetRimColor(table.Find("Table_IvorySlab"), new Color32(29, 25, 21, 255));
            SetRimColor(table.Find("Table_Inset"), new Color32(42, 38, 34, 255));
            SetRimColor(table.Find("Table_GoldFrame"), new Color32(45, 35, 22, 255));
        }

        private static void SetRimColor(Transform part, Color color)
        {
            if (part == null || !part.TryGetComponent<Renderer>(out var renderer)) return;
            var material = renderer.sharedMaterial;
            if (material == null) return;
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            if (material.HasProperty("_BaseColor")) block.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) block.SetColor("_Color", color);
            if (material.HasProperty("_EmissionColor")) block.SetColor("_EmissionColor", Color.black);
            if (material.HasProperty("_Smoothness")) block.SetFloat("_Smoothness", 0.10f);
            renderer.SetPropertyBlock(block);
        }

        /// <summary>胶囊 → 人形。ReplaceWith 内部会关掉原 Capsule 的 Renderer 与 Collider。</summary>
        private static void DressActors(Transform root)
        {
            var followers = root.GetComponentsInChildren<TabletopProxyFollower>(true);
            for (int i = 0; i < followers.Length; i++)
            {
                var proxy = followers[i].transform;
                var visual = proxy.GetComponent<TabletopProxyVisual>();
                if (visual == null) visual = proxy.gameObject.AddComponent<TabletopProxyVisual>();
                visual.kind = EntityKind.Person;
                visual.bodyColor = ActorPalette[i % ActorPalette.Length];
                visual.Rebuild();
                if (proxy.GetComponent<TabletopLivingActor>() == null)
                    proxy.gameObject.AddComponent<TabletopLivingActor>();
            }
        }

        /// <summary>现有客厅件压深。不删不改结构，只换 BaseColor —— 白盘上立刻有层次。</summary>
        private static void DressSet(Transform root)
        {
            var living = root.Find("MiniSet_Living");
            if (living == null) return;
            living.position += Vector3.up * 0.008f;
            var renderers = living.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                string n = r.gameObject.name;
                Color? c = null;
                if (n.Contains("Floor")) c = SetFloor;
                else if (n.Contains("Wall") || n.Contains("Door")) c = SetWall;
                else if (n.Contains("Plant")) c = SetPlant;
                else if (n.Contains("Sofa")) c = SetTextile;
                else if (n.Contains("Table") || n.Contains("Cabinet")) c = SetWood;
                if (c.HasValue) Tint(r, c.Value, c.Value == SetWall);
            }
            var floor = living.Find("MiniSet_Floor")?.GetComponent<Renderer>();
            var table = living.Find("MiniSet_CoffeeTable")?.GetComponent<Renderer>();
            if (floor != null && table != null)
                table.transform.position += Vector3.up * (floor.bounds.max.y - table.bounds.min.y);
        }

        /// <summary>只改 BaseColor，不新建材质 —— 场景里这些件本来就是一个件一份材质。</summary>
        private static void Tint(Renderer r, Color color, bool retainShadowDetail = false)
        {
            if (r == null) return;
            var mat = r.material;
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.22f);
            if (retainShadowDetail && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color.linear * 0.22f);
            }
        }
    }
}
