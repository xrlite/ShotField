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
                rt.sizeDelta = new Vector2(680f, 420f);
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
            _panel = SpatialUiKit.Surface(root, "CompareRoot", Vector2.zero, root.sizeDelta,
                SpatialUiKit.CornerWindow, SpatialUiKit.Window, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            _panel.GetComponent<Image>().raycastTarget = true;

            var title = RuntimeUiFactory.CreateTmpLabel(_panel.transform, "CompareTitle", "原剧本 × 双导演校阅对照",
                (int)SpatialUiKit.Section, new Vector2(-56f, 168f), new Vector2(500f, 44f),
                SpatialUiKit.Gold, FontStyle.Bold);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            var close = SpatialUiKit.Button(_panel.transform, "CloseCompare", "收起",
                new Vector2(262f, 168f), new Vector2(108f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Ghost, () => _panel.SetActive(false));
            var closeLbl = close.GetComponentInChildren<TMP_Text>();
            if (closeLbl != null) closeLbl.fontSize = SpatialUiKit.Subtitle;

            var leftCard = SpatialUiKit.Surface(_panel.transform, "RawScriptBox", new Vector2(-158f, -32f),
                new Vector2(300f, 300f), SpatialUiKit.CornerCard, SpatialUiKit.Card, border: true, shadow: false,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);
            _rawScriptText = RuntimeUiFactory.CreateTmpLabel(leftCard.transform, "RawTxt", "",
                (int)SpatialUiKit.Caption, Vector2.zero, new Vector2(272f, 272f), SpatialUiKit.TextPrimary);
            _rawScriptText.alignment = TextAlignmentOptions.TopLeft;

            var rightCard = SpatialUiKit.Surface(_panel.transform, "ReviewBox", new Vector2(158f, -32f),
                new Vector2(300f, 300f), SpatialUiKit.CornerCard, SpatialUiKit.Card, border: true, shadow: false,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);
            _reviewText = RuntimeUiFactory.CreateTmpLabel(rightCard.transform, "ReviewTxt", "",
                (int)SpatialUiKit.Caption, Vector2.zero, new Vector2(272f, 272f), SpatialUiKit.TextPrimary);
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
