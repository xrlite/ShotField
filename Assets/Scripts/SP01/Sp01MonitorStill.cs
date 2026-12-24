// 审片静帧：把拍摄机的当前画面抓成一张 Texture2D，铺进监视器卡面。
// 为什么不用 RenderTexture 直播：Sp01MonitorFeed 注释写明 RT→动态纹理在 6.3.0 设备端不可用；
// 而审片看的是「这一条已经拍好的东西」，静帧在语义上本来就更对，也省掉每帧一次读回。
// 用 RawImage 而不是 3D Quad：卡内容区是像素坐标（760x470），3D Quad 的米制尺寸会被卡根 0.001 缩放吃掉。
// 边界：只读拍摄机一帧并还原它的 targetTexture，不写任何业务状态。

using UnityEngine;
using UnityEngine.UI;
using ShotField.Core;

namespace ShotField.SP01
{
    internal static class Sp01MonitorStill
    {
        static int kW => V5.V5ProductionAspectAndDeliver.PreviewSize(Application.isMobilePlatform ? 384 : 1024).x;
        static int kH => V5.V5ProductionAspectAndDeliver.PreviewSize(Application.isMobilePlatform ? 384 : 1024).y;


        static Texture2D s_Tex;
        static RenderTexture s_Rt;
        static UnityEngine.Camera inspectedCamera;

        // 0.2.4：监视器实际刷新计数（供性能对照：目标 12.5Hz / Editor 20Hz 的实测依据）。
        public static int ApplyCount { get; private set; }
        public static int RenderedCount { get; private set; }
        public static void ResetCounters() { ApplyCount = 0; RenderedCount = 0; }

