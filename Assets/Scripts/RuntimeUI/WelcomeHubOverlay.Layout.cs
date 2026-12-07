using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class WelcomeHubOverlay
    {
        private void BuildMainEntries(Transform root)
        {
            _mainGroup = new GameObject("MainGroup", typeof(RectTransform));
            _mainGroup.transform.SetParent(root, false);
            var parent = _mainGroup.transform;
            var main = SpatialUiKit.Button(parent, "NewIdeaBtn", "我有一个想法", new Vector2(0f, 46f),
                new Vector2(460f, 74f), SpatialUiKit.Emphasis.Primary, OnNewIdeaClicked);
            var mainLbl = main.GetComponentInChildren<TMP_Text>();
            if (mainLbl != null)
            {
                mainLbl.fontSize = 30f;
                mainLbl.overflowMode = TextOverflowModes.Overflow;
            }
            bool hasSaved = WelcomeHubProjectState.HasSavedProject();
            CreateSecondary(parent, "CasesBtn", "开始教程", "跟着案例拍一遍", -148f, () => ShowCasesView(true));
            var resume = CreateSecondary(parent, "ContinueBtn", "继续我的项目",
                hasSaved ? "恢复本机保存的进度" : "还没有项目，从创意或案例开始", 148f, OnContinueClicked);
            if (!hasSaved) DimEntry(resume);
            var skip = SpatialUiKit.Button(parent, "SkipGuideBtn", "跳过引导", new Vector2(246f, -158f),
                new Vector2(180f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                () => { FirstRunOperationCard.MarkGuideSkipped(); OpenWorkspace(TabletopDirector.ScaleMode.Immersive1to1); });
            var skipLbl = skip.GetComponentInChildren<TMP_Text>();
            if (skipLbl != null) skipLbl.fontSize = SpatialUiKit.Subtitle;
        }

        private void BuildCasesView(Transform root)
        {
            _casesGroup = new GameObject("CasesGroup", typeof(RectTransform));
            _casesGroup.layer = LayerMask.NameToLayer("UI");
            _casesGroup.transform.SetParent(root, false);
            ((RectTransform)_casesGroup.transform).sizeDelta = new Vector2(720f, 280f);
            var t = _casesGroup.transform;
            CreateCaseButton(t, "BackBtn", "← 返回入口", new Vector2(-264f, 102f), new Vector2(160f, SpatialUiKit.MinTouchHeight),
                (int)SpatialUiKit.Caption, () => ShowCasesView(false), SpatialUiKit.Emphasis.Ghost);
            RuntimeUiFactory.CreateTmpLabel(t, "CasesHeader", WelcomeHubProjectState.CasesStatus,
                (int)SpatialUiKit.Caption, new Vector2(88f, 102f), new Vector2(510f, 36f), SpatialUiKit.TextSecondary);
            CreateCaseButton(t, "CaseStoreBtn", "《五毛钱的微光》 便利店与雨夜街道", new Vector2(0f, 36f),
                new Vector2(688f, SpatialUiKit.MinTouchHeight), (int)SpatialUiKit.Subtitle,
                () => OnSelectEditableCase("DirectorCases/ConvenienceStore"));
            CreateCaseButton(t, "CaseLetterBtn", "《桌上的信》 一间屋子", new Vector2(-176f, -28f),
                new Vector2(336f, SpatialUiKit.MinTouchHeight), (int)SpatialUiKit.Caption, OnSelectLetterDemo);
            CreateCaseButton(t, "CaseSciFiBtn", "《星轨漂流》 太空交接", new Vector2(176f, -28f),
                new Vector2(336f, SpatialUiKit.MinTouchHeight), (int)SpatialUiKit.Caption,
                () => OnSelectGenreStarter("外景 科幻太空舱：宇航员在失重走廊交接能源核心。"));
            CreateCaseButton(t, "CaseXianxiaBtn", "《云巅问道》 云海之上，两人拔剑", new Vector2(-176f, -92f),
                new Vector2(336f, SpatialUiKit.MinTouchHeight), (int)SpatialUiKit.Caption,
                () => OnSelectGenreStarter("外景 仙侠山巅：剑修在云海悬崖前拔剑对峙。"));
            CreateCaseButton(t, "CaseChaseBtn", "《霓虹极速》 夜街深处，两车交错", new Vector2(176f, -92f),
                new Vector2(336f, SpatialUiKit.MinTouchHeight), (int)SpatialUiKit.Caption,
                () => OnSelectGenreStarter("外景 城市夜街追车：两辆车在立交桥下高速交错。"));
        }

        private static void CreateCaseButton(Transform parent, string name, string text, Vector2 pos,
            Vector2 size, int fontSize, UnityEngine.Events.UnityAction onClick,
            SpatialUiKit.Emphasis emphasis = SpatialUiKit.Emphasis.Secondary)
        {
            var btn = SpatialUiKit.Button(parent, name, text, pos, size, emphasis, onClick);
            var lbl = btn.GetComponentInChildren<TMP_Text>();
            if (lbl != null) lbl.fontSize = fontSize;
        }

        private static void RestoreTimelineShots()
        {
            if (WelcomeHubProjectState.RestoreProjectTimeline()) return;
            var library = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library;
            var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
            var timeline = workspace?.GetCard(ThreeCardWorkspace.TimelineId)?.GetComponent<TimelineCardView>();
            if (library == null || timeline == null) return;
            foreach (var shot in library.Shots)
                if (shot.savedRevision > 0) timeline.AddCapturedShot(shot);
        }

        private static RectTransform CreateSecondary(Transform parent, string name, string title, string subtitle,
            float x, UnityEngine.Events.UnityAction action)
        {
            var target = SpatialUiKit.Surface(parent, name, new Vector2(x, -48f), new Vector2(276f, 68f),
                SpatialUiKit.CornerCard, SpatialUiKit.Card, border: true, shadow: false,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);
            var button = target.AddComponent<Button>();
            button.targetGraphic = target.GetComponent<Image>();
            button.onClick.AddListener(action);
            RuntimeUiFactory.CreateTmpLabel(target.transform, "EntryTitle", title, (int)SpatialUiKit.Subtitle,
                new Vector2(0f, 13f), new Vector2(256f, 34f), SpatialUiKit.TextPrimary, FontStyle.Bold)
                .overflowMode = TextOverflowModes.Overflow;
            RuntimeUiFactory.CreateTmpLabel(target.transform, "Sub", subtitle, (int)SpatialUiKit.Caption,
                new Vector2(0f, -15f), new Vector2(256f, 26f), SpatialUiKit.TextSecondary);
            return (RectTransform)target.transform;
        }

        /// <summary>空态入口：按钮不可点、底色与文字降为中性灰，仍保持可见与可读。</summary>
        private static void DimEntry(RectTransform target)
        {
            target.GetComponent<Button>().interactable = false;
            var image = target.GetComponent<Image>();
            var c = SpatialUiKit.GetSurfaceColor(image);
            SpatialUiKit.SetSurfaceColor(image, new Color(c.r, c.g, c.b, c.a * 0.55f), SpatialUiKit.TokenRole.Custom);
            foreach (var label in target.GetComponentsInChildren<TMP_Text>()) label.color = SpatialUiKit.MistSilver;
        }
    }
}
