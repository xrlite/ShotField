using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class DirectorDockPanel
    {
        private static readonly string[] TabNames = { "故事", "摆场", "实拍", "剪辑", "出片" };

        private void BuildHeader(Transform root)
        {
            var title = RuntimeUiFactory.CreateTmpLabel(root, "ProjectTitle", "镜场",
                (int)SpatialUiKit.Title, new Vector2(-110f, 194f), new Vector2(560f, 44f), SpatialUiKit.TextPrimary);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            title.fontStyle = FontStyles.Bold;
            var sub = RuntimeUiFactory.CreateTmpLabel(root, "ProjectSub", "一张桌子，一座片场",
                (int)SpatialUiKit.Caption, new Vector2(-110f, 162f), new Vector2(560f, 30f), SpatialUiKit.TextSecondary);
            sub.alignment = TextAlignmentOptions.MidlineLeft;
            var recenter = SpatialUiKit.Button(root, "DockCenterBtn", "归位", new Vector2(338f, 180f),
                new Vector2(104f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                () =>
                {
                    GetComponent<DirectorDockGrab>()?.SnapInFront();
                    SetStatus("面板已回到视野正前方");
                });
            var centerLabel = recenter.GetComponentInChildren<TMP_Text>();
            if (centerLabel != null) centerLabel.fontSize = SpatialUiKit.Subtitle;
            var studio = SpatialUiKit.Button(root, "DockStudioBtn", "工作室", new Vector2(218f, 180f),
                new Vector2(116f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                () =>
                {
                    StudioThemePanel.Ensure(root).Toggle();
                    SetStatus("工作室主题：换环境不改动作品");
                });
            var studioLabel = studio.GetComponentInChildren<TMP_Text>();
            if (studioLabel != null) studioLabel.fontSize = SpatialUiKit.Subtitle;
            SpatialUiKit.Divider(root, 142f, 780f);
        }

        private void BuildTabs(Transform root)
        {
            for (int i = 0; i < _pages.Length; i++)
            {
                int idx = i;
                var btn = SpatialUiKit.Button(root, "Tab_" + i, TabNames[i],
                    new Vector2(-312f + i * 156f, 108f), new Vector2(148f, SpatialUiKit.MinTouchHeight),
                    SpatialUiKit.Emphasis.Ghost, () => SelectTab(idx));
                _tabImgs[i] = btn.GetComponent<Image>();
                _tabLabels[i] = btn.GetComponentInChildren<TMP_Text>();
                _tabLabels[i].fontSize = SpatialUiKit.Body;
                _tabLabels[i].fontStyle = FontStyles.Bold;
                var marker = new GameObject("TabMark", typeof(RectTransform), typeof(Image));
                marker.layer = LayerMask.NameToLayer("UI");
                marker.transform.SetParent(btn.transform, false);
                var markerRt = (RectTransform)marker.transform;
                markerRt.anchoredPosition = new Vector2(0f, -25f);
                markerRt.sizeDelta = new Vector2(60f, 3f);
                var markerImg = marker.GetComponent<Image>();
                markerImg.color = SpatialUiKit.Gold;
                markerImg.raycastTarget = false;
                _tabMarks[i] = markerImg;
                var page = RuntimeUiFactory.CreatePanel(root, "Page_" + i, new Color(0f, 0f, 0f, 0f),
                    new Vector2(0f, -40f), new Vector2(780f, 230f));
                page.GetComponent<Image>().raycastTarget = false;
                _pages[i] = page;
            }
        }
    }
}