        /// <summary>抓一帧铺到卡面；返回是否真的抓到了画面。</summary>
        public static bool Apply(RectTransform cardRoot)
        {
            if (cardRoot == null) return false;
            var cam = ShotCamera();
            if (cam == null) return false;
            ApplyCount++;

            var size = V5.V5ProductionAspectAndDeliver.Fit(656f, 368f);
            cam.aspect = V5.V5ProductionAspectAndDeliver.Aspect;
            if (s_Rt && (s_Rt.width != kW || s_Rt.height != kH))
            {
                s_Rt.Release();
                Object.Destroy(s_Rt);
                Object.Destroy(s_Tex);
                s_Rt = null;
                s_Tex = null;
            }
            if (s_Tex == null) s_Tex = new Texture2D(kW, kH, TextureFormat.RGBA32, false);
            if (s_Rt == null) { s_Rt = new RenderTexture(kW, kH, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); s_Rt.Create(); }

            var rt = s_Rt;
            var prev = cam.targetTexture;
            bool wasEnabled = cam.enabled;
            int prevMask = cam.cullingMask;

            // 顺序要紧：先把 targetTexture 绑到 RT，再点亮相机 —— 任何时刻它都不会画到眼睛上，
            // 收尾也要先关相机再解绑，否则解绑那一瞬它会接管主屏（本轮就是这么被污染的）。
            // 抓帧期间剔掉 UI 层：卡就横在拍摄机视野里，不剔就会把卡自己（连带场记字）拍进去。
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.cullingMask = prevMask & ~(1 << 5);
                if (Application.isMobilePlatform && inspectedCamera != cam)
                {
                    inspectedCamera = cam;
                    InspectView(cam);
                }
                // 语义色只影响这一次抓到的画面：换 → 渲染 → 还原，现场材质与肉眼观感都不动。
                SemanticCapture.Begin();
                try { cam.Render(); }
                finally { SemanticCapture.End(); }
                if (!Application.isEditor)
                {
                    RenderTexture.active = rt;
                    s_Tex.ReadPixels(new Rect(0, 0, kW, kH), 0, 0);
                    LiftExposure(s_Tex);
                    s_Tex.Apply();
                }
            }
            finally
            {
                RenderTexture.active = prevActive;
                cam.enabled = wasEnabled;
                cam.targetTexture = prev;
                cam.cullingMask = prevMask;
            }
            RenderedCount++;
            SafeFrame(cardRoot, size);
            bool mirrorX = cam.transform.lossyScale.x < 0f;
            // 设备端：RawImage 在 SDK 里不同步网格，画不出来，改走 quad + 动态纹理。
            if (Application.isMobilePlatform)
                return Sp01DeviceStill.Ensure(cardRoot, size, s_Tex, mirrorX) != null;
            var slot = cardRoot.Find("Still");
            if (slot == null)
            {
                var go = new GameObject("Still", typeof(RectTransform), typeof(RawImage));
                go.transform.SetParent(cardRoot, false);
                var rt2 = (RectTransform)go.transform;
                rt2.anchorMin = rt2.anchorMax = new Vector2(0.5f, 0.5f);
                rt2.anchoredPosition = Vector2.zero;
                rt2.sizeDelta = size;
                go.GetComponent<RawImage>().raycastTarget = false;
                slot = go.transform;
            }
            ((RectTransform)slot).sizeDelta = size;
            var rawImg = slot.GetComponent<RawImage>();
            rawImg.texture = Application.isEditor ? (Texture)rt : s_Tex;
            rawImg.uvRect = mirrorX ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f);
            // 插在 Bed 之后：Bed 是卡面底板，Still 必须压在它上面，但又要垫在文字层下面。
            slot.SetSiblingIndex(1);
            return true;
        }

        static byte[] s_LiftLut;

        // 0.2.2：设备端回看画面偏暗，用 256 字节查找表做温和伽马/增益抬升（替代逐像素 Pow，零额外开销）。
        internal static void LiftExposure(Texture2D tex)
        {
            if (tex == null) return;
            if (s_LiftLut == null)
            {
                s_LiftLut = new byte[256];
                for (int i = 0; i < 256; i++)
                    s_LiftLut[i] = (byte)Mathf.Clamp(Mathf.Pow(i / 255f, 0.72f) * 1.12f * 255f, 0f, 255f);
            }
            var px = tex.GetPixels32();
            var lut = s_LiftLut;
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                if (c.a == 0) continue;
                px[i] = new Color32(lut[c.r], lut[c.g], lut[c.b], c.a);
            }
            tex.SetPixels32(px);
        }

        // One probe per camera. Report geometry crossing the centre of the optical axis.
        static void SafeFrame(RectTransform root, Vector2 size)
        {
            // Guides are on the monitor's UI layer only. They never enter the output frame.
            for (int i = 0; i < 4; i++)
            {
                bool vertical = i < 2;
                string name = "SafeEdge" + i;
                var edge = root.Find(name);
                if (!edge)
                {
                    edge = Sp01RailGfx.Quad(name, root, Vector2.one, new Color(.83f,.87f,.92f,.45f), -1f);
                    edge.gameObject.layer = 5;
                }
                float offset = (i % 2 == 0 ? -1 : 1) * .45f;
                edge.localPosition = new Vector3(vertical ? size.x * offset : 0, vertical ? 0 : size.y * offset, -1);
                edge.localScale = new Vector3(vertical ? 1 : size.x * .9f, vertical ? size.y * .9f : 1, 1);
                edge.gameObject.SetActive(Sp01Session.Layout != Sp01WorkspaceHost.Mode.Review);
            }
        }

        static void InspectView(UnityEngine.Camera cam)
        {
            var ray = cam.ViewportPointToRay(new Vector3(.5f, .5f, 0f));
            var hits = new System.Collections.Generic.List<string>();
            foreach (var r in Object.FindObjectsByType<Renderer>())
            {
                if (!r.enabled || r.forceRenderingOff || (cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                if (!r.bounds.IntersectRay(ray, out float distance) || distance > 3f) continue;
                hits.Add($"{r.transform.parent?.name}/{r.name} {distance:F2}");
            }
            Debug.Log($"[SP01VIEW] origin={ray.origin} forward={ray.direction} bounds={string.Join(",", hits)}");
        }

        /// <summary>优先用监视器供料的拍摄机；其次场景里的"片中机"；都没有才自建兜底机位。</summary>
        /// <remarks>审片画面必须是"片子里的机位"，不是"观众看沙盘"—— 审片卡就横在观众与沙盘之间，
        /// 任何从观众侧朝沙盘拍的相机会把卡自己拍进去（本轮的黑帧+文字重影就是这么来的）。</remarks>
        static UnityEngine.Camera ShotCamera()
        {
            var rig = Object.FindAnyObjectByType<Sp01ShotRig>();
            if (rig && rig.filmCamera) return rig.filmCamera;
            var feed = Object.FindAnyObjectByType<Sp01MonitorFeed>();
            if (feed != null && feed.shotCamera != null) return feed.shotCamera;
            var main = UnityEngine.Camera.main;
            var all = Object.FindObjectsByType<UnityEngine.Camera>();
            UnityEngine.Camera spare = null;
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i];
                if (c == null || c == main || c == s_Fallback || !c.gameObject.activeInHierarchy) continue;
                var n = c.name;
                if (n.Contains("Film") || n.Contains("Shot")) return c;
                if (spare == null) spare = c;
            }
            return spare != null ? spare : FallbackCam();
        }

        static UnityEngine.Camera s_Fallback;

        /// <summary>兜底作品机：沙盘正面 0.62m 高、下俯 14°、38mm 视角。抓帧时临时点亮，抓完关掉。</summary>
        static UnityEngine.Camera FallbackCam()
        {
            if (s_Fallback != null) return s_Fallback;
            var go = new GameObject("[Sp01StillCam]");
            var c = go.AddComponent<UnityEngine.Camera>();
            c.fieldOfView = 38f;
            c.nearClipPlane = 0.02f;
            c.farClipPlane = 40f;
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.09f, 0.10f, 0.11f, 1f);
            go.transform.SetPositionAndRotation(new Vector3(0f, 0.62f, -1.85f), Quaternion.Euler(14f, 0f, 0f));
            c.enabled = false;
            s_Fallback = c;
            return c;
        }
    }
}
