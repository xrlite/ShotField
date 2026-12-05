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
            // 三入口常驻（V4.0）：没存档时「继续」不消失，改为置灰 + 说明，避免入口时有时无。
            CreateSecondary(parent, "CasesBtn", "开始教程", "跟着案例拍一遍", -142f, () => ShowCasesView(true));
            var resume = CreateSecondary(parent, "ContinueBtn", "继续我的项目",
                hasSaved ? "恢复本机保存的进度" : "还没有项目，从创意或案例开始", 142f, OnContinueClicked);
            if (!hasSaved) DimEntry(resume);
            var skip = CreateWelcomeTarget(parent, "SkipGuideBtn", new Vector2(240f, -142f), new Vector2(170f, 52f),
                () => { FirstRunOperationCard.MarkGuideSkipped(); OpenWorkspace(TabletopDirector.ScaleMode.Immersive1to1); });
            SpatialGlass.Apply(skip.GetComponent<Image>(), EntryBg, 22f);
            RuntimeUiFactory.CreateTmpLabel(skip, "Label", "跳过引导", 21, Vector2.zero, new Vector2(154f, 46f), WarmWhite, FontStyle.Bold);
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

        private static RectTransform CreateWelcomeTarget(Transform parent, string name, Vector2 pos, Vector2 size,
            UnityEngine.Events.UnityAction action, Color? background = null)
        {
            var go = RuntimeUiFactory.CreatePanel(parent, name, background ?? new Color32(35, 38, 43, 3), pos, size);
            var button = go.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(action);
            return (RectTransform)go.transform;
        }

        private static RectTransform CreateSecondary(Transform parent, string name, string title, string subtitle,
            float x, UnityEngine.Events.UnityAction action)
        {
            var target = CreateWelcomeTarget(parent, name, new Vector2(x, -53f), new Vector2(266f, 62f), action,
                new Color32(43, 44, 47, 240));
            SpatialGlass.Apply(target.GetComponent<Image>(), new Color32(43, 44, 47, 240), 28f);
            RuntimeUiFactory.CreateTmpLabel(target, "EntryTitle", title, 20, new Vector2(0f, 12f), new Vector2(250f, 34f), WarmWhite)
                .overflowMode = TextOverflowModes.Overflow;
            RuntimeUiFactory.CreateTmpLabel(target, "Sub", subtitle, 16, new Vector2(0f, -14f), new Vector2(250f, 24f), WarmWhite);
            return target;
        }

        /// <summary>空态入口：按钮不可点、底色与文字降为中性灰，仍保持可见与可读（≥7:1 不追，空态只求不误导）。</summary>
        private static void DimEntry(RectTransform target)
        {
            target.GetComponent<Button>().interactable = false;
            var image = target.GetComponent<Image>();
            image.color = new Color(image.color.r, image.color.g, image.color.b, image.color.a * 0.55f);
            var gray = new Color32(168, 170, 174, 255);
            foreach (var label in target.GetComponentsInChildren<TMP_Text>()) label.color = gray;
        }
    }
}
