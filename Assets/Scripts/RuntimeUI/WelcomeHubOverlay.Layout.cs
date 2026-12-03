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
            var main = CreateWelcomeTarget(parent, "NewIdeaBtn", new Vector2(0f, 40f), new Vector2(446f, 74f), OnNewIdeaClicked, GoldText);
            SpatialGlass.Apply(main.GetComponent<Image>(), GoldText, 28f);
            RuntimeUiFactory.CreateTmpLabel(main, "NewIdeaTitle", "我有一个想法", 30,
                Vector2.zero, new Vector2(400f, 54f), DarkInk, FontStyle.Bold)
                .overflowMode = TextOverflowModes.Overflow;
            bool hasSaved = WelcomeHubProjectState.HasSavedProject();
            CreateSecondary(parent, "CasesBtn", "开始教程", "跟着案例拍一遍", hasSaved ? -142f : 0f, () => ShowCasesView(true));
            if (hasSaved)
                CreateSecondary(parent, "ContinueBtn", "继续之前的剧本", "恢复本机保存的进度", 142f, OnContinueClicked);
            var skip = CreateWelcomeTarget(parent, "SkipGuideBtn", new Vector2(240f, -142f), new Vector2(170f, 52f),
                () => { FirstRunOperationCard.MarkGuideSkipped(); OpenWorkspace(TabletopDirector.ScaleMode.Immersive1to1); });
            SpatialGlass.Apply(skip.GetComponent<Image>(), EntryBg, 22f);
            RuntimeUiFactory.CreateTmpLabel(skip, "Label", "跳过引导", 21, Vector2.zero, new Vector2(154f, 46f), WarmWhite, FontStyle.Bold);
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
            var target = CreateWelcomeTarget(parent, name, new Vector2(x, -53f), new Vector2(266f, 62f), action,
                new Color32(43, 44, 47, 240));
            SpatialGlass.Apply(target.GetComponent<Image>(), new Color32(43, 44, 47, 240), 28f);
            RuntimeUiFactory.CreateTmpLabel(target, "EntryTitle", title, 20, new Vector2(0f, 12f), new Vector2(250f, 34f), WarmWhite)
                .overflowMode = TextOverflowModes.Overflow;
            RuntimeUiFactory.CreateTmpLabel(target, "Sub", subtitle, 16, new Vector2(0f, -14f), new Vector2(250f, 24f), WarmWhite);
        }
    }
}
