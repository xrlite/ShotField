// 审片控制条：沉浸审片时替掉 8 键导演工具条，只留「播放 / 暂停 / 进度 / 退出」四项。
// 为什么单独成文件：Sp01WorkspaceHost 已到 200 行红线，且审片条是可独立复用的近场图元。
// 为什么用几何图形而不是文字：世界空间 TMP 的字号在卡片缩放下会被压成一条横线，
// 而播放三角、暂停双竖、进度条、关闭叉这四个形状本来就比文字更快被认出来。
// 边界：只读自己的播放状态与时长，不写权威项目状态；退出审片走 Sp01WorkspaceHost.SetMode。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01ReviewBar : MonoBehaviour
    {
        public bool Visible { get; private set; }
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
        private Transform m_Fill;
        private float m_FillMax;

        public void Build(Transform parent, Transform head)
        {
            if (m_Root != null) return;
            m_Head = head;
            var root = new GameObject("[Sp01ReviewBar]");
            root.transform.SetParent(parent, false);
            m_Root = root.transform;

            Sp01RailGfx.Quad("Plate", m_Root, new Vector2(kPlateW, kPlateH),
                new Color(0.055f, 0.060f, 0.068f, 0.94f), 0.002f);

            m_Play = Sp01RailGfx.Triangle("ACT_PLAY", m_Root, 0.026f, 0.028f, kGold, 0f);
            m_Play.localPosition = new Vector3(-0.183f, 0f, 0f);
            Bind(m_Play.gameObject, "ACT_PLAY", new Vector2(0.034f, 0.034f));

            var pause = new GameObject("ACT_PAUSE");
            pause.transform.SetParent(m_Root, false);
            pause.transform.localPosition = new Vector3(-0.112f, 0f, 0f);
            var bl = Sp01RailGfx.Quad("L", pause.transform, new Vector2(0.006f, 0.028f), kGold, 0f);
            bl.localPosition = new Vector3(-0.0055f, 0f, 0f);
            var br = Sp01RailGfx.Quad("R", pause.transform, new Vector2(0.006f, 0.028f), kGold, 0f);
            br.localPosition = new Vector3(0.0055f, 0f, 0f);
            m_Pause = pause.transform;
            Bind(pause, "ACT_PAUSE", new Vector2(0.034f, 0.034f));

            // 进度轨：点一下向后跳 2 秒；金色填充随 Time/Duration 生长。
            var track = Sp01RailGfx.Quad("Track", m_Root, new Vector2(kTrackW, 0.0055f), kDim, 0f);
            track.localPosition = new Vector3(-0.004f, 0f, 0f);
            m_Fill = Sp01RailGfx.Quad("Fill", track, new Vector2(1f, 2.2f), kGold, 0.002f);
            m_FillMax = 1f;
            Bind(track.gameObject, "ACT_SEEK", new Vector2(kTrackW, 0.016f));

            var exit = new GameObject("ACT_EXITREVIEW");
            exit.transform.SetParent(m_Root, false);
            exit.transform.localPosition = new Vector3(0.180f, 0f, 0f);
            var a = Sp01RailGfx.Quad("A", exit.transform, new Vector2(0.0055f, 0.028f), kIvory, 0f);
            a.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var b = Sp01RailGfx.Quad("B", exit.transform, new Vector2(0.0055f, 0.028f), kIvory, 0f);
            b.localRotation = Quaternion.Euler(0f, 0f, -45f);
            Bind(exit, "ACT_EXITREVIEW", new Vector2(0.034f, 0.034f));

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
            if (!show) Sp01Session.Playing = false;
            Refresh();
        }

        public void Play() { Sp01Session.Playing = true; LastAction = "play"; Refresh(); }
        public void Pause() { Sp01Session.Playing = false; LastAction = "pause"; Refresh(); }
        public void Seek(float delta) { Sp01Session.Seek(delta); LastAction = "seek"; Refresh(); }

        /// <summary>只停播，不动播放头：切布局要保留播放位置（施工令 §06）。</summary>
        public void Reset() { Sp01Session.Playing = false; Refresh(); }

        private void Update()
        {
            if (Visible) Refresh();
        }

        private void LateUpdate()
        {
            if (!Visible || m_Root == null) return;
            var cam = m_Head != null ? m_Head : (Camera.main != null ? Camera.main.transform : null);
            if (cam == null) return;
            var want = cam.position + cam.forward * 0.62f + Vector3.down * 0.20f;
            m_Root.position = Vector3.Lerp(m_Root.position, want, 0.25f);
            m_Root.rotation = Quaternion.Slerp(m_Root.rotation, cam.rotation, 0.25f);
        }

        private void Refresh()
        {
            // 播/停共用一个位置：演到一半按停，三角回来；两个常驻按钮只会把条子挤满。
            if (m_Play != null) m_Play.gameObject.SetActive(!Playing);
            if (m_Pause != null) m_Pause.gameObject.SetActive(Playing);
            if (m_Fill != null)
            {
                float dur = Sp01Session.Duration;
                float p = Mathf.Clamp01(dur <= 0f ? 0f : Sp01Session.Playhead / dur);
                p = Mathf.Max(p, 0.004f);
                m_Fill.localScale = new Vector3(m_FillMax * p, m_Fill.localScale.y, 1f);
                m_Fill.localPosition = new Vector3(-(1f - p) * 0.5f, 0f, 0.002f);
            }
        }
    }
}
