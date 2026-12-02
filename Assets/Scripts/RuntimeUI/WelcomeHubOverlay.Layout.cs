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
            var table = FindAnyObjectByType<TabletopDirector>();
            var player = FindAnyObjectByType<ActorTakePlayer>();
            var metadata = RuntimeUiFactory.CreateTmpLabel(parent, "FilmReadout", string.Empty,
                16, new Vector2(0f, 146f), new Vector2(620f, 25f), WarmWhite);
            metadata.characterSpacing = 4f;

            var main = CreateWelcomeTarget(parent, "NewIdeaBtn", new Vector2(0f, 2f), new Vector2(420f, 208f), OnNewIdeaClicked, EntryBg);
            RuntimeUiFactory.CreateTmpLabel(main, "NewIdeaTitle", "从一句话开始", 28,
                new Vector2(0f, 86f), new Vector2(400f, 40f), GoldText, FontStyle.Bold)
                .overflowMode = TextOverflowModes.Overflow;
            var preview = main.gameObject.AddComponent<WelcomeTabletopPreview>();

            var raw = new GameObject("ViewfinderPreview", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            raw.gameObject.layer = LayerMask.NameToLayer("UI");
            raw.transform.SetParent(main, false);
            raw.rectTransform.anchoredPosition = Vector2.zero;
            raw.rectTransform.sizeDelta = new Vector2(350f, 130f);
            raw.raycastTarget = false;
            preview.Bind(table, raw, metadata, player);

            for (int side = -1; side <= 1; side += 2)
            for (int edge = -1; edge <= 1; edge += 2)
            {
                DrawViewfinderLine(main, new Vector2(side * 170f, edge * 68f), new Vector2(22f, 2f));
                DrawViewfinderLine(main, new Vector2(side * 180f, edge * 58f), new Vector2(2f, 22f));
            }

            RuntimeUiFactory.CreateTmpLabel(main, "Sub", "写下你的故事，开始排演", 16,
                new Vector2(0f, -86f), new Vector2(400f, 24f), WarmWhite);
            CreateSecondary(parent, "CasesBtn", "跟着案例拍一遍", "先排练一段现成的戏", -142f, () => ShowCasesView(true));
            string hint = WelcomeHubProjectState.HasSavedProject()
                ? "恢复已保存的项目与镜头" : "这里还空着，先去拍第一场";
            CreateSecondary(parent, "ContinueBtn", "继续上次的故事", hint, 142f, OnContinueClicked);
            var skip = CreateWelcomeTarget(parent, "SkipGuideBtn", new Vector2(285f, -188f), new Vector2(110f, 44f),
                () => { FirstRunOperationCard.MarkGuideSkipped(); CloseOverlay(); });
            RuntimeUiFactory.CreateTmpLabel(skip, "Label", "跳过引导", 16, Vector2.zero, new Vector2(110f, 32f), SlateBg);
        }

        private static void DrawViewfinderLine(Transform parent, Vector2 pos, Vector2 size)
        {
            RuntimeUiFactory.CreatePanel(parent, "ViewfinderCorner", GoldText, pos, size)
                .GetComponent<Image>().raycastTarget = false;
        }

        private static void RestoreTimelineShots()
        {
            var library = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library;
            var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
            var timeline = workspace?.GetCard(ThreeCardWorkspace.TimelineId)?.GetComponent<TimelineCardView>();
            if (library == null || timeline == null) return;
            foreach (var shot in library.Shots)
                if (shot.savedRevision > 0) timeline.AddCapturedShot(shot);
        }

        private static RectTransform CreateWelcomeTarget(Transform parent, string name, Vector2 pos, Vector2 size,
            UnityEngine.Events.UnityAction action, Color? background = null)
        {
            var go = RuntimeUiFactory.CreatePanel(parent, name, background ?? new Color32(35, 38, 43, 3), pos, size);
            var button = go.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(action);
            return (RectTransform)go.transform;
        }

        private static void CreateSecondary(Transform parent, string name, string title, string subtitle,
            float x, UnityEngine.Events.UnityAction action)
        {
            var target = CreateWelcomeTarget(parent, name, new Vector2(x, -138f), new Vector2(266f, 62f), action,
                new Color32(43, 44, 47, 240));
            SpatialGlass.Apply(target.GetComponent<Image>(), new Color32(43, 44, 47, 240), 28f);
            RuntimeUiFactory.CreateTmpLabel(target, "EntryTitle", title, 20, new Vector2(0f, 12f), new Vector2(250f, 34f), WarmWhite)
                .overflowMode = TextOverflowModes.Overflow;
            RuntimeUiFactory.CreateTmpLabel(target, "Sub", subtitle, 16, new Vector2(0f, -14f), new Vector2(250f, 24f), WarmWhite);
        }
    }
}
