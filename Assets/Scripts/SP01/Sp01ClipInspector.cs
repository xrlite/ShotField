// 右下角「上下文属性区」：跟着当前选中的对象换内容，不再平铺所有模块按钮。
// Blender 的 Properties 就是「选谁给谁」：选演员给走位与姿态，选灯给开关/亮度/色温，
// 选机位给 A/B 与焦距；没有选中就整块收起，把右边只留给监视器。
// 边界：只呈现与派发，动作全部落到 Sp01SpatialChannel / Sp01CommandMap 同一条业务链。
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
        public string Kind { get; private set; } = "";
        public Sp01Piece Bound { get; private set; }
        public string LastNote { get; private set; } = "未选中对象";
        public bool Ready => _card != null;
        private SpatialBlockCard _card;
        private RectTransform _body;
        public void Build(Transform parent, Transform head)
        {
            if (_card != null) return;
            _card = SpatialBlockCard.Create(parent, CardId, "上下文属性", new Vector2(460f, 430f), 3, null, head);
            _body = _card.ContentRoot;
            _card.SetOpen(false);
            Sp01WorkspaceProbes.Ensure();
        }
        public void Show(bool on) { if (_card != null) _card.SetOpen(on); }
        /// <summary>与工作台同一套摆位规则：距离 / 抬升 / 偏航 / 像素比例，右侧次级视野。</summary>
        public void Place(Transform head, float distance, float y, float yawDeg, float scale)
        {
            if (_card == null || head == null) return;
            // 与主工作台同口径：以渲染相机的视线中心为原点，避免相机俯角把卡片顶出画面。
            var eye = Camera.main != null ? Camera.main.transform : head;
            var center = eye.position + eye.forward * distance;
            var pos = center + eye.right * (Mathf.Tan(yawDeg * Mathf.Deg2Rad) * distance) + Vector3.up * y;
            var look = pos - eye.position;
            if (look.sqrMagnitude < 1e-4f) look = eye.forward;
            _card.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look.normalized, Vector3.up));
            _card.transform.localScale = Vector3.one * scale;
            _card.Slot.sizeMeters = _card.PixelSize * scale;
            _card.Slot.preferredDistance = distance;
        }
        /// <summary>时间轴点片段走的旧入口：按轨类型出参数，保留兼容。</summary>
        public bool Select(string track)
        {
            Track = track == null ? "" : track.Trim();
            if (Track.Length == 0) { Bound = null; Show(false); LastNote = "未选中片段"; return false; }
            string kind = Track == "演员" ? "演员" : Track == "摄影机" ? "摄影机" : Track == "灯光" ? "灯光" : "道具";
            return Render(kind, null, Track + "轨片段");
        }
        /// <summary>选中世界里的对象：先按组件判灯/机位，再按名字判演员，其余归道具。</summary>
        public bool ShowFor(Sp01Piece piece)
        {
            Bound = piece;
            if (piece == null) { Show(false); LastNote = "未选中对象"; return false; }
            var t = piece.transform;
            var light = t.GetComponentInParent<Light>();
            var cam = t.GetComponentInParent<Camera>();
            string kind = light != null ? "灯光"
                : (cam != null || t.name.Contains("SP01ShotCam")) ? "摄影机"
                : IsCast(t) ? "演员" : "道具";
            Track = kind;
            return Render(kind, light, DisplayName(piece));
        }
        bool Render(string kind, Light light, string title)
        {
            if (_card == null) return false;
            Kind = kind;
            Clear();
            Show(true);
            Head(kind + " · " + title);
            string[] kv = Rows(kind, light);
            for (int i = 0; i < kv.Length; i++) { var p = kv[i].Split('|'); Row(p[0], p[1], 74f - i * 46f, i); }
            var acts = ActsOf(kind);
            for (int i = 0; i < 3; i++)
                Btn(acts[i, 0], acts[i, 1], new Vector2(-136f + i * 136f, -170f), new Vector2(128f, 44f), i == 0);
            LastNote = "上下文：" + kind + "/" + title;
            return true;
        }
        string[] Rows(string kind, Light light)
        {
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            var perf = FindAnyObjectByType<Sp01Performance>();
            float dur = Sp01Session.Duration;
            if (kind == "灯光" && light != null)
            {
                string warm = light.color.r >= light.color.b + 0.08f ? "暖 " : light.color.b > light.color.r + 0.08f ? "冷 " : "中性 ";
                return new[] { $"灯名|{light.name}", $"开关|{(light.enabled ? "开" : "关")}", $"亮度|{light.intensity:F2}", $"色温|{warm}{UnityEngine.ColorUtility.ToHtmlStringRGB(light.color)}" };
            }
            if (kind == "摄影机")
            {
                string camId = rig != null ? rig.ActiveCamera : "A";
                float fov = rig != null && rig.filmCamera != null ? rig.filmCamera.fieldOfView : 52f;
                var dir = FindAnyObjectByType<Sp01TakeDirector>();
                return new[] { $"机位|机位 {camId} · 双真相机", $"视场|FOV {fov:F1}°", $"取景|{(dir != null ? dir.LastVerdict : "未判")}", $"播放头|{Sp01Session.Timecode()} / {dur:F1}s" };
            }
            if (kind == "演员")
            {
                string lead = perf != null && perf.lead != null ? perf.lead.name : "LinMo";
                string pDur = perf != null ? $"{perf.duration:F1}s" : $"{dur:F1}s";
                return new[] { $"演员|{lead}", $"走位|沙盘可拖 · 撤销统一栈", $"时长|0.0 – {pDur}", $"交互|捏合抓取 / 射线选择" };
            }
            int cnt = Sp01EntityRegistry.Count;
            var prop = FindAnyObjectByType<Sp01PropStage>();
            return new[] { $"对象|{Track}", $"实体|共 {cnt} 项统一 ID", $"道具撤销|深度 {(prop != null ? prop.PropUndoDepth : 0)}", $"保存|project_doc.json" };
        }
        /// <summary>三键顺序固定：主操作在左，关闭永远在右。返回 [标签, 命令 id]。测试与取证按此读。</summary>
        static string[,] ActsOf(string kind)
        {
            if (kind == "灯光") return new[,] { { "开关", "ACT_LIGHT_TOGGLE" }, { "调亮", "ACT_LIGHT_BRIGHT" }, { "关闭", "ACT_CTX_CLOSE" } };
            if (kind == "摄影机") return new[,] { { "机位A", "ACT_CUTA" }, { "机位B", "ACT_CUTB" }, { "焦距", "ACT_FOV_CYCLE" } };
            if (kind == "演员") return new[,] { { "走位", "ACT_CAST_MOVE" }, { "姿态", "ACT_CAST_POSE" }, { "关闭", "ACT_CTX_CLOSE" } };
            return new[,] { { "只看它", "ACT_CTX_ISOLATE" }, { "都显示", "ACT_CTX_SHOWALL" }, { "关闭", "ACT_CTX_CLOSE" } };
        }
        static bool IsCast(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.name == "Cast" || p.name.StartsWith("Cast_")) return true;
            return false;
        }
        static string DisplayName(Sp01Piece p)
        {
            var n = p.gameObject.name;
            return string.IsNullOrEmpty(p.pieceId) ? n : p.pieceId;
        }
        private void Clear()
        {
            if (_body == null) return;
            for (int i = _body.childCount - 1; i >= 0; i--) Destroy(_body.GetChild(i).gameObject);
        }
        /// <summary>标题行：一行大标题 + 一条细金线，把「是谁」与「具体数值」分开。</summary>
        private void Head(string text)
        {
            var go = new GameObject("Head", typeof(RectTransform));
            go.transform.SetParent(_body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(400f, 34f); rt.anchoredPosition = new Vector2(0f, 126f);
            Txt(rt, text, Vector2.zero, new Vector2(390f, 32f), 18f, new Color(0.95f, 0.90f, 0.86f, 1f), TextAlignmentOptions.Left);
            var line = new GameObject("Rule", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(_body, false);
            var lr = (RectTransform)line.transform;
            lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
            lr.sizeDelta = new Vector2(390f, 1.5f); lr.anchoredPosition = new Vector2(0f, 104f);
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
        /// <summary>卡内按钮。primary 为主操作，暖底金字；其余为次级，冷灰底。</summary>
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
