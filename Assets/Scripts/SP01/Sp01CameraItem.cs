// 相机实体：素材库里拖出来的摄影机，数量不限。
//
// 为什么需要（2026-12-12 用户反馈）：旧口径只有写死的 A/B 两台机位，用户摆不出第三个镜头——
// 「我只能摆放两个镜头」是产品缺陷。现在相机是素材库里的一个条目（写实 / 摄影器材），
// 拖出来就是一台真相机：
//   - 机身可见（否则用户不知道它在哪、镜头朝哪）
//   - Camera 组件默认关闭，沿用「按需渲染」口径（常开会把整场景每帧多渲一遍）
//   - 被选中时成为「当前机」，监视器显示它的取景
//   - 移动时记录轨迹并用 LineRenderer 实时画出来（从哪到哪一眼可见）
// 仍挂在 Sp01WorldItem 上，选中 / 拖动 / 撤销 / 存档全部复用，不另起一套。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(50)]
    [DisallowMultipleComponent]
    public sealed class Sp01CameraItem : MonoBehaviour
    {
        Transform m_Tally;
        const float kMinSample = 0.004f;

        [Header("专业参数")]
        public float focalMm = 35f;
        public float aperture = 2.8f;
        public float iso = 400f;
        [Tooltip("握持形态：0 = 大相机，1 = 手机")]
        public int form;

        static readonly float[] kFocal = { 18f, 24f, 35f, 50f, 85f };
        static readonly float[] kAperture = { 1.8f, 2.8f, 4f, 5.6f, 8f };
        static readonly float[] kIso = { 100f, 400f, 800f, 1600f, 3200f };
        int m_FocalIdx = 2, m_ApertureIdx = 1, m_IsoIdx = 1;

        UnityEngine.Camera m_Cam;
        LineRenderer m_Line;
        readonly List<Vector3> m_Path = new List<Vector3>();
        Vector3 m_LastSample;
        Sp01WorldTools m_Tools;
        Sp01ShotRig m_Rig;
        bool m_WasMine;

        public UnityEngine.Camera Camera => m_Cam;
        public int PathCount => m_Path.Count;

        /// <summary>机身：按握持形态拼。0 = 电影机，1 = 手机（竖持薄板 + 镜头凸起）；底部对齐原点。</summary>
        public static void BuildBody(Transform view, int form = 0)
        {
            string name = form == 0 ? "CinemaBody" : "PhoneBody";
            var existing = view.Find(name);
            if (existing) { existing.gameObject.SetActive(true); return; }
            var visual = new GameObject(name).transform;
            visual.SetParent(view,false);
            if (form == 0)
            {
                var hit = visual.gameObject.AddComponent<BoxCollider>();
                hit.center = new Vector3(-.011f,.037f,.017f);
                hit.size = new Vector3(.106f,.076f,.14f);
                Sp01CamBody.BuildCinemaBody(visual,"custom");
                return;
            }
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(visual, false);
            body.transform.localScale = new Vector3(0.052f, 0.105f, 0.008f);
            body.transform.localPosition = new Vector3(0f, 0.0525f, 0f);
            AddLens(visual, new Vector3(0.014f, 0.088f, 0.008f), 0.008f, 0.004f);
            Tint(body.transform, new Color(0.16f, 0.17f, 0.20f));
        }

        static void AddLens(Transform view, Vector3 pos, float radius, float half)
        {
            var lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lens.name = "Lens";
            lens.transform.SetParent(view, false);
            lens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            lens.transform.localScale = new Vector3(radius, half, radius);
            lens.transform.localPosition = pos;
            Tint(lens.transform, new Color(0.04f, 0.04f, 0.05f));
        }

        static void Tint(Transform t, Color c)
        {
            var mr = t.GetComponent<MeshRenderer>();
            if (mr == null) return;
            var m = mr.material;
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            Sp01DeviceMaterial.RegisterRuntime(m);
            Sp01DeviceMesh.Attach(t.gameObject);
        }

        void Awake()
        {
            m_Cam = gameObject.AddComponent<UnityEngine.Camera>();
            m_Cam.enabled = false;   // 按需渲染：谁要画面谁点亮
            m_Cam.depth = 10;
            m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            var a = m_Rig != null ? m_Rig.CameraOf("A") : null;
            if (a != null)
            {
                m_Cam.clearFlags = a.clearFlags;
                m_Cam.backgroundColor = a.backgroundColor;
                m_Cam.cullingMask = a.cullingMask;
                m_Cam.fieldOfView = a.fieldOfView;
                m_Cam.nearClipPlane = a.nearClipPlane;
                m_Cam.farClipPlane = a.farClipPlane;
                m_Cam.aspect = a.aspect;
            }
            ApplyLens();
        }

        void Start() => m_Tally = transform.Find("Visual/CinemaBody/Tally");

        void Update()
        {
            if (m_Tools == null) m_Tools = FindAnyObjectByType<Sp01WorldTools>();
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            if (m_Tools == null || m_Rig == null || m_Cam == null) return;

            bool mine = m_Tools.Current == GetComponent<Sp01WorldItem>();
            if (mine && !m_WasMine) m_Rig.SetActiveCamera(m_Cam);
            m_WasMine = mine;
            if (!mine) return;
            Sample();
        }

        /// <summary>选中并移动时记录轨迹；位移超过阈值才落一个采样点。</summary>
        void Sample()
        {
            Vector3 p = transform.position;
            if (m_Path.Count > 0 && (p - m_LastSample).sqrMagnitude < kMinSample * kMinSample) return;
            m_Path.Add(p);
            m_LastSample = p;
            if (Application.isMobilePlatform) return;
            EnsureLine();
            m_Line.positionCount = m_Path.Count;
            m_Line.SetPosition(m_Path.Count - 1, p);
        }

        void EnsureLine()
        {
            if (Application.isMobilePlatform || m_Line != null) return;
            var go = new GameObject("Path");
            go.transform.SetParent(transform, false);
            m_Line = go.AddComponent<LineRenderer>();
            m_Line.useWorldSpace = true;
            m_Line.widthMultiplier = 0.006f;
            m_Line.numCapVertices = 2;
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            if (sh != null) m_Line.material = new Material(sh);
            m_Line.startColor = new Color(0.95f, 0.72f, 0.30f, 0.95f);
            m_Line.endColor = new Color(0.95f, 0.72f, 0.30f, 0.35f);
        }

        /// <summary>清空轨迹（下一轮接「开拍」时在镜头起点调用）。</summary>
        public void ClearPath()
        {
            m_Path.Clear();
            if (m_Line != null) m_Line.positionCount = 0;
        }

        [Tooltip("跟随目标：绑定后相机每帧跟着这位演员走，相对偏移保持不变。留空 = 不跟随。")]
        public Transform followTarget;
        Vector3 m_FollowOffset;

        public bool Following => followTarget != null;

        /// <summary>
        /// 绑定 / 解绑跟随。绑定时记下相机相对演员的偏移，之后每帧跟着走。
        /// 施工令 05：摄影机要能「摆放、跟随及连续运镜」——跟随这一项此前完全没有。
        /// </summary>
        public string ToggleFollow(Transform actor)
        {
            if (followTarget != null) { followTarget = null; return "相机：已停止跟随"; }
            if (actor == null) return "相机：没有可跟随的演员";
            followTarget = actor;
            m_FollowOffset = transform.position - actor.position;
            return "相机：跟随 " + actor.name;
        }

        /// <summary>跟随在 LateUpdate 里做：演员先走完这一帧，相机再贴上去，不差一帧。</summary>
        void LateUpdate()
        {
            if (m_Tally)
            {
                bool lit = form == 0 && Sp01ToolRail.Recording && m_Rig && m_Rig.filmCamera == m_Cam;
                if (m_Tally.gameObject.activeSelf != lit) m_Tally.gameObject.SetActive(lit);
            }
            if (followTarget == null || Sp01Session.Replaying || Sp01ExportBridge.FilmBusy) return;
            if (!followTarget.gameObject.activeInHierarchy) { followTarget = null; return; }
            transform.position = followTarget.position + m_FollowOffset;
        }

        public string LensText =>
            focalMm.ToString("F0") + "mm  f/" + aperture.ToString("F1") + "  ISO" + iso.ToString("F0");

        /// <summary>焦距真实改变视角（36mm 片幅）；光圈与 ISO 目前只存参数，尚未驱动画面。</summary>
        public void ApplyLens()
        {
            if (m_Cam == null) return;
            m_Cam.fieldOfView = 2f * Mathf.Atan(18f / Mathf.Max(1f, focalMm)) * Mathf.Rad2Deg;
        }

        public void CycleFocal(int dir)
        {
            m_FocalIdx = (m_FocalIdx + dir + kFocal.Length) % kFocal.Length;
            focalMm = kFocal[m_FocalIdx];
            ApplyLens();
        }

        public void CycleAperture(int dir)
        {
            m_ApertureIdx = (m_ApertureIdx + dir + kAperture.Length) % kAperture.Length;
            aperture = kAperture[m_ApertureIdx];
        }

        public void CycleIso(int dir)
        {
            m_IsoIdx = (m_IsoIdx + dir + kIso.Length) % kIso.Length;
            iso = kIso[m_IsoIdx];
        }

        /// <summary>切换握持形态：机身按形态重拼（大相机 / 手机）。</summary>
        public void ToggleForm()
        {
            form = 1 - form;
            var view = transform.Find("Visual");
            if (view == null) return;
            var previous = view.Find(form == 0 ? "PhoneBody" : "CinemaBody");
            if (previous) previous.gameObject.SetActive(false);
            BuildBody(view, form);
            m_Tally = view.Find("CinemaBody/Tally");
        }

        /// <summary>
        /// 水平转一格（度）。手持运镜用：录制中世界工具被锁（Run 直接返回），只有相机自己能转。
        /// 2026-12-14 实测：没有这条入口时，录制中拖相机只能平移，录到的旋转恒为 0°。
        /// </summary>
        public void Turn(float degrees)
        {
            transform.Rotate(Vector3.up, degrees);
        }
    }
}
