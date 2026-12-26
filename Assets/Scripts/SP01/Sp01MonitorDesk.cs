// 监视器三态：实时 / 四分屏关键帧 / Take 存档对比。
// 为什么单开：监视器卡在 Sp01WorkspaceHost（200 行贴线），抓帧器 Sp01MonitorStill 是静态内部类，两处都封口；
// Slice 2 要「同一块屏切三种看法」，只能从外部驱动卡内容区。抓帧口径同静帧卡（绑 RT → 剔 UI 层 → 原样还原），
// 区别是要「任意机位任意时刻」。边界：只摆相机与贴图，不写护照、不改轨迹、不动会话播放头。

using ShotField.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(20)]
    [DisallowMultipleComponent]
    public sealed partial class Sp01MonitorDesk : MonoBehaviour
    {
        public enum Deck { Live, Quad, Take }

        public Deck Current { get; private set; } = Deck.Live;
        public string LastNote { get; private set; } = "监视器：实时";
        public int Captured { get; private set; }
        public readonly string[] SlotLabels = new string[4];
        const int kUiLayer = 5;
        static int kW => V5.V5ProductionAspectAndDeliver.PreviewSize(1024).x;
        static int kH => V5.V5ProductionAspectAndDeliver.PreviewSize(1024).y;
        static RenderTexture s_Rt;

        RectTransform _deck;
        readonly Texture2D[] _tex = new Texture2D[4];
        readonly RawImage[] _thumb = new RawImage[4];
        readonly TMP_Text[] _cap = new TMP_Text[4];
        Sp01WorkspaceHost _host;
        Sp01ShotRig _rig;

        void Start() { Ensure(); }

        /// <summary>首次使用时建卡内四格（Start 调一次；Show 里再兜一次）。</summary>
        public void Ensure()
        {
            if (_deck != null) return;
            _host = FindAnyObjectByType<Sp01WorkspaceHost>();
            _rig = FindAnyObjectByType<Sp01ShotRig>();
            var card = _host != null ? _host.Monitor : null;
            if (card == null || card.ContentRoot == null) return;
            _deck = Panel("MonitorDeck", card.ContentRoot, Vector2.zero, new Vector2(740f, 360f), Color.clear);
            for (int i = 0; i < 4; i++) BuildSlot(i);
            _deck.gameObject.SetActive(false);
        }

        void BuildSlot(int i)
        {
            var cell = Panel("Slot" + i, _deck, CellPos(i), new Vector2(356f, 174f), new Color(0.055f, 0.060f, 0.070f, 0.98f));
            var go = new GameObject("Thumb", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(cell, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(280f, 144f);
            rt.anchoredPosition = new Vector2(0f, 10f);
            var img = go.GetComponent<RawImage>();
            img.raycastTarget = false;
            img.uvRect = new Rect(0f, 0f, 1f, 1f);
            _thumb[i] = img;
            _cap[i] = Text("Cap", cell, "—", 14f, new Color(0.72f, 0.75f, 0.79f, 1f), new Vector2(0f, -76f), new Vector2(330f, 20f));
        }

        /// <summary>切三态之一。view 接受 live/quad/take（「实时/四分屏/历史」同义）。</summary>
        public string Show(string view)
        {
            Ensure();
            if (_deck == null) return "监视器：工作台未就绪";
            var card = _host.Monitor;
            var k = (view ?? "").Trim().ToLowerInvariant();
            Current = k == "quad" || k == "四分屏" ? Deck.Quad
                : (k == "take" || k == "history" || k == "历史") ? Deck.Take : Deck.Live;

            var still = card.ContentRoot.Find("Still");
            if (still != null) still.gameObject.SetActive(Current == Deck.Live);
            _deck.gameObject.SetActive(Current != Deck.Live);

            if (Current == Deck.Live)
            {
                Captured = Sp01MonitorStill.Apply(card.ContentRoot) ? 1 : 0;
                LastNote = "监视器：实时";
                return LastNote;
            }
            Captured = Current == Deck.Quad ? CaptureQuad() : CaptureTake();
            LastNote = (Current == Deck.Quad ? "监视器：四分屏 " : "监视器：存档对比 ") + Captured + "/4";
            return LastNote;
        }

        public string Cycle() => Show(Current == Deck.Live ? "quad" : Current == Deck.Quad ? "take" : "live");

        int CaptureQuad()
        {
            var a = _rig != null ? _rig.TrajectoryOf("A") : null;
            var b = _rig != null ? _rig.TrajectoryOf("B") : null;
            float dur = _rig != null ? _rig.bDuration : 0f;
            return Put(0, "A · 全景", a, 0f) + Put(1, "B · 起点", b, 0f)
                 + Put(2, "B · 中段", b, dur * 0.5f) + Put(3, "B · 近景", b, dur);
        }

        int CaptureTake()
        {
            var a = _rig != null ? _rig.TrajectoryOf("A") : null;
            var b = _rig != null ? _rig.TrajectoryOf("B") : null;
            float dur = _rig != null ? _rig.bDuration : 0f;
            return Put(0, "当前 A", a, 0f) + PutLoaded(1, "存档 A", "A", 0f)
                 + Put(2, "当前 B", b, dur) + PutLoaded(3, "存档 B", "B", dur);
        }

        int Put(int slot, string label, CameraTrajectory traj, float t)
        {
            var tex = Grab(traj, t);
            return Place(slot, label, tex, tex != null ? label : label + " · 抓帧失败");
        }

        int PutLoaded(int slot, string label, string cam, float t)
        {
            var tex = GrabLoaded(cam, t);
            return Place(slot, label, tex, tex != null ? label + " · 护照" : label + " · 无存档");
        }

        int Place(int slot, string label, Texture2D tex, string caption)
        {
            SlotLabels[slot] = label;
            if (_cap[slot] != null) _cap[slot].text = caption;
            if (_tex[slot] != null) Destroy(_tex[slot]);
            _tex[slot] = tex;
            if (_thumb[slot] != null)
            {
                _thumb[slot].rectTransform.sizeDelta = V5.V5ProductionAspectAndDeliver.Fit(280, 144);
                _thumb[slot].texture = tex;
                var cam = _rig != null ? _rig.filmCamera : null;
                bool mirrorX = cam != null && cam.transform.lossyScale.x < 0f;
                _thumb[slot].uvRect = mirrorX ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f);
            }
            return tex != null ? 1 : 0;
        }

        Texture2D Grab(CameraTrajectory traj, float t)
        {
            if (_rig == null || traj == null || traj.Count == 0) return null;
            string active = _rig.ActiveCamera; float back = _rig.Playhead;
            _rig.EvaluateAt(traj, t, out var pos, out var rot, out var fov);
            _rig.ApplyPlacement(pos, rot, fov);
            var tex = Render();
            _rig.Cut(active, back);
            return tex;
        }

        Texture2D GrabLoaded(string cam, float t)
        {
            if (_rig == null) return null;
            var dto = _rig.LoadShot(cam);
            if (dto == null || dto.cameraTrajectory == null) return null;
            string active = _rig.ActiveCamera; float back = _rig.Playhead;
            bool ok = _rig.ApplyLoaded(dto, t);
            var tex = ok ? Render() : null;
            _rig.Cut(active, back);
            return tex;
        }

        /// <summary>把拍摄机当前画面抓成一张纹理。顺序同静帧卡：先绑 RT 再点亮，收尾先熄再解绑。</summary>
        Texture2D Render()
        {
            var cam = _rig != null ? _rig.filmCamera : null;
            if (cam == null) return null;
            cam.aspect = V5.V5ProductionAspectAndDeliver.Aspect;
            if (s_Rt && (s_Rt.width != kW || s_Rt.height != kH))
            {
                s_Rt.Release();
                Destroy(s_Rt);
                s_Rt = null;
            }
            if (s_Rt == null) { s_Rt = new RenderTexture(kW, kH, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); s_Rt.Create(); }
            var prev = cam.targetTexture; bool was = cam.enabled; int mask = cam.cullingMask;
            var before = RenderTexture.active;
            try
            {
                cam.targetTexture = s_Rt; cam.cullingMask = mask & ~(1 << kUiLayer);
                cam.enabled = true;
                // 语义色只影响这一次抓到的画面：换 → 渲染 → 还原。
                SemanticCapture.Begin();
                try { cam.Render(); }
                finally { SemanticCapture.End(); }
                cam.enabled = was; cam.targetTexture = prev; cam.cullingMask = mask;

                RenderTexture.active = s_Rt;
                var tex = new Texture2D(kW, kH, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0f, 0f, kW, kH), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                RenderTexture.active = before == s_Rt ? null : before;
                cam.enabled = was; cam.targetTexture = prev; cam.cullingMask = mask;
            }
        }

        static Vector2 CellPos(int i) => new Vector2(i % 2 == 0 ? -182f : 182f, i < 2 ? 90f : -90f);

        static RectTransform Panel(string name, Transform parent, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.GetComponent<Image>(); img.color = color; img.raycastTarget = false;
            return rt;
        }

        static TMP_Text Text(string name, Transform parent, string text, float size, Color color, Vector2 pos, Vector2 box)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = box;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text; tmp.fontSize = size; tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center; tmp.raycastTarget = false;
            return tmp;
        }

        // ---- 实时态的真直播 ----
        // 卡面不再只在切态那一刻抓一张，而是按 10fps 重抓：只抓一张时，拖播放头/切 A·B 之后
        // 卡面还是上一帧，看起来就是"构建期静帧"。边界：只在 Deck==Live 且卡开着时跑；
        // 抓帧逻辑全部沿用 Sp01MonitorStill，不新增通道。

        [Tooltip("实时态重抓间隔（秒）；10fps 足够看走位，又不至于每帧一次 GPU 读回")]
        public float liveInterval = 0.1f;

        /// <summary>最近一次卡面刷新的时间码，便于日志核对"画面是否随播放头动"。</summary>
        public float LastLiveStamp { get; private set; }

        float m_NextLive;

        void Update()
        {
            if (Current != Deck.Live) return;
            if (_host == null || _host.Monitor == null) return;
            if (Time.unscaledTime < m_NextLive) return;
            m_NextLive = Time.unscaledTime + Mathf.Max(0.02f, liveInterval);

            var card = _host.Monitor;
            if (!card.gameObject.activeInHierarchy) return;
            // 回看时由导演链按播放头抓帧（每 0.2 秒一次），这里不重复读回。
            if (Sp01Session.Replaying) return;
            if (Sp01MonitorStill.Apply(card.ContentRoot))
            {
                Captured = 1;
                LastLiveStamp = _rig != null ? _rig.Playhead : 0f;
            }
        }
    }
}
