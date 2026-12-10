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

        /// <summary>选中某条轨的片段：清空后按轨类型产四行参数 + 三枚只属于它的动作。</summary>
        public bool Select(string track)
        {
            if (_card == null) return false;
            Track = track == null ? "" : track.Trim();
            Clear();
            if (Track.Length == 0) { Show(false); LastNote = "未选中片段"; return false; }
            Show(true);
            Head("合 · " + Track + "轨片段");
            string[] kv; string[] acts;
            switch (Track)
            {
                case "演员":
                    kv = new[] { "出场|00:00 – 00:18", "步速|1.2 m/s · 停顿 2 处", "情绪|克制 · 视线 对手", "身份|绿衣演员" };
                    acts = new[] { "微调", "复位", "关闭" }; break;
                case "摄影机":
                    kv = new[] { "焦距|35mm · f/2.8", "机位|高 1.42m · 俯角 3°", "运镜|手持跟拍 · 24fps", "覆盖|00:00 – 00:24" };
                    acts = new[] { "取景A", "取景B", "关闭" }; break;
                case "道具":
                    kv = new[] { "物件|条纹毛巾 · 台面", "交互|拿起 → 放下", "时点|00:06 · 停留 4s", "归属|SC01 便利店" };
                    acts = new[] { "换位", "只留它", "关闭" }; break;
                case "灯光":
                    kv = new[] { "主光|街灯 2.0", "色温|3200K · 暖白", "时长|00:00 – 00:09", "补光|6 盏 · 1.10" };
                    acts = new[] { "只看它", "都显示", "关闭" }; break;
                default:
                    kv = new[] { "舞台|IndoorLiving", "氛围|夜 · 暖光溢出", "覆盖|全片 00:00 – 00:24", "预设|可编辑" };
                    acts = new[] { "只看它", "都显示", "关闭" }; break;
            }
            for (int i = 0; i < kv.Length; i++) { var p = kv[i].Split('|'); Row(p[0], p[1], 40f - i * 46f, i); }
            string[] ids = ActsOf(Track);
            for (int i = 0; i < 3; i++)
                Btn(acts[i], ids[i], new Vector2(-136f + i * 136f, -170f), new Vector2(128f, 44f), i == 0);
            LastNote = "专业参数：" + Track + "轨";
            return true;
        }

        private static string[] ActsOf(string track)
        {
            switch (track)
            {
                case "演员": return new[] { "ACT_NUDGE", "ACT_CTX_SHOWALL", "ACT_CTX_CLOSE" };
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
