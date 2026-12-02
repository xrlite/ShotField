#if UNITY_EDITOR
using System.Text;
using ShotField.RuntimeUI;
using UnityEditor;
using UnityEngine;

namespace ShotField.EditorTools
{
    /// <summary>
    /// 静态场景（Edit Mode）一致性校准器：
    /// 1) 把沙盘代理在 Edit Mode 下也同步成 7 头身方块人（静态界面不再显示胶囊）；
    /// 2) 为桌子/沙发/柜子等家具补齐 BoxCollider，并检测修正穿入地面/桌面的陷地问题。
    /// </summary>
    public static class TabletopSceneIntegrityFixer
    {
        private static readonly Color[] Palette =
        {
            new Color32(190, 58, 52, 255),
            new Color32(42, 92, 172, 255),
            new Color32(206, 148, 36, 255),
            new Color32(52, 132, 84, 255),
            new Color32(116, 78, 164, 255),
            new Color32(48, 140, 150, 255),
        };

        [MenuItem("ShotField/Fix Tabletop Humanoids & Colliders")]
        public static string RunAuditAndFix()
        {
            var sb = new StringBuilder();
            int humanoids = FixEditModeHumanoids();
            int collidersAdded = 0;
            int lifted = 0;

            FixFurnitureRoot("MiniSet_Living", ref collidersAdded, ref lifted, useFloorBounds: true);
            FixFurnitureByKeywords(ref collidersAdded, ref lifted);

            sb.Append($"[IntegrityFixer] EditHumanoids={humanoids} CollidersAdded={collidersAdded} LiftedFromSink={lifted}");
            Debug.Log(sb.ToString());
            return sb.ToString();
        }

        private static int FixEditModeHumanoids()
        {
            var dir = Object.FindAnyObjectByType<TabletopDirector>(FindObjectsInactive.Include);
            if (dir == null || dir.tabletopProxyRoot == null) return 0;
            var followers = dir.tabletopProxyRoot.GetComponentsInChildren<TabletopProxyFollower>(true);
            for (int i = 0; i < followers.Length; i++)
            {
                var go = followers[i].gameObject;
                var visual = go.GetComponent<TabletopProxyVisual>() ?? go.AddComponent<TabletopProxyVisual>();
                visual.kind = EntityKind.Person;
                visual.bodyColor = Palette[i % Palette.Length];
                visual.Rebuild();
                EditorUtility.SetDirty(go);
            }
            return followers.Length;
        }

        private static void FixFurnitureRoot(string rootName, ref int collidersAdded, ref int lifted, bool useFloorBounds)
        {
            var dir = Object.FindAnyObjectByType<TabletopDirector>(FindObjectsInactive.Include);
            var root = dir != null && dir.tabletopProxyRoot != null ? dir.tabletopProxyRoot.Find(rootName) : null;
            if (root == null) return;

            float floorY = root.position.y;
            if (useFloorBounds)
            {
                var floor = root.Find("MiniSet_Floor");
                if (floor != null && floor.TryGetComponent<Renderer>(out var fr))
                    floorY = fr.bounds.max.y;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i).gameObject;
                if (child.name.Contains("Floor") || child.name.Contains("Wall") || child.name.Contains("Door")) continue;
                EnsureColliderAndGround(child, floorY, ref collidersAdded, ref lifted);
            }
        }

        private static void FixFurnitureByKeywords(ref int collidersAdded, ref int lifted)
        {
            string[] keywords = { "CoffeeTable", "Sofa", "arm_chair", "wooden_cabinet", "sofa_1", "DirectorTable" };
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                if (r == null) continue;
                string n = r.gameObject.name;
                bool match = false;
                for (int i = 0; i < keywords.Length; i++)
                    if (n.Contains(keywords[i])) { match = true; break; }
                if (!match) continue;
                if (r.transform.root.name == "TabletopAnchor") continue;
                EnsureColliderAndGround(r.gameObject, 0f, ref collidersAdded, ref lifted);
            }
        }

        private static void EnsureColliderAndGround(GameObject go, float groundY, ref int collidersAdded, ref int lifted)
        {
            if (go.GetComponent<Collider>() == null && go.GetComponentInChildren<Collider>() == null)
            {
                go.AddComponent<BoxCollider>();
                collidersAdded++;
                EditorUtility.SetDirty(go);
            }
            if (go.TryGetComponent<Renderer>(out var rend))
            {
                float minY = rend.bounds.min.y;
                if (minY < groundY - 0.005f)
                {
                    go.transform.position += Vector3.up * (groundY - minY);
                    lifted++;
                    EditorUtility.SetDirty(go);
                }
            }
        }
    }
}
#endif
