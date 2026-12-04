using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 审片与导轨旁的「原剧本对照窗口」：
    /// 左侧显示原始剧本，右侧显示导演 A（戏剧化分镜）与导演 B（原文忠实度校阅）对照结论。
    /// </summary>
    public sealed class ScriptCompareSidePanel : MonoBehaviour
    {
        private static readonly Color BgColor = new Color32(35, 38, 43, 242);
        private static readonly Color CardBg = new Color32(46, 50, 56, 240);
        private static readonly Color WarmWhite = new Color32(242, 239, 233, 255);
        private static readonly Color GoldColor = new Color32(201, 169, 97, 255);

        public static string LatestReviewSummary { get; private set; } =
            "完成剧本拆解后，可在这里查看实际分镜建议与校阅结果。";

        private GameObject _panel;
        private TMP_Text _rawScriptText;
        private TMP_Text _reviewText;

        public static void SetReviewSummary(string summary)
        {
            if (!string.IsNullOrWhiteSpace(summary)) LatestReviewSummary = summary;
            var existing = FindAnyObjectByType<ScriptCompareSidePanel>(FindObjectsInactive.Include);
            if (existing != null) existing.RefreshContent();
        }

        public static ScriptCompareSidePanel ToggleNear(Transform anchor)
        {
            var panel = FindAnyObjectByType<ScriptCompareSidePanel>(FindObjectsInactive.Include);
            if (panel == null)
            {
                var go = new GameObject("ScriptCompareSideCanvas", typeof(RectTransform), typeof(Canvas),
                    typeof(TrackedDeviceGraphicRaycaster));
                var rt = (RectTransform)go.transform;
                rt.sizeDelta = new Vector2(640f, 380f);
                rt.localScale = Vector3.one * 0.0012f;
                var canvas = go.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = Camera.main;
                canvas.sortingOrder = 110;
                panel = go.AddComponent<ScriptCompareSidePanel>();
                panel.Build(rt);
            }
            bool next = !panel._panel.activeSelf;
            panel._panel.SetActive(next);
            if (next)
            {
                panel.RefreshContent();
                panel.PlaceBeside(anchor);
            }
            return panel;
        }

        private void Build(RectTransform root)
        {
            _panel = RuntimeUiFactory.CreatePanel(root, "CompareRoot", BgColor, Vector2.zero, root.sizeDelta);
            SpatialGlass.Apply(_panel.GetComponent<Image>(), BgColor, 20f);
            var rim = _panel.AddComponent<Outline>();
            rim.effectColor = new Color(0.95f, 0.94f, 0.91f, 0.24f);
            rim.effectDistance = new Vector2(1f, -1f);

            RuntimeUiFactory.CreateTmpLabel(_panel.transform, "CompareTitle", "原剧本 × 双导演校阅对照", 20,
                new Vector2(-40f, 158f), new Vector2(500f, 36f), GoldColor, FontStyle.Bold);
            RuntimeUiFactory.CreateTmpButton(_panel.transform, "CloseCompare", "收起",
                new Vector2(260f, 158f), new Vector2(88f, 36f), CardBg, () => _panel.SetActive(false));

            var leftCard = RuntimeUiFactory.CreatePanel(_panel.transform, "RawScriptBox", CardBg,
                new Vector2(-152f, -18f), new Vector2(288f, 290f));
            _rawScriptText = RuntimeUiFactory.CreateTmpLabel(leftCard.transform, "RawTxt", "", 16,
                Vector2.zero, new Vector2(264f, 266f), WarmWhite);
            _rawScriptText.alignment = TextAlignmentOptions.TopLeft;

            var rightCard = RuntimeUiFactory.CreatePanel(_panel.transform, "ReviewBox", CardBg,
                new Vector2(152f, -18f), new Vector2(288f, 290f));
            _reviewText = RuntimeUiFactory.CreateTmpLabel(rightCard.transform, "ReviewTxt", "", 16,
                Vector2.zero, new Vector2(264f, 266f), WarmWhite);
            _reviewText.alignment = TextAlignmentOptions.TopLeft;

            _panel.SetActive(false);
        }

        private void RefreshContent()
        {
            string raw = string.IsNullOrWhiteSpace(WelcomeHubProjectState.PendingScriptText)
                ? "【原始剧本】\n尚未输入剧本"
                : "【原始剧本】\n" + TmpGlyph.Safe(WelcomeHubProjectState.PendingScriptText);
            if (_rawScriptText != null) _rawScriptText.text = raw;
            if (_reviewText != null) _reviewText.text = "【双导演校阅】\n" + LatestReviewSummary;
        }

        private void PlaceBeside(Transform anchor)
        {
            if (anchor != null)
            {
                transform.position = anchor.position + anchor.right * 0.68f;
                transform.rotation = anchor.rotation * Quaternion.Euler(0f, -14f, 0f);
                return;
            }
            if (Camera.main != null)
            {
                var cam = Camera.main.transform;
                transform.position = cam.position + cam.forward * 1.05f + cam.right * 0.45f;
                transform.rotation = Quaternion.LookRotation(transform.position - cam.position, Vector3.up);
            }
        }
    }
}
