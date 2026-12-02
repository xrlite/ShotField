using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// TabletopProxyDresser 的第二半：片场陈设。
    /// 目的只有一个 —— 台面中间不能空。一组机位/灯架/轨道/背景板，把"一张白盘子"变成
    /// "一个正在布光的微缩片场"，而且这些件天生是深色，白盘上对比 ≥4:1，不会被过曝吃掉。
    /// 尺寸一律本地单位（1 = 5 cm），与 TabletopSetComposer.Sets 的单位纪律一致。
    /// </summary>
    public static partial class TabletopProxyDresser
    {
        private static readonly Color Ink = new Color32(22, 20, 19, 255);     // L*≈8
        private static readonly Color Slate = new Color32(50, 54, 59, 255);   // L*≈23
        private static readonly Color Steel = new Color32(104, 108, 114, 255);// L*≈45
        private static readonly Color Wood = new Color32(72, 48, 32, 255);    // L*≈22
        private static readonly Color Brass = new Color32(198, 162, 86, 255); // 唯一金点

        private static void DressFilmCrew(Transform root)
        {
            // 2026-12-01 修：原来挂在 MiniSet_Living 下，而首屏 scope=Neutral 会把整套 living 关掉
            // （设备日志实测 [Scope] scope=Neutral），结果「挂上去也看不见」——dev.16 首屏只剩两个小人。
            // 现改挂沙盘根，由 FilmSetScopeKeeper 按 Neutral/Interior 自己开关。
            if (root.Find("FilmSetDressing") != null) return;

            var s = new GameObject("FilmSetDressing").transform;
            s.SetParent(root, false);
            s.localPosition = Vector3.up * (0.008f / root.lossyScale.y);

            BuildCamera(s, new Vector3(Cx - 3.3f, 0f, Cz - 3.1f), 130f);
            BuildLamp(s, new Vector3(Cx + 3.1f, 0f, Cz - 2.3f), -142f);
            BuildLamp(s, new Vector3(Cx - 3.5f, 0f, Cz + 2.3f), 42f);
            BuildTrack(s, new Vector3(Cx, 0.003f, Cz - 3.9f));
            Piece(s, "Set_Backdrop", PrimitiveType.Cube, new Vector3(3.7f, 2.2f, 0.09f),
                new Vector3(Cx + 0.3f, 1.10f, Cz + 3.7f), Ink);
            BuildSlate(s, new Vector3(Cx - 1.7f, 0f, Cz + 2.0f));
            BuildChair(s, new Vector3(Cx - 3.9f, 0f, Cz + 0.7f), 78f);
            BuildBoom(s, new Vector3(Cx + 2.1f, 0f, Cz + 1.3f));
            Piece(s, "Set_CrateA", PrimitiveType.Cube, new Vector3(0.50f, 0.36f, 0.38f),
                new Vector3(Cx + 2.6f, 0.18f, Cz + 2.4f), Wood);
            Piece(s, "Set_CrateB", PrimitiveType.Cube, new Vector3(0.42f, 0.28f, 0.32f),
                new Vector3(Cx + 2.6f, 0.50f, Cz + 2.4f), Wood, 18f);
            Cylinder(s, "Set_CableReel", 0.42f, 0.11f, new Vector3(Cx - 1.2f, 0.21f, Cz - 1.5f), Steel, 90f);

            // 守卫必须挂在**常驻**节点上：被它自己关掉的对象收不到 LateUpdate，否则一关就再也开不回来。
            var keeperGo = new GameObject("FilmSetScopeKeeper");
            keeperGo.transform.SetParent(root, false);
            keeperGo.AddComponent<FilmSetScopeKeeper>().target = s.gameObject;
        }

        /// <summary>
        /// 让片场陈设跟着主题走：Neutral / Interior 显示，Space / Cloud / Street 让位。
        /// 挂成组件而不是在 SetScope 里加分支 —— 不动别人的核心切换逻辑。
        /// </summary>
        private sealed class FilmSetScopeKeeper : MonoBehaviour
        {
            public GameObject target;
            private TabletopSetComposer _composer;
            private int _last = -1;

            private void LateUpdate()
            {
                if (target == null) return;
                if (_composer == null) _composer = Object.FindAnyObjectByType<TabletopSetComposer>();
                if (_composer == null) return;
                int s = (int)_composer.CurrentScope;
                bool want = _composer.CurrentScope == TabletopScope.Neutral
                         || _composer.CurrentScope == TabletopScope.Interior;
                if (s == _last && target.activeSelf == want) return;
                _last = s;
                target.SetActive(want);
            }
        }

        private static void BuildCamera(Transform p, Vector3 at, float yaw)
        {
            var g = Group(p, "Set_Camera", at, yaw);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f * Mathf.Deg2Rad;
                var leg = Piece(g, "Leg" + i, PrimitiveType.Cube, new Vector3(0.05f, 1.02f, 0.05f),
                    new Vector3(Mathf.Cos(a) * 0.19f, 0.51f, Mathf.Sin(a) * 0.19f), Slate);
                leg.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 9f, 0f, -Mathf.Cos(a) * 9f);
            }
            Piece(g, "Body", PrimitiveType.Cube, new Vector3(0.40f, 0.26f, 0.30f), new Vector3(0f, 1.14f, 0f), Ink);
            Piece(g, "Mag", PrimitiveType.Cube, new Vector3(0.16f, 0.14f, 0.16f), new Vector3(0.20f, 1.24f, 0f), Steel);
            Cylinder(g, "Lens", 0.15f, 0.20f, new Vector3(0f, 1.14f, 0.22f), Ink, 90f);
            Cylinder(g, "MatteBox", 0.13f, 0.03f, new Vector3(0.02f, 1.26f, 0.26f), Brass, 0f);
        }

        private static void BuildLamp(Transform p, Vector3 at, float yaw)
        {
            var g = Group(p, "Set_Lamp", at, yaw);
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f + 30f) * Mathf.Deg2Rad;
                var leg = Piece(g, "Feet" + i, PrimitiveType.Cube, new Vector3(0.04f, 0.70f, 0.04f),
                    new Vector3(Mathf.Cos(a) * 0.16f, 0.35f, Mathf.Sin(a) * 0.16f), Slate);
                leg.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 12f, 0f, -Mathf.Cos(a) * 12f);
            }
            Cylinder(g, "Pole", 0.055f, 1.45f, new Vector3(0f, 1.42f, 0f), Steel, 0f);
            var head = Group(g, "Head", new Vector3(0f, 2.10f, 0.14f), 0f);
            head.localRotation = Quaternion.Euler(28f, 0f, 0f);
            Cylinder(head, "Shade", 0.46f, 0.16f, Vector3.zero, Ink, 90f);
            Cylinder(head, "Bulb", 0.30f, 0.02f, new Vector3(0f, 0f, 0.10f), Brass, 90f);
        }

        private static void BuildTrack(Transform p, Vector3 at)
        {
            var g = Group(p, "Set_Track", at, 0f);
            Piece(g, "RailA", PrimitiveType.Cube, new Vector3(4.0f, 0.045f, 0.055f), new Vector3(0f, 0.022f, -0.16f), Steel);
            Piece(g, "RailB", PrimitiveType.Cube, new Vector3(4.0f, 0.045f, 0.055f), new Vector3(0f, 0.022f, 0.16f), Steel);
            Piece(g, "Sleeper", PrimitiveType.Cube, new Vector3(3.8f, 0.03f, 0.34f), new Vector3(0f, 0.012f, 0f), Slate);
            Piece(g, "Dolly", PrimitiveType.Cube, new Vector3(0.34f, 0.16f, 0.30f), new Vector3(1.30f, 0.12f, 0f), Ink);
        }

        private static void BuildSlate(Transform p, Vector3 at)
        {
            var g = Group(p, "Set_Slate", at, 24f);
            Piece(g, "Board", PrimitiveType.Cube, new Vector3(0.34f, 0.24f, 0.045f), new Vector3(0f, 0.62f, 0f), Ink);
            Piece(g, "Bar", PrimitiveType.Cube, new Vector3(0.34f, 0.035f, 0.05f), new Vector3(0f, 0.70f, 0.005f), Brass);
            Piece(g, "Stick", PrimitiveType.Cube, new Vector3(0.035f, 0.52f, 0.035f), new Vector3(0f, 0.26f, 0f), Wood);
        }

        private static void BuildChair(Transform p, Vector3 at, float yaw)
        {
            var g = Group(p, "Set_Chair", at, yaw);
            Piece(g, "Seat", PrimitiveType.Cube, new Vector3(0.34f, 0.045f, 0.32f), new Vector3(0f, 0.52f, 0f), Wood);
            Piece(g, "Back", PrimitiveType.Cube, new Vector3(0.34f, 0.30f, 0.045f), new Vector3(0f, 0.70f, -0.16f), Wood);
            Piece(g, "Cushion", PrimitiveType.Cube, new Vector3(0.30f, 0.05f, 0.28f), new Vector3(0f, 0.56f, 0f), SetTextile);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i % 2 == 0) ? -0.13f : 0.13f;
                float sz = (i < 2) ? -0.13f : 0.13f;
                Piece(g, "Leg" + i, PrimitiveType.Cube, new Vector3(0.032f, 0.52f, 0.032f), new Vector3(sx, 0.26f, sz), Slate);
            }
        }

        private static void BuildBoom(Transform p, Vector3 at)
        {
            var g = Group(p, "Set_Boom", at, -34f);
            Piece(g, "Mast", PrimitiveType.Cube, new Vector3(0.06f, 1.70f, 0.06f), new Vector3(0f, 0.85f, 0f), Steel);
            var arm = Piece(g, "Arm", PrimitiveType.Cube, new Vector3(1.70f, 0.05f, 0.05f), new Vector3(0.78f, 1.62f, 0f), Steel);
            arm.transform.localRotation = Quaternion.Euler(0f, 0f, -12f);
            Cylinder(g, "Mic", 0.10f, 0.10f, new Vector3(1.55f, 1.42f, 0f), Ink, 0f);
        }

        // ── 基元 ──

        private static Transform Group(Transform parent, string name, Vector3 pos, float yaw)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.localPosition = pos;
            g.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return g;
        }

        private static GameObject Piece(Transform parent, string name, PrimitiveType type, Vector3 size,
            Vector3 pos, Color color, float rotY = 0f)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            go.transform.localScale = size;
            Tint(go.GetComponent<Renderer>(), color);
            return go;
        }

        /// <summary>D = 直径、H = 厚/长；axisDeg=0 竖放（轴 Y），=90 躺平（轴 Z）。</summary>
        private static GameObject Cylinder(Transform parent, string name, float d, float h,
            Vector3 pos, Color color, float axisDeg)
        {
            var go = Piece(parent, name, PrimitiveType.Cylinder, new Vector3(d, h * 0.5f, d), pos, color);
            go.transform.localRotation = Quaternion.Euler(axisDeg, 0f, 0f);
            return go;
        }
    }
}
