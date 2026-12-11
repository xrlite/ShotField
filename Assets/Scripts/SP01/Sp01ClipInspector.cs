// §08 剪辑审片环境的「右侧专业参数」：只有在时间轴上选中某一条轨的片段后才出现，
// 而且内容随轨类型换——选演员给表演精修，选摄影机给摄影参数，选道具给摆放与替换。
// 为什么单独成卡：施工令要求「选中演员片段后才出现精修参数，选中摄影机片段后才出现摄影参数」，
// 把它塞进监视器会让主画面永远被参数挤掉一半。
// 边界：只呈现与派发，数值是 SC01 这一场的既有设定；所有动作走 Sp01SpatialChannel 同一条业务链。

using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    public sealed class Sp01ClipInspector : MonoBehaviour
    {
        public const string CardId = "sp01_inspector";

        public string Track { get; private set; } = "";
        public string LastNote { get; private set; } = "未选中片段";
        public bool Ready => _card != null;

        private SpatialBlockCard _card;
        private RectTransform _body;

        public void Build(Transform parent, Transform head)
        {
            if (_card != null) return;
            _card = SpatialBlockCard.Create(parent, CardId, "专业参数", new Vector2(460f, 430f), 3, null, head);
            _body = _card.ContentRoot;
            _card.SetOpen(false);
        }

        public void Show(bool on) { if (_card != null) _card.SetOpen(on); }

        /// <summary>与工作台同一套摆位规则：距离 / 抬升 / 偏航 / 像素比例，右侧次级视野。</summary>
        public void Place(Transform head, float distance, float y, float yawDeg, float scale)
        {
            if (_card == null || head == null) return;
            var flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            var dir = Quaternion.AngleAxis(yawDeg, Vector3.up) * flat;
            var pos = head.position + dir * distance + Vector3.up * y;
            var look = Vector3.ProjectOnPlane(dir, Vector3.up);
            if (look.sqrMagnitude < 1e-4f) look = flat;
            _card.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look.normalized, Vector3.up));
            _card.transform.localScale = Vector3.one * scale;
            _card.Slot.sizeMeters = _card.PixelSize * scale;
            _card.Slot.preferredDistance = distance;
        }

        /// <summary>选中某条轨的片段：按轨类型读真实场景与机位参数，不显示假占位文案。</summary>
        public bool Select(string track)
        {
            if (_card == null) return false;
            Track = track == null ? "" : track.Trim();
            Clear();
            if (Track.Length == 0) { Show(false); LastNote = "未选中片段"; return false; }
            Show(true);
            Head("合 · " + Track + "轨片段");
            string[] kv = BuildRows(Track);
            string[] acts = Track == "演员" ? new[] { "走位", "朝向", "关闭" }
                : Track == "摄影机" ? new[] { "机位A", "机位B", "关闭" }
                : new[] { "只看它", "都显示", "关闭" };
            for (int i = 0; i < kv.Length; i++) { var p = kv[i].Split('|'); Row(p[0], p[1], 40f - i * 46f, i); }
            string[] ids = ActsOf(Track);
            for (int i = 0; i < 3; i++)
                Btn(acts[i], ids[i], new Vector2(-136f + i * 136f, -170f), new Vector2(128f, 44f), i == 0);
            LastNote = "专业参数：" + Track + "轨";
            return true;
        }

        static string[] BuildRows(string track)
        {
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            var perf = FindAnyObjectByType<Sp01Performance>();
            var dir = FindAnyObjectByType<Sp01TakeDirector>();
            var prop = FindAnyObjectByType<Sp01PropStage>();
            var sr = FindAnyObjectByType<ScaleRig>();
            float dur = Sp01Session.Duration;
            switch (track)
            {
                case "演员":
                    string lead = perf != null && perf.lead != null ? perf.lead.name : "Cast_Red_Protagonist";
                    string pDur = perf != null ? $"{perf.duration:F1}s" : $"{dur:F1}s";
                    return new[] { $"主演|{lead}", $"时长|0.0 – {pDur}", $"进度|{Sp01Session.Timecode()} / {dur:F1}s", "交互|桌面可拖拽与撤销" };
                case "摄影机":
                    string cam = rig != null ? rig.ActiveCamera : "A";
                    float fov = rig != null && rig.filmCamera != null ? rig.filmCamera.fieldOfView : 52f;
                    string v = dir != null ? dir.LastVerdict : "未判";
                    return new[] { $"机位|机位 {cam} · 双真相机", $"视场|FOV {fov:F1}°", $"取景|{v}", $"播放头|{Sp01Session.Timecode()} / {dur:F1}s" };
                case "道具":
                    int cnt = Sp01EntityRegistry.All.Count;
                    string pid = prop != null && !string.IsNullOrEmpty(prop.propId) ? prop.propId : "桌面/代理实体";
                    int pud = prop != null ? prop.PropUndoDepth : 0;
                    return new[] { $"实体|共 {cnt} 项统一 ID", $"当前|{pid}", $"道具撤销|深度 {pud}", "同步|ProjectDoc 单一契约" };
                case "灯光":
                    int onLights = 0;
                    foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l != null && l.enabled) onLights++;
                    return new[] { $"启用灯|{onLights} 盏场景光源", "模式|Dynamic Lights + IBL 0.35", $"覆盖|0.0 – {dur:F1}s", "管线|SpatialAdapter PBR" };
                default:
                    string space = sr != null && sr.IsOneToOne ? "1:1 Full Space" : "沙盘 Shared Space (2.4m)";
                    return new[] { "舞台|SC01 便利店 · 夜", $"空间|{space}", $"全长|0.0 – {dur:F1}s", "保存|project_doc.json" };
            }
        }

        private static string[] ActsOf(string track)
        {
            switch (track)
            {
                case "演员": return new[] { "ACT_CAST_MOVE", "ACT_CAST_POSE", "ACT_CTX_CLOSE" };
                case "摄影机": return new[] { "ACT_CUTA", "ACT_CUTB", "ACT_CTX_CLOSE" };
                default: return new[] { "ACT_CTX_ISOLATE", "ACT_CTX_SHOWALL", "ACT_CTX_CLOSE" };
            }
        }

        private void Clear()
        {
            if (_body == null) return;
            for (int i = _body.childCount - 1; i >= 0; i--) Destroy(_body.GetChild(i).gameObject);
        }

        /// <summary>标题行：一行大标题 + 一条细金线，把「是哪条轨」与「具体数值」分开。</summary>
        private void Head(string text)
        {
            var go = new GameObject("Head", typeof(RectTransform));
            go.transform.SetParent(_body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(400f, 34f); rt.anchoredPosition = new Vector2(0f, 92f);
            Txt(rt, text, Vector2.zero, new Vector2(390f, 32f), 18f, new Color(0.95f, 0.90f, 0.86f, 1f), TextAlignmentOptions.Left);
            var line = new GameObject("Rule", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(_body, false);
            var lr = (RectTransform)line.transform;
            lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
            lr.sizeDelta = new Vector2(390f, 1.5f); lr.anchoredPosition = new Vector2(0f, 70f);
            var img = line.GetComponent<Image>();
            img.color = new Color(1f, 0.83f, 0.45f, 0.25f); img.raycastTarget = false;
        }

        /// <summary>参数行：左标签右对齐、右数值左对齐。斑马纹隔行微差，四行以上不串行。</summary>
        private void Row(string label, string value, float y, int index)
        {
            var go = new GameObject("Row", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(400f, 38f); rt.anchoredPosition = new Vector2(0f, y);
            var img = go.GetComponent<Image>();
            img.color = index % 2 == 0
                ? new Color(0.118f, 0.128f, 0.148f, 1f)
                : new Color(0.142f, 0.153f, 0.175f, 1f);
            img.raycastTarget = false;
            Txt(rt, label, new Vector2(-138f, 0f), new Vector2(112f, 30f), 14f, new Color(0.55f, 0.57f, 0.60f, 1f), TextAlignmentOptions.Right);
            Txt(rt, value, new Vector2(38f, 0f), new Vector2(232f, 30f), 18f, new Color(0.92f, 0.90f, 0.86f, 1f), TextAlignmentOptions.Left);
        }

        private static void Txt(RectTransform parent, string text, Vector2 pos, Vector2 size, float fontSize, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject("T", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size; rt.anchoredPosition = pos;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text; tmp.fontSize = fontSize; tmp.color = color;
            tmp.alignment = align; tmp.raycastTarget = false;
        }

        /// <summary>卡内按钮。primary 为主操作，暖底金字；其余为次级，冷灰底。三个同权会让用户不知道该点哪个。</summary>
        private void Btn(string label, string pieceId, Vector2 pos, Vector2 size, bool primary = false)
        {
            var go = new GameObject("Btn_" + pieceId, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size; rt.anchoredPosition = pos;
            var img = go.GetComponent<Image>();
            img.color = primary
                ? new Color(0.215f, 0.180f, 0.130f, 0.95f)
                : new Color(0.145f, 0.156f, 0.175f, 0.95f);
            img.raycastTarget = false;
            Txt(rt, label, Vector2.zero, new Vector2(size.x, size.y - 6f), 16f,
                primary ? new Color(1f, 0.87f, 0.60f, 1f) : new Color(0.949f, 0.937f, 0.914f, 1f),
                TextAlignmentOptions.Center);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(size.x, size.y, 12f);
            go.AddComponent<Sp01Piece>().pieceId = pieceId;
        }
    }
}
