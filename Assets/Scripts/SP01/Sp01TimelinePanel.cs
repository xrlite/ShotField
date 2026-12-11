// 时间轴 Seek 桥：把播放头从「只读显示」变成可拖拽的输入，并把片段选中接到专业参数卡。
// 为什么新开文件：Sp01Timeline 只追会话播放头（91 行、只读），Sp01PointerInput 已 200 行，
// 拖拽逻辑塞进任何一处都会越线；这里只做「拖 → 播放头 → 相机」这一条链，不新建时钟。
// 联动口径：Sp01ClipInspector.Track 一变，就把播放头落到该轨片段起点——点片段先看这一段的头，
// 与 Sp01CommandMap.Route 的 TRK_* 展开参数卡同一条业务链，不另开一套选中。
// 边界：不改片段区间、不动轨道布局；播放头仍以 Sp01Session 为唯一真相。

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01TimelinePanel : MonoBehaviour
    {
        public const float TrackLeft = -228f, TrackWidth = 545f, BarY = -70f;

        static readonly string[] kNames = { "演员", "摄影机", "道具", "灯光", "环境" };
        // 与 Sp01Timeline 一致的归一化起点 0..1。
        static readonly float[] kStarts = { 0f, 0f, 0.12f, 0f, 0f };

        public string LastNote { get; private set; } = "时间轴：待拖拽";
        public float Progress { get; private set; }
        public bool Dragging => _drag;
        public string SelectedTrack => _insp != null ? _insp.Track : "";

        RectTransform _rail, _knob;
        Sp01ShotRig _rig;
        Sp01ClipInspector _insp;
        string _lastTrack = "";
        bool _drag;
        Plane _plane;

        public void Build(RectTransform content)
        {
            if (content == null || _rail != null) return;
            _rail = Panel("SeekRail", content, new Vector2(TrackLeft + TrackWidth * 0.5f, BarY),
                new Vector2(TrackWidth, 26f), new Color(0.16f, 0.17f, 0.19f, 0.92f));
            _knob = Panel("SeekKnob", _rail, Vector2.zero, new Vector2(16f, 30f),
                new Color(0.949f, 0.937f, 0.914f, 0.95f));
            _knob.gameObject.AddComponent<BoxCollider>().size = new Vector3(30f, 34f, 10f);
            _knob.gameObject.AddComponent<Sp01Piece>().pieceId = "ACT_SEEKBAR";
            Text("Hint", _rail, "拖我 = 跳播放头", 12f, new Color(0.62f, 0.65f, 0.69f, 1f),
                new Vector2(TrackWidth * 0.5f + 96f, 0f), new Vector2(190f, 18f));
            SeekTo(Progress);
        }

        void Update()
        {
            // 挂载顺序不可控：工作台在自己的 Start 里才建时间轴，这里每帧兜一次，建好即停。
            if (_rail == null)
            {
                var tl = FindAnyObjectByType<Sp01Timeline>();
                if (tl != null && tl.Content != null) Build(tl.Content);
            }
            PollTrack();
            HandleMouse();
        }

        /// <summary>片段选中联动：参数卡换轨就跳该轨起点。没换轨不重复跳，避免拖拽被抢。</summary>
        void PollTrack()
        {
            if (_insp == null) _insp = FindAnyObjectByType<Sp01ClipInspector>();
            if (_insp == null) return;
            var track = _insp.Track;
            if (track == _lastTrack) return;
            _lastTrack = track;
            int i = System.Array.IndexOf(kNames, track);
            if (i < 0 || i >= kStarts.Length) return;
            SeekTo(kStarts[i]);
            LastNote = "片段联动：" + track + " 起点 " + Sp01Session.Timecode();
        }

        void HandleMouse()
        {
            if (_rail == null || !_rail.gameObject.activeInHierarchy) return;
            var m = UnityEngine.InputSystem.Mouse.current;
            var cam = Camera.main;
            if (m == null || cam == null) return;

            var ray = cam.ScreenPointToRay(m.position.ReadValue());
            if (m.leftButton.wasPressedThisFrame)
            {
                if (!TryHit(ray, out var plane)) return;
                _drag = true; _plane = plane;
                SeekFromRay(ray);
            }
            else if (_drag && m.leftButton.isPressed) SeekFromRay(cam.ScreenPointToRay(m.position.ReadValue()));
            else if (_drag && m.leftButton.wasReleasedThisFrame)
            {
                _drag = false;
                LastNote = "Seek 松手 " + Sp01Session.Timecode();
            }
        }

        /// <summary>命中判定：射线打到金轨所在平面，且落点在轨条范围内（含外侧一点余量）。</summary>
        bool TryHit(Ray ray, out Plane plane)
        {
            plane = new Plane(_rail.forward, _rail.position);
            if (!plane.Raycast(ray, out float d)) return false;
            var local = _rail.InverseTransformPoint(ray.GetPoint(d));
            return Mathf.Abs(local.x) <= TrackWidth * 0.5f + 24f && Mathf.Abs(local.y) <= 44f;
        }

        void SeekFromRay(Ray ray)
        {
            if (!_plane.Raycast(ray, out float d)) return;
            var local = _rail.InverseTransformPoint(ray.GetPoint(d));
            SeekTo((local.x + TrackWidth * 0.5f) / TrackWidth);
        }

        /// <summary>设备端 SpatialInputDevice 射线拖 Seek 条（与鼠标共用同一 SeekTo 出口）。</summary>
        public bool TrySpatialSeek(UnityEngine.InputSystem.TouchPhase phase, Vector3 worldPos)
        {
            if (_rail == null || !_rail.gameObject.activeInHierarchy) return false;
            if (phase == UnityEngine.InputSystem.TouchPhase.Began || phase == UnityEngine.InputSystem.TouchPhase.Moved)
            {
                _drag = true;
                var local = _rail.InverseTransformPoint(worldPos);
                SeekTo((local.x + TrackWidth * 0.5f) / TrackWidth);
                return true;
            }
            if (phase == UnityEngine.InputSystem.TouchPhase.Ended || phase == UnityEngine.InputSystem.TouchPhase.Canceled)
            {
                _drag = false;
                LastNote = "空间 Seek 松手 " + Sp01Session.Timecode();
                return true;
            }
            return false;
        }

        /// <summary>唯一的 Seek 入口：写会话播放头，同时把拍摄机推到同一进度（表演与镜头共用进度）。</summary>
        public float SeekTo(float u)
        {
            u = Mathf.Clamp01(u);
            Progress = u;
            if (_rig == null) _rig = FindAnyObjectByType<Sp01ShotRig>();
            if (_rig != null) _rig.PlayTo(u);
            float dur = Sp01Session.Duration > 0f ? Sp01Session.Duration : 24f;
            Sp01Session.Playhead = u * dur;
            Sp01Session.Playing = false;
            if (_knob != null) _knob.anchoredPosition = new Vector2((u - 0.5f) * TrackWidth, 0f);
            LastNote = $"Seek {u * 100f:F0}% · 播放头 {Sp01Session.Timecode()}";
            return u * dur;
        }

        public float SeekBy(float delta) => SeekTo(Progress + delta);

        static RectTransform Panel(string name, Transform parent, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = color; img.raycastTarget = false;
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
    }
}
