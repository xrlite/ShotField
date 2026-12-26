// 审片控制条：沉浸审片时替掉 8 键导演工具条，只留「播放 / 暂停 / 进度 / 退出」四项。
// 为什么单独成文件：Sp01WorkspaceHost 已到 200 行红线，且审片条是可独立复用的近场图元。
// 为什么用几何图形而不是文字：世界空间 TMP 的字号在卡片缩放下会被压成一条横线，
// 而播放三角、暂停双竖、进度条、关闭叉这四个形状本来就比文字更快被认出来。
// 边界：只读自己的播放状态与时长，不写权威项目状态；退出审片走 Sp01WorkspaceHost.SetMode。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01ReviewBar : MonoBehaviour
    {
        public bool Visible { get; private set; }
        /// <summary>审片条根节点（诊断与布局校准用）。</summary>
        public Transform Root => m_Root;
        public bool Playing => Sp01Session.Playing;
        public float Time => Sp01Session.Playhead;
        public float Duration { get => Sp01Session.Duration; set => Sp01Session.Duration = value; }
        public string LastAction { get; private set; } = "idle";

        const float kPlateW = 0.44f, kPlateH = 0.062f;
        const float kTrackW = 0.150f;

        static readonly Color kGold = new Color(0.788f, 0.663f, 0.380f, 1f);
        static readonly Color kIvory = new Color(0.949f, 0.937f, 0.914f, 1f);
        static readonly Color kDim = new Color(0.22f, 0.23f, 0.26f, 1f);

        private Transform m_Root;
        private Transform m_Head;
        private Transform m_Play;
        private Transform m_Pause;
        private Transform m_Track;
        private Transform m_Fill;
        private float m_FillMax;

        public void Build(Transform parent, Transform head)
        {
            if (m_Root != null) return;
            m_Head = head;
            var root = new GameObject("[Sp01ReviewBar]");
            root.transform.SetParent(parent, false);
            m_Root = root.transform;
            if (Application.isMobilePlatform)
            {
                BuildSpatialControls();
                root.SetActive(false);
                return;
            }

            Sp01RailGfx.Quad("Plate", m_Root, new Vector2(kPlateW, kPlateH),
                new Color(0.055f, 0.060f, 0.068f, 0.94f), 0.002f);

            m_Play = Sp01RailGfx.Triangle("ACT_PLAY", m_Root, 0.026f, 0.028f, kGold, 0f);
            m_Play.localPosition = new Vector3(-0.183f, 0f, 0f);
            Bind(m_Play.gameObject, "ACT_PLAY", new Vector2(0.040f, 0.042f));

            var pause = new GameObject("ACT_PAUSE");
            pause.transform.SetParent(m_Root, false);
            pause.transform.localPosition = new Vector3(-0.112f, 0f, 0f);
            var bl = Sp01RailGfx.Quad("L", pause.transform, new Vector2(0.006f, 0.028f), kGold, 0f);
            bl.localPosition = new Vector3(-0.0055f, 0f, 0f);
            var br = Sp01RailGfx.Quad("R", pause.transform, new Vector2(0.006f, 0.028f), kGold, 0f);
            br.localPosition = new Vector3(0.0055f, 0f, 0f);
            m_Pause = pause.transform;
            Bind(pause, "ACT_PAUSE", new Vector2(0.040f, 0.042f));

            // 进度轨：点一下定位到点的那一处；金色填充随 Time/Duration 生长。
            // 填充必须比轨道更靠近观众（本地 -z）：原来放在 +0.002，被轨道本体挡住，进度条一直是空的
            // （2026-12-14 实测：播到一半也看不到任何金色）。
            var track = Sp01RailGfx.Quad("Track", m_Root, new Vector2(kTrackW, 0.0055f), kDim, 0f);
            track.localPosition = new Vector3(-0.004f, 0f, 0f);
            m_Track = track;
            m_Fill = Sp01RailGfx.Quad("Fill", track, new Vector2(1f, 2.2f), kGold, -0.002f);
            m_FillMax = 1f;
            Bind(track.gameObject, "ACT_SEEK", new Vector2(kTrackW, 0.024f));

            var exit = new GameObject("ACT_EXITREVIEW");
            exit.transform.SetParent(m_Root, false);
            exit.transform.localPosition = new Vector3(0.180f, 0f, 0f);
            var a = Sp01RailGfx.Quad("A", exit.transform, new Vector2(0.0055f, 0.028f), kIvory, 0f);
            a.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var b = Sp01RailGfx.Quad("B", exit.transform, new Vector2(0.0055f, 0.028f), kIvory, 0f);
            b.localRotation = Quaternion.Euler(0f, 0f, -45f);
            Bind(exit, "ACT_EXITREVIEW", new Vector2(0.040f, 0.042f));

            // 监视器开关：审片时监视器是唯一的画面，卡片上的「收起」按掉之后原来没有任何办法再叫回来
            // （2026-12-14 实测只能退出审片再进）。这里补一枚屏形图标，与三角/双竖/叉同一套几何语言——
            // 世界空间 TMP 的字在这个尺度会被压成一条横线，所以不用文字。
            var mon = new GameObject("ACT_MON_TOGGLE");
            mon.transform.SetParent(m_Root, false);
            mon.transform.localPosition = new Vector3(0.117f, 0f, 0f);
            Sp01RailGfx.Quad("Frame", mon.transform, new Vector2(0.030f, 0.022f), kIvory, 0f);
            Sp01RailGfx.Quad("Screen", mon.transform, new Vector2(0.022f, 0.014f), kDim, -0.001f);
            Bind(mon, "ACT_MON_TOGGLE", new Vector2(0.040f, 0.042f));

            if (!Application.isMobilePlatform)
                foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = 5;
            Refresh();
            root.SetActive(false);
        }

        static void Bind(GameObject go, string id, Vector2 worldSize)
        {
            var s = go.transform.localScale;
            var col = go.GetComponent<BoxCollider>();
            if (col == null) col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(worldSize.x / Mathf.Max(1e-4f, s.x),
                worldSize.y / Mathf.Max(1e-4f, s.y), 0.02f / Mathf.Max(1e-4f, s.z));
            var piece = go.GetComponent<Sp01Piece>();
            if (piece == null) piece = go.AddComponent<Sp01Piece>();
            piece.pieceId = id;
        }

        public void Show(bool show)
        {
            if (m_Root == null) return;
            m_Root.gameObject.SetActive(show);
            Visible = show;
            if (Application.isMobilePlatform) SetSpatialFrame(show);
            if (!show) Sp01Session.Playing = false;
            Refresh();
        }

        public void Play()
        {
            // 播完停在末帧时再按播放要从头再来：原来只把 Playing 置 true，Tick 立刻又判到头停住，
            // 回执写「播放中」画面却一动不动（2026-12-14 实测）。
            Sp01Session.Play(); LastAction = "play"; Refresh();
        }
        public void Pause() { Sp01Session.Playing = false; LastAction = "pause"; Refresh(); }
        public void Seek(float delta) { Sp01Session.Seek(delta); LastAction = "seek"; Refresh(); }

        /// <summary>按命中点把播放头定位到进度轨对应位置（点哪到哪）。轨道不可用时返回 false。</summary>
        public bool SeekAt(Vector3 worldPoint)
        {
            if (Application.isMobilePlatform && m_Track)
            {
                float progress = Mathf.Clamp01(m_Track.InverseTransformPoint(worldPoint).x / .32f + .5f);
                Sp01Session.Playhead = progress * Sp01Session.Duration;
                LastAction = "seek"; Refresh(); return true;
            }
            var box = m_Track != null ? m_Track.GetComponent<BoxCollider>() : null;
            if (box == null) return false;
            float half = box.size.x * 0.5f;
            if (half <= 1e-5f) return false;
            float u = Mathf.Clamp01(m_Track.InverseTransformPoint(worldPoint).x / half * 0.5f + 0.5f);
            Sp01Session.Playhead = u * Sp01Session.Duration;
            LastAction = "seek"; Refresh();
            return true;
        }

        /// <summary>只停播，不动播放头：切布局要保留播放位置（施工令 §06）。</summary>
        public void Reset() { Sp01Session.Playing = false; Refresh(); }

        private void Update()
        {
            if (Visible) Refresh();
        }

        Sp01SpatialChannel m_Channel;
        private void LateUpdate()
        {
            if (!Visible || m_Root == null) return;
            if (m_Channel == null) m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            if (m_Channel != null && m_Channel.IsPointerActive) return;
            if (Application.isMobilePlatform) { PlaceSpatialReview(); return; }
            var cam = m_Head != null ? m_Head : (Camera.main != null ? Camera.main.transform : null);
            if (cam == null) return;
            var want = cam.position + cam.forward * 0.62f + Vector3.down * 0.20f;
            if ((m_Root.position - want).sqrMagnitude > 0.00015f || Quaternion.Angle(m_Root.rotation, cam.rotation) > 0.8f)
            {
                m_Root.position = Vector3.Lerp(m_Root.position, want, 0.25f);
                m_Root.rotation = Quaternion.Slerp(m_Root.rotation, cam.rotation, 0.25f);
            }
        }

        float m_DisplayedTime = -1f, m_DisplayedDuration = -1f;
        bool m_DisplayedPlaying;

        private void Refresh()
        {
            if (m_DisplayedTime == Time && m_DisplayedDuration == Duration && m_DisplayedPlaying == Playing) return;
            m_DisplayedTime = Time;
            m_DisplayedDuration = Duration;
            m_DisplayedPlaying = Playing;
            if (Application.isMobilePlatform) UpdateSpatialCaptions();
            // 播/停共用一个位置：演到一半按停，三角回来；两个常驻按钮只会把条子挤满。
            if (m_Play != null && m_Play.gameObject.activeSelf == Playing) m_Play.gameObject.SetActive(!Playing);
            if (m_Pause != null && m_Pause.gameObject.activeSelf != Playing) m_Pause.gameObject.SetActive(Playing);
            if (m_Fill != null)
            {
                float dur = Sp01Session.Duration;
                float p = Mathf.Clamp01(dur <= 0f ? 0f : Sp01Session.Playhead / dur);
                p = Mathf.Max(p, 0.004f);
                m_Fill.localScale = new Vector3(m_FillMax * p, m_Fill.localScale.y, m_Fill.localScale.z);
                m_Fill.localPosition = new Vector3(-(1f - p) * m_FillMax * .5f,
                    Application.isMobilePlatform ? -.032f : 0f, -.002f);
            }
        }
    }
}
