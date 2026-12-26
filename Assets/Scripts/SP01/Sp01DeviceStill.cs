// 设备端监视器画面。
//
// SDK 6.3.0 的 RawImage 只把材质与动态纹理绑到实体上，不同步网格（Image 才有网格同步），
// 世界空间 Canvas 里的 RawImage 在设备上画不出来。这里改走 SDK 的公开链路：
// 运行时 quad 网格 + SpatialAdapterRuntime.SyncMesh + RegisterDynamicTexture / UpdateMaterialDynamicTexture。
// 回看屏只登记纹理网格，不给普通卡片的 Canvas 或文字组件补登记。
// 一块屏复用一个 RGBA32 读回缓冲。构图台的 Texture2D 仍由调用方持有。

using ByteDance.PICO.SpatialAdapter;
using UnityEngine;

namespace ShotField.SP01
{
    internal sealed class Sp01DeviceStill : MonoBehaviour
    {
        const float kFront = -0.5f;   // 观众在卡的 -z 侧：画面压在卡面之前

        MeshFilter m_Filter;
        Material m_Mat;
        int m_WaitFrames = 300;
        bool m_Pushed;
        internal bool HasImage => m_Pushed;
        bool m_MirrorX;
        Vector2 m_Size;
        int m_TextureId = -1;
        int m_PushCount;
        Texture2D m_Readback;

        // 0.2.4：资源生命周期计数（供性能对照与设备端取证；SDK 6.3 无原地刷新 API，内容刷新必须重建纹理资源）。
        public static int RegisterCount { get; private set; }
        public static int UpdateCount { get; private set; }
        public static int RemoveCount { get; private set; }
        public static int FailureCount { get; private set; }
        internal static double LastReadSeconds { get; private set; }
        internal static double LastPushSeconds { get; private set; }
        internal static double LastRegisterSeconds { get; private set; }
        public static void ResetCounters() { RegisterCount = 0; UpdateCount = 0; RemoveCount = 0; FailureCount = 0; }

        void ReleaseBinding()
        {
            if (m_TextureId < 0) return;
            SpatialAdapterRuntime.RemoveTextureResource(m_TextureId);
            RemoveCount++;
            m_TextureId = -1;
            m_Pushed = false;
        }

        void OnDisable()
        {
            // Release only our backend handle here. The desk keeps its own CPU texture.
            if (m_TextureId < 0) return;
            ReleaseBinding();
            Debug.Log($"[SP01STILL] hidden n={m_PushCount} reg={RegisterCount} upd={UpdateCount} rem={RemoveCount} fail={FailureCount} view={transform.parent?.name}");
        }

        void OnDestroy()
        {
            ReleaseBinding();
            if (m_Readback != null) Destroy(m_Readback);
            if (m_Filter != null && m_Filter.sharedMesh != null) Destroy(m_Filter.sharedMesh);
            if (m_Mat != null) Destroy(m_Mat);
        }

        // Caller keeps the camera's temporary render target active only for the readback.
        public static bool Capture(RectTransform cardRoot, Vector2 sizePx, Vector2Int pixels, bool mirrorX)
        {
            if (!cardRoot || !cardRoot.gameObject.activeInHierarchy || !RenderTexture.active) return false;
            var still = Ensure(cardRoot, sizePx, mirrorX);
            if (still == null) return false;
            var previous = still.m_Readback;
            bool resize = !previous || previous.width != pixels.x || previous.height != pixels.y;
            var buffer = resize ? new Texture2D(pixels.x, pixels.y, TextureFormat.RGBA32, false) : previous;
            bool bound = false;
            try
            {
                double start = Time.realtimeSinceStartupAsDouble;
                buffer.ReadPixels(new Rect(0, 0, pixels.x, pixels.y), 0, 0, false);
                Sp01MonitorStill.LiftExposure(buffer);
                buffer.Apply(false);
                double read = Time.realtimeSinceStartupAsDouble;
                bound = still.Push(buffer);
                LastReadSeconds = read - start;
                LastPushSeconds = Time.realtimeSinceStartupAsDouble - read;
                if (bound) still.m_Readback = buffer;
                return bound;
            }
            finally
            {
                // Push replaces the backend binding before the corresponding Unity object is destroyed.
                if (resize && bound && previous != null) Destroy(previous);
                if (resize && !bound) Destroy(buffer);
            }
        }

