// 素材库缩略图：把目录条目离屏渲染成一张 128×128 的真实画面。
//
// 为什么是「真实渲染」而不是占位色块：素材库的作用是让导演一眼认出东西，
// 占位色块等于让用户盲选。官方也要求素材库用真实缩略图。
//
// 做法：克隆条目对应的资产（预制体或场景里的 source 子树）到远端隐藏根，
//   用一台常闭相机 + 临时平行光渲染到 RenderTexture，读回 Texture2D 后立刻销毁克隆体。
//   克隆体上的 Sp01Piece 会被摘掉，避免被指针拾取或进实体注册表。
//
// GLB（AI 生成 / 外部导入）没有可克隆的预制体，只能真导入一次再渲染：
//   导入是异步的，所以 RenderGlb 走回调，渲染完同样立刻销毁。
//
// 边界：只做渲染与销毁，不写盘、不进项目存档、不留常驻对象（相机与 RT 是静态复用）。

using UnityEngine;

namespace ShotField.SP01
{
    public static class Sp01ThumbRenderer
    {
        const int kSize = 128;
        static UnityEngine.Camera s_Cam;
        static RenderTexture s_Rt;
        static Transform s_Hidden;

        /// <summary>渲染一张缩略图；失败返回 null（调用方保留文字按钮即可）。</summary>
        public static Texture2D Render(string catalogId)
        {
            var e = Sp01AssetCatalog.Find(catalogId);
            if (e == null) return null;
            EnsureRig();
            var clone = Clone(e);
            return clone == null ? null : RenderClone(clone);
        }

        /// <summary>GLB 缩略图：真导入一次 → 渲染 → 销毁。导入失败回 null。</summary>
        public static void RenderGlb(string glbPath, System.Action<Texture2D> done)
        {
            EnsureRig();
            var holder = new GameObject("ThumbGlb");
            holder.transform.SetParent(s_Hidden, false);
            ShotField.RuntimeUI.RuntimeGltfImporter.ImportAsync(glbPath, holder.transform, Vector3.zero,
                model =>
                {
                    // 导入器把模型钉在世界原点；缩略图台在远端，接地到台子原点再渲染。
                    ShotField.RuntimeUI.RuntimeGltfImporter.SnapToParentOrigin(model);
                    done?.Invoke(RenderClone(holder));
                },
                ex => { Object.Destroy(holder); done?.Invoke(null); },
                0.5f, "sp01_thumb");
        }

        static Texture2D RenderClone(GameObject clone)
        {
            if (clone.transform.parent != s_Hidden) clone.transform.SetParent(s_Hidden, false);
            StripPieces(clone);

            var renderers = clone.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) { Object.Destroy(clone); return null; }
            var b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

            float radius = Mathf.Max(b.extents.magnitude, 0.001f);
            float dist = radius / Mathf.Sin(20f * Mathf.Deg2Rad);
            s_Cam.fieldOfView = 40f;
            s_Cam.transform.position = b.center + new Vector3(0.55f, 0.45f, -1f).normalized * dist;
            s_Cam.transform.LookAt(b.center);

            var lightGo = new GameObject("ThumbLight");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.4f;
            light.shadows = LightShadows.None;
            lightGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

            var prev = RenderTexture.active;
            Texture2D tex = null;
            try
            {
                s_Cam.targetTexture = s_Rt;
                s_Cam.Render();
                RenderTexture.active = s_Rt;
                tex = new Texture2D(kSize, kSize, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0f, 0f, kSize, kSize), 0, 0);
                tex.Apply(false);
            }
            finally
            {
                RenderTexture.active = prev == s_Rt ? null : prev;
                s_Cam.targetTexture = null;
            }

            Object.Destroy(lightGo);
            Object.Destroy(clone);
            return tex;
        }

        static void EnsureRig()
        {
            if (s_Hidden == null)
            {
                var root = new GameObject("[Sp01ThumbStage]");
                root.transform.position = new Vector3(0f, -200f, 0f);
                s_Hidden = root.transform;
            }
            if (s_Cam == null)
            {
                var go = new GameObject("[Sp01ThumbCam]");
                go.transform.SetParent(s_Hidden, false);
                s_Cam = go.AddComponent<UnityEngine.Camera>();
                s_Cam.enabled = false;
                s_Cam.clearFlags = CameraClearFlags.SolidColor;
                s_Cam.backgroundColor = new Color(0.16f, 0.17f, 0.19f, 1f);
                s_Cam.nearClipPlane = 0.01f;
                s_Cam.farClipPlane = 200f;
            }
            if (s_Rt == null)
            {
                s_Rt = new RenderTexture(kSize, kSize, 16);
                s_Rt.Create();
            }
        }

        static GameObject Clone(Sp01AssetEntry e)
        {
            if (e.sourceKind == "prefab")
            {
                var lib = Resources.Load<Sp01LegacyLibrary>("Sp01LegacyLibrary");
                var prefab = lib != null ? lib.Find(e.id.Length > 5 ? e.id.Substring(5) : "") : null;
                return prefab != null ? Object.Instantiate(prefab) : null;
            }
            if (V5.V5OutdoorKit.Contains(e.sourceKey))
            {
                var thumbnail = new GameObject("OutdoorPreview");
                V5.V5OutdoorKit.Attach(thumbnail, e.sourceKey);
                return thumbnail;
            }
            var root = Sp01WorldItem.SourceRoot(e.sourceKey);
            return root != null ? Object.Instantiate(root.gameObject) : null;
        }

        static void StripPieces(GameObject clone)
        {
            var pieces = clone.GetComponentsInChildren<Sp01Piece>(true);
            for (int i = 0; i < pieces.Length; i++)
                if (pieces[i] != null) Object.Destroy(pieces[i]);
        }
    }
}
