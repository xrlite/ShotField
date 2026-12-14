// 补身体：给「只有 1:1 真身、沙盘侧没有对应物」的实体生成沙盘代理。
//
// 现状（2026-12-11 实测）：both=0。三件便利店道具真身在 Stage/EnvStore/FullScale 下且
// activeInHierarchy=false，沙盘里既看不见也点不到，于是「沙盘与 1:1 是同一个东西」
// 在场景里无法成立——不是数据对不上，是另一侧根本没有身体。
//
// 本层只补「身体」：克隆真身 → 去掉行为脚本/碰撞/灯/音源 → 缩到 1:25 → 摆到同一基准位，
// 名字用 TabletopProxy_<别名>，注册表按前缀自动挂到同一实体 id 下（LinkProxyViews）。
// 交互仍走 Sp01Piece + Sp01PointerInput，落盘仍走 ProjectDoc，不新增契约。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    public static partial class Sp01EntityRegistry
    {
        /// <summary>沙盘代理相对 1:1 真身的缩放（1:25，与 1:20 沙盘同一量级）。</summary>
        public const float MirrorScale = 0.04f;

        /// <summary>为「有真身但没沙盘身体」的实体补代理。返回新建数量。只在启动时调一次。</summary>
        public static int SpawnMissingMirrors()
        {
            if (!Sp01Projects.Example) return 0;
            Rebuild();
            var stage = Stage;
            if (stage == null) return 0;

            var root = stage.Find("SP01Root");
            var parent = root != null ? root : stage;
            var snapshot = new List<Sp01Entity>(_all);
            int n = 0;
            for (int i = 0; i < snapshot.Count; i++)
            {
                var e = snapshot[i];
                if (e == null || !e.HasAuthority || e.HasMirror) continue;
                if (e.kind != Sp01EntityKind.Prop && e.kind != Sp01EntityKind.Actor) continue;

                var src = e.authority;
                // 只补「1:1 片场未铺开的一侧」（Stage/EnvStore/FullScale 下）：沙盘里已有的物件不克隆。
                if (src.gameObject.activeInHierarchy) continue;
                if (!UnderFullScale(src)) continue;
                if (BuildMirror(e, src, parent)) n++;
            }
            if (n > 0) Rebuild();
            Debug.Log($"[SP01REG] mirrors spawned={n} both={(n > 0 ? "see report" : "0")}");
            return n;
        }

        /// <summary>真身是否挂在 1:1 片场（Stage/EnvStore/FullScale）下——只给这一侧补沙盘身体。</summary>
        static bool UnderFullScale(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.name == "FullScale") return true;
            return false;
        }

        static bool BuildMirror(Sp01Entity e, Transform src, Transform parent)
        {
            var go = Object.Instantiate(src.gameObject, parent, false);
            if (go == null) return false;

            go.name = "TabletopProxy_" + e.Alias;
            go.SetActive(true);

            // 身体只要网格与材质：行为脚本会把克隆体当成第二个真身，必须剥掉。
            // 顺序有依赖：ScenePropGrab → XRGrabInteractable → Rigidbody（后两者是 RequireComponent 关系），
            // 反过来删会报 “Can't remove ... because ... depends on it”。
            var behaviours = go.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                var b = behaviours[i];
                if (b == null) continue;
                if (b.GetType().Name == "XRGrabInteractable") continue;
                Object.DestroyImmediate(b);
            }
            behaviours = go.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                var b = behaviours[i];
                if (b != null && b.GetType().Name == "XRGrabInteractable") Object.DestroyImmediate(b);
            }
            var colliders = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++) Object.DestroyImmediate(colliders[i]);
            var bodies = go.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < bodies.Length; i++) Object.DestroyImmediate(bodies[i]);
            var lights = go.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++) Object.DestroyImmediate(lights[i]);
            var audios = go.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < audios.Length; i++) Object.DestroyImmediate(audios[i]);

            go.transform.position = src.position;
            go.transform.rotation = src.rotation;
            go.transform.localScale = Vector3.one * MirrorScale;

            AddHitBox(go);
            var piece = go.AddComponent<Sp01Piece>();
            piece.pieceId = e.Alias;
            return true;
        }

        /// <summary>按渲染包围盒补一个 BoxCollider，保证沙盘侧可点可拖（原点不在几何中心）。</summary>
        static void AddHitBox(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            var b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

            var box = go.AddComponent<BoxCollider>();
            var t = go.transform;
            box.center = t.InverseTransformPoint(b.center);
            Vector3 size = t.InverseTransformVector(b.size);
            box.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        }
    }
}
