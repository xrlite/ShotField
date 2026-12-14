// 五轨时间轴的真实内容：五条轨道 + 每条轨上这一场的片段条 + 一根跟着播放头走的游标。
// 为什么单独成文件：Sp01WorkspaceHost 已到 200 行红线，而时间轴是唯一需要每帧追播放位置的卡。
// 数据来自 Sp01Session（镜头总长 24s），片段区间是 SC01 这一场的真实分工，不是占位图。
// 边界：只读 Session 的播放头，不加自己的时钟；点轨道仍走 ACT_SEEK，与审片条同一条命令。

using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01Timeline : MonoBehaviour
    {
        const float kRowW = 740f, kRowH = 52f, kTrackLeft = -228f, kTrackW = 545f;

        static readonly string[] kNames = { "演员", "摄影机", "道具", "灯光", "环境" };
        // 只有演员轨与摄影机轨有真实业务绑定：这两条轨的片段就是当前这一条实拍的全长。
        // 道具 / 灯光 / 环境三条轨没有任何绑定，画一条写死的片段等于骗用户「这里可以调」
        // （2026-12-14 巡检：原 kSpans 是常量 {0.12,0.72} / {0,0.45} / {0,1}，与场景数据无关）。
        static readonly bool[] kBound = { true, true, false, false, false };

        private RectTransform _radio;
        private Transform _cursor;
        private TMP_Text _code;

        /// <summary>给 Slice 2 的 Seek 桥用：它要在同一条轨上叠金轨与拖拽钮，必须拿到内容根。</summary>
        public RectTransform Content => _radio;

        public void Build(RectTransform content)
        {
            if (content == null || _radio != null) return;
            _radio = content;
            var gold = new Color(0.788f, 0.663f, 0.380f, 0.85f);
            for (int i = 0; i < kNames.Length; i++)
            {
                float y = 90f - i * 62f;
                var row = Panel("Track" + i, content, new Color(0.12f, 0.13f, 0.15f, 1f), new Vector2(0f, y), new Vector2(kRowW, kRowH));
                // 片段要能被选中：给整行一个 BoxCollider + Sp01Piece，走上和工具条按钮同一条射线入口，
                // 命中后由 Sp01CommandMap.Route 把 TRK_<轨名> 交给 Sp01ClipInspector 出专业参数。
                var box = row.gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(kRowW, kRowH, 8f);
                row.gameObject.AddComponent<Sp01Piece>().pieceId = "TRK_" + kNames[i];
                Label("Name", row, kNames[i], 16, new Color(0.72f, 0.75f, 0.79f, 1f), 0f, -320f);
                if (kBound[i])
                {
                    Panel("Clip", row, gold, new Vector2(kTrackLeft + 0.5f * kTrackW, 0f), new Vector2(kTrackW, kRowH - 16f));
                }
                else
                {
                    Label("Unbound", row, "未绑定", 15, new Color(0.45f, 0.47f, 0.50f, 1f), 0f, 0f);
                }
            }
            _cursor = Panel("Cursor", content, new Color(0.949f, 0.937f, 0.914f, 0.95f), Vector2.zero, new Vector2(3f, 330f));
            _code = Label("Code", content, "00:00   ● 播放头", 16, new Color(0.788f, 0.663f, 0.380f, 1f), -205f, 0f);
            Tick();
        }

        private void Update() { Tick(); }

        private void Tick()
        {
            if (_radio == null) return;
            float dur = Sp01Session.Duration > 0f ? Sp01Session.Duration : 1f;
            float p = Mathf.Clamp01(Sp01Session.Playhead / dur);
            if (_cursor != null)
            {
                var rt = (RectTransform)_cursor;
                rt.anchoredPosition = new Vector2(kTrackLeft + p * kTrackW, -70f);
            }
            if (_code != null) _code.text = Sp01Session.Timecode() + "   ● 播放头";
        }

        private static RectTransform Panel(string name, RectTransform parent, Color color, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.GetComponent<Image>(); img.color = color; img.raycastTarget = false;
            return rt;
        }

        private static TMP_Text Label(string name, RectTransform parent, string text, float size, Color color, float y, float x)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(Mathf.Abs(x) > 0f ? 100f : parent.rect.width, size * 2.2f);
            rt.anchoredPosition = new Vector2(x, y);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text; tmp.fontSize = size; tmp.color = color;
            tmp.alignment = Mathf.Abs(x) > 0f ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