        static Sp01DeviceStill Ensure(RectTransform cardRoot, Vector2 sizePx, bool mirrorX)
        {
            var still = cardRoot.GetComponentInChildren<Sp01DeviceStill>(true);
            if (still == null)
            {
                var baseMat = Resources.Load<Material>("UI/MonitorUnlit");
                if (baseMat == null) return null;
                bool review = Sp01Session.Layout == Sp01WorkspaceHost.Mode.Review;
                if (!review) HideUnsupportedCardSurface(cardRoot);
                var go = new GameObject("StillQuad", typeof(MeshFilter), typeof(MeshRenderer));
                go.layer = 5;   // 抓帧时剔掉，避免监视器把自己拍进去
                still = go.AddComponent<Sp01DeviceStill>();
                still.m_MirrorX = mirrorX;
                still.m_Filter = go.GetComponent<MeshFilter>();
                still.m_Filter.sharedMesh = Quad(sizePx, mirrorX);
                var mr = go.GetComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                still.m_Mat = new Material(baseMat) { name = "M_Sp01Still" };
                mr.sharedMaterial = still.m_Mat;
                Sp01DeviceMaterial.Register(still.m_Mat, baseMat);
                // The parent's tracker can see the object immediately upon parenting.
                go.transform.SetParent(cardRoot, false);
                go.transform.localPosition = new Vector3(0f, 0f, kFront);
                if (!review) LiftOverlays(cardRoot);
                Sp01DeviceDiag.Dump(cardRoot, go.transform);
            }
            else if ((still.m_MirrorX != mirrorX || still.m_Size != sizePx) && still.m_Filter != null)
            {
                still.m_MirrorX = mirrorX;
                Destroy(still.m_Filter.sharedMesh);
                still.m_Filter.sharedMesh = Quad(sizePx, mirrorX);
                still.m_WaitFrames = Mathf.Max(still.m_WaitFrames, 2);
            }
            still.m_Size = sizePx;
            return still;
        }

        /// <summary>Overlay a dynamic-texture quad on an existing metric SP01 block.</summary>
        public static Sp01DeviceStill EnsureWorld(Transform target, Vector2 size, Texture2D tex)
        {
            if (target == null || tex == null) return null;
            var preview = target.Find("DynamicPreview");
            Sp01DeviceStill still = preview != null ? preview.GetComponent<Sp01DeviceStill>() : null;
            if (still == null)
            {
                var baseMat = Resources.Load<Material>("UI/MonitorUnlit");
                if (baseMat == null) return null;
                var go = new GameObject("DynamicPreview", typeof(MeshFilter), typeof(MeshRenderer));
                go.layer = 5;
                still = go.AddComponent<Sp01DeviceStill>();
                still.m_Filter = go.GetComponent<MeshFilter>();
                still.m_Filter.sharedMesh = Quad(Vector2.one);
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                still.m_Mat = new Material(baseMat) { name = "M_Sp01EditDeskPreview" };
                renderer.sharedMaterial = still.m_Mat;
                Sp01DeviceMaterial.Register(still.m_Mat, baseMat);
                // Make the mesh and its mapped material visible to the tracker together.
                // Parent carries metric XY and a 0.004 Z scale.
                go.transform.SetParent(target, false);
                go.transform.localPosition = new Vector3(0f, 0f, -2f);
                Sp01DeviceRegister.Ensure(go);
            }
            return still.Push(tex) ? still : null;
        }

        /// <summary>把抓下来的帧推给后端：纹理资源按内容重建，再绑到这张材质上。
        /// 先绑新资源、成功后才释放旧资源，保证后端任何一帧都不会引用已释放句柄。</summary>
        bool Push(Texture2D tex)
        {
            if (tex == null || m_Mat == null) return false;
            double start = Time.realtimeSinceStartupAsDouble;
            int id = SpatialAdapterRuntime.RegisterDynamicTexture(tex);
            LastRegisterSeconds = Time.realtimeSinceStartupAsDouble - start;
            RegisterCount++;
            // SDK 6.3 supports _MainTex for dynamic textures; do not spam the
            // known-unsupported _BaseMap fallback on every preview refresh.
            bool ok = id >= 0 && SpatialAdapterRuntime.UpdateMaterialDynamicTexture(m_Mat, id, "_MainTex");
            if (id >= 0) UpdateCount++;
            if (!ok)
            {
                FailureCount++;
                if (id >= 0 && id != m_TextureId) { SpatialAdapterRuntime.RemoveTextureResource(id); RemoveCount++; }
                if (FailureCount == 1 || FailureCount % 250 == 0)
                    Debug.LogWarning("[SP01STILL] push failed tex=" + tex.width + "x" + tex.height + " id=" + id + " reg=" + RegisterCount + " upd=" + UpdateCount + " rem=" + RemoveCount + " fail=" + FailureCount);
                return false;
            }
            bool bindingChanged = m_TextureId != id;
            if (m_TextureId >= 0 && bindingChanged) { SpatialAdapterRuntime.RemoveTextureResource(m_TextureId); RemoveCount++; }
            m_TextureId = id;
            m_PushCount++;
            if (!m_Pushed || bindingChanged || m_PushCount % 250 == 0)
                Debug.Log("[SP01STILL] push tex=" + tex.width + "x" + tex.height + " id=" + id + " ok=True n=" + m_PushCount
                    + " reg=" + RegisterCount + " upd=" + UpdateCount + " rem=" + RemoveCount + " fail=" + FailureCount);
            m_Pushed = true;
            return true;
        }

