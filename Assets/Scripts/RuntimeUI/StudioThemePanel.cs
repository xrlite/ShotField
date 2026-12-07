using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ShotField.Studio;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 工作室主题选择层（2026-12-06 空间艺术指导专项）。
    /// 从导演机标题区的「工作室」入口打开；只切换 Studio Environment 这一层，
    /// 演员、道具、走位、摄影机、镜头快照与时间轴都不在它的读写范围内。
    /// </summary>
    public sealed class StudioThemePanel : MonoBehaviour
    {
        private const float PanelW = 804f;
        private const float PanelH = 312f;

        private static StudioThemePanel _instance;

        private Image[] _cardImgs;
        private Image[] _marks;
        private TMP_Text _current;

        /// <summary>在导演机画布上确保有一份主题层（默认收起，停靠在页签区下方以免遮挡顶栏与页签）。</summary>
        internal static StudioThemePanel Ensure(Transform canvasRoot)
        {
            if (_instance != null) return _instance;
            var go = new GameObject("StudioThemePanel", typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(canvasRoot, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition3D = new Vector3(0f, -72f, -10f);
            rt.sizeDelta = new Vector2(PanelW, PanelH);
            _instance = go.AddComponent<StudioThemePanel>();
            _instance.Build(rt);
            DockBackLayer.Register(() => _instance != null && _instance.gameObject.activeInHierarchy,
                () => { if (_instance != null) _instance.SetOpen(false); });
            go.SetActive(false);
            return _instance;
        }

        internal void Toggle() => SetOpen(!gameObject.activeSelf);

        internal void SetOpen(bool open)
        {
            gameObject.SetActive(open);
            if (open) RefreshThemeCards();
        }

        private void OnEnable()
        {
            StudioEnvironment.Changed += OnStudioChanged;
            if (_cardImgs != null) RefreshThemeCards();
        }

        private void OnDisable() => StudioEnvironment.Changed -= OnStudioChanged;

        private void OnStudioChanged(StudioThemeDefinition _)
        {
            if (gameObject.activeInHierarchy) RefreshThemeCards();
        }

        private void Build(RectTransform root)
        {
            var surf = SpatialUiKit.Surface(root, "ThemeSurface", Vector2.zero, new Vector2(PanelW, PanelH),
                SpatialUiKit.CornerWindow, SpatialUiKit.Window, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            surf.GetComponent<Image>().raycastTarget = true;

            var title = RuntimeUiFactory.CreateTmpLabel(root, "ThemeTitle", "工作室主题", (int)SpatialUiKit.Title,
                new Vector2(-230f, 126f), new Vector2(310f, 44f), SpatialUiKit.TextPrimary);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            title.fontStyle = FontStyles.Bold;
            var sub = RuntimeUiFactory.CreateTmpLabel(root, "ThemeSub", "换环境不改作品：演员、道具、镜头与时间轴保持原样",
                (int)SpatialUiKit.Caption, new Vector2(96f, 126f), new Vector2(460f, 34f), SpatialUiKit.TextSecondary);
            sub.alignment = TextAlignmentOptions.MidlineRight;
            SpatialUiKit.Divider(root, 98f, PanelW - 56f);

            var themes = StudioThemeDefinition.All;
            _cardImgs = new Image[themes.Length];
            _marks = new Image[themes.Length];
            for (int i = 0; i < themes.Length; i++)
            {
                int idx = i;
                var t = themes[i];
                var pos = new Vector2(-252f + (i % 3) * 252f, 44f - (i / 3) * 90f);
                var card = SpatialUiKit.Surface(root, "ThemeCard_" + t.Id, pos, new Vector2(236f, 80f),
                    SpatialUiKit.CornerControl, SpatialUiKit.Card, border: true, shadow: false,
                    useGlass: true, role: SpatialUiKit.TokenRole.Card);
                var button = card.AddComponent<Button>();
                button.targetGraphic = card.GetComponent<Image>();
                button.onClick.AddListener(() => ApplyTheme(themes[idx]));
                _cardImgs[i] = card.GetComponent<Image>();
                BuildSwatches(card.transform, t);

                var name = RuntimeUiFactory.CreateTmpLabel(card.transform, "Name", t.DisplayName, (int)SpatialUiKit.Body,
                    new Vector2(14f, 12f), new Vector2(198f, 32f), SpatialUiKit.TextPrimary);
                name.alignment = TextAlignmentOptions.MidlineLeft;
                name.fontStyle = FontStyles.Bold;
                var tag = RuntimeUiFactory.CreateTmpLabel(card.transform, "Tag", t.Tagline, (int)SpatialUiKit.Caption,
                    new Vector2(14f, -16f), new Vector2(198f, 26f), SpatialUiKit.TextSecondary);
                tag.alignment = TextAlignmentOptions.MidlineLeft;

                var mark = new GameObject("Mark", typeof(RectTransform), typeof(Image));
                mark.layer = LayerMask.NameToLayer("UI");
                mark.transform.SetParent(card.transform, false);
                var markRt = (RectTransform)mark.transform;
                markRt.anchoredPosition = new Vector2(0f, -37f);
                markRt.sizeDelta = new Vector2(72f, 3f);
                var markImg = mark.GetComponent<Image>();
                markImg.color = SpatialUiKit.Gold;
                markImg.raycastTarget = false;
                _marks[i] = markImg;
            }

            _current = RuntimeUiFactory.CreateTmpLabel(root, "ThemeCurrent", "", (int)SpatialUiKit.Subtitle,
                new Vector2(-180f, -118f), new Vector2(400f, 36f), SpatialUiKit.TextSecondary);
            _current.alignment = TextAlignmentOptions.MidlineLeft;
            SpatialUiKit.Button(root, "ThemeDoneBtn", "完成", new Vector2(316f, -118f),
                new Vector2(124f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, () => SetOpen(false));
        }

        /// <summary>每张卡片左侧三段色条：墙 / 地 / 构件，一眼看出这套皮肤的配色关系。</summary>
        private static void BuildSwatches(Transform card, StudioThemeDefinition t)
        {
            Color[] colors = { t.Wall, t.Floor, t.Trim };
            for (int i = 0; i < colors.Length; i++)
            {
                var go = new GameObject("Swatch" + i, typeof(RectTransform), typeof(Image));
                go.layer = LayerMask.NameToLayer("UI");
                go.transform.SetParent(card, false);
                var rt = (RectTransform)go.transform;
                rt.anchoredPosition = new Vector2(-106f + i * 9f, 0f);
                rt.sizeDelta = new Vector2(8f, 64f);
                var img = go.GetComponent<Image>();
                img.color = colors[i];
                img.raycastTarget = false;
            }
        }

        private void ApplyTheme(StudioThemeDefinition t)
        {
            var env = StudioEnvironment.Instance;
            if (env == null) return;
            env.Apply(t.Id);
            RefreshThemeCards();
        }

        private void RefreshThemeCards()
        {
            var env = StudioEnvironment.Instance;
            string id = env == null || env.Current == null ? "" : env.Current.Id;
            var themes = StudioThemeDefinition.All;
            for (int i = 0; i < themes.Length; i++)
            {
                bool selected = themes[i].Id == id;
                SpatialUiKit.SetSurfaceColor(_cardImgs[i],
                    selected ? SpatialUiKit.SelectedFill : SpatialUiKit.Card,
                    selected ? SpatialUiKit.TokenRole.SelectedFill : SpatialUiKit.TokenRole.Card);
                _marks[i].gameObject.SetActive(selected);
            }
            if (_current != null)
                _current.text = "当前：" + (env == null || env.Current == null ? "未加载" : env.Current.DisplayName);
        }
    }
}