        void LateUpdate()
        {
            // 网格要等实体登记完（父级的 tracker 收到新子物体后才建实体），登记前推过去只会被后端丢掉；
            // 没登记就补登记——早于 SDK 建出来的物体不会被 tracker 补登记，干等永远等不到。
            if (m_WaitFrames <= 0 || m_Filter == null) return;
            m_WaitFrames--;
            if (!Sp01DeviceRegister.Ensure(gameObject)) return;
            var rt = SpatialAdapterRuntime.Instance;
            if (rt == null) return;
            rt.SyncMesh(m_Filter, VertexAttributeFlags.POSITION | VertexAttributeFlags.UV0 | VertexAttributeFlags.NORMAL);
            m_WaitFrames = 0;
        }

        // 观众看的是卡的 -z 面，局部 -x 在观众左手侧、+x 在右手侧；仅当拍摄机带负缩放时镜像翻转 UV。
        static Mesh Quad(Vector2 size, bool mirrorX = false)
        {
            float w = size.x * 0.5f, h = size.y * 0.5f;
            float uL = mirrorX ? 1f : 0f, uR = mirrorX ? 0f : 1f;
            var mesh = new Mesh { name = "Sp01StillQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-w, -h, 0f), new Vector3(w, -h, 0f),
                new Vector3(-w, h, 0f), new Vector3(w, h, 0f)
            };
            mesh.uv = new[] { new Vector2(uL, 0f), new Vector2(uR, 0f), new Vector2(uL, 1f), new Vector2(uR, 1f) };
            mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }

        // 压在画面上的遮罩与三行字要在画面之前，否则会被画面盖掉。
        static void LiftOverlays(RectTransform cardRoot)
        {
            string[] names = { "Scrim", "Shot", "Cam", "State" };
            for (int i = 0; i < names.Length; i++)
            {
                var t = cardRoot.Find(names[i]) as RectTransform;
                if (t == null) continue;
                var p = t.localPosition; p.z = -1f; t.localPosition = p;
            }
        }

        public static void SetCleanOverlays(RectTransform cardRoot, bool clean)
        {
            if (cardRoot == null) return;
            string[] names =
            {
                "Scrim", "Shot", "Cam", "State", "Hint",
                "Bar_ACT_MON_LIVE", "Bar_ACT_MON_QUAD", "Bar_ACT_MON_TAKE", "Bar_ACT_SEMANTIC", "Bar_WIN_RESIZE"
            };
            for (int i = 0; i < names.Length; i++)
            {
                var t = cardRoot.Find(names[i]);
                if (t != null && t.gameObject.activeSelf == clean)
                    t.gameObject.SetActive(!clean);
            }
            // 0.2.2：隐藏不被 SpatialAdapter 支持的 Canvas 玻璃底板，消除回看棋盘格边框。
            // 0.2.4：设备端 Frame 运行期底板本身会显示棋盘格，统一收起，只保留画面 quad。
            HideUnsupportedCardSurface(cardRoot);
            var frame = cardRoot.Find("Frame");
            if (frame != null && frame.gameObject.activeSelf)
                frame.gameObject.SetActive(false);
            if (!clean) LiftOverlays(cardRoot);
        }

        static void HideUnsupportedCardSurface(RectTransform cardRoot)
        {
            if (!Application.isMobilePlatform || cardRoot == null) return;
            var rootImg = cardRoot.GetComponent<UnityEngine.UI.Image>();
            if (rootImg != null) rootImg.enabled = false;
            string[] bgNames = { "Bed", "Surface", "Shadow", "Border" };
            for (int i = 0; i < bgNames.Length; i++)
            {
                var bg = cardRoot.Find(bgNames[i]);
                if (bg == null) continue;
                var img = bg.GetComponent<UnityEngine.UI.Image>();
                if (img != null) img.enabled = false;
            }
        }
    }
}
