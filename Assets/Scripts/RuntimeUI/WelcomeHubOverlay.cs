using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>V4 四规范色空间欢迎浮层：单主行动 + 两次级入口，平面底色与 Outline，无高频玻璃。</summary>
    [DefaultExecutionOrder(32000)]
    public sealed partial class WelcomeHubOverlay : MonoBehaviour
    {
        private const float WorldScale = 0.00135f;
        private static readonly Color WarmWhite = new Color(0.949f, 0.937f, 0.914f, 1f);
        private static readonly Color BgColor = new Color(0.137f, 0.149f, 0.169f, 0.94f);
        private static readonly Color GoldBg = new Color(0.788f, 0.663f, 0.380f, 0.96f);
        private static readonly Color GoldSoftBg = new Color(0.949f, 0.937f, 0.914f, 0.10f);
        private static readonly Color SlateBg = new Color(0.541f, 0.561f, 0.588f, 0.92f);
        private static readonly Color GoldText = new Color(0.788f, 0.663f, 0.380f, 1f);
        private static readonly Color DarkInk = new Color(0.137f, 0.149f, 0.169f, 1f);
        private static readonly Color SubInk = new Color(0.949f, 0.937f, 0.914f, 0.92f);
        private static readonly Color OutlineGold = new Color(0.788f, 0.663f, 0.380f, 0.55f);

        public static bool IsOpen { get; private set; }
        private Transform _head;
        private GameObject _panel, _mainGroup, _casesGroup;
        private TMP_Text _statusLabel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EditorCameraFallback.Ensure();
            if (FindAnyObjectByType<WelcomeHubOverlay>(FindObjectsInactive.Include) != null || Camera.main == null) return;
            var go = new GameObject("WelcomeHubOverlay", typeof(RectTransform), typeof(Canvas), typeof(TrackedDeviceGraphicRaycaster));
            go.AddComponent<WelcomeHubOverlay>().Build(Camera.main);
        }

        private void Build(Camera cam)
        {
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvas.sortingOrder = 20;
            _head = cam.transform;
            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(760f, 410f);
            rt.localScale = new Vector3(WorldScale, WorldScale, WorldScale);
            _panel = RuntimeUiFactory.CreatePanel(rt, "WelcomePanel", BgColor, Vector2.zero, rt.sizeDelta);
            AddOutline(_panel.GetComponent<Image>(), OutlineGold);
            _panel.AddComponent<SpatialUiMotion>();
            var root = _panel.transform;
            RuntimeUiFactory.CreateTmpLabel(root, "Title", "镜场 今天拍什么", 28, new Vector2(0f, 162f), new Vector2(680f, 44f), GoldText, FontStyle.Bold);
            RuntimeUiFactory.CreateTmpLabel(root, "Subtitle", "挑一个故事，或者写下你自己的故事。", 16, new Vector2(0f, 126f), new Vector2(680f, 28f), SubInk);
            BuildMainEntries(root);
            BuildCasesView(root);
            _casesGroup.SetActive(false);
            _statusLabel = RuntimeUiFactory.CreateTmpLabel(root, "HubStatus", "今天想拍什么？", 14, new Vector2(-80f, -168f), new Vector2(520f, 30f), GoldText);
            CreateEntryButton(root, "SkipHubBtn", "先去沙盘看看", SlateBg, DarkInk, new Vector2(280f, -168f), new Vector2(148f, 34f), 13, CloseOverlay);
            CreateEntryButton(root, "ResetHubBtn", "移到眼前", SlateBg, DarkInk, new Vector2(282f, -134f), new Vector2(144f, 30f), 13, RecallToFront);
            SpatialUiMotion.AttachButtonMotion(_panel);
            IsOpen = true;
            UpdatePose(true);
            PlayRevealThenLock();
            var introFade = FindAnyObjectByType<StudioFadeTransition>();
            if (introFade != null) { introFade.PlayIntro(IntroHoldSeconds); StudioIntroLights.Play(IntroHoldSeconds); }
            DiagBuild();
        }

        private void BuildMainEntries(Transform root)
        {
            _mainGroup = RuntimeUiFactory.CreatePanel(root, "MainGroup", Color.clear, new Vector2(0f, -14f), new Vector2(710f, 250f));
            _mainGroup.GetComponent<Image>().raycastTarget = false;
            bool hasSaved = WelcomeHubProjectState.HasSavedProject();
            CreateCard(_mainGroup.transform, "NewIdeaBtn", "我有一个创意", "从一句话开始\n什么故事都行",
                !hasSaved ? GoldBg : SlateBg, !hasSaved ? DarkInk : DarkInk, new Vector2(-150f, 0f), new Vector2(380f, 220f), OnNewIdeaClicked);
            CreateCard(_mainGroup.transform, "CasesBtn", "从案例开始", "先看一段现成的戏\n再换别的故事",
                !hasSaved ? GoldSoftBg : SlateBg, !hasSaved ? GoldText : DarkInk, new Vector2(205f, 54f), new Vector2(270f, 94f), () => ShowCasesView(true));
            string contSub = hasSaved ? "恢复上次保存的项目进度\n与分镜护照状态" : "这里还空着\n先去拍第一场";
            CreateCard(_mainGroup.transform, "ContinueBtn", "继续我的项目", contSub,
                hasSaved ? GoldBg : SlateBg, hasSaved ? DarkInk : DarkInk, new Vector2(205f, -54f), new Vector2(270f, 94f), OnContinueClicked);
        }

        private void BuildCasesView(Transform root)
        {
            _casesGroup = RuntimeUiFactory.CreatePanel(root, "CasesGroup", Color.clear, new Vector2(0f, -14f), new Vector2(710f, 250f));
            _casesGroup.GetComponent<Image>().raycastTarget = false;
            var t = _casesGroup.transform;
            CreateEntryButton(t, "BackBtn", "← 返回入口", SlateBg, DarkInk, new Vector2(-276f, 98f), new Vector2(124f, 34f), 14, () => ShowCasesView(false));
            RuntimeUiFactory.CreateTmpLabel(t, "CasesHeader", "挑一个故事，随时能换", 15, new Vector2(70f, 98f), new Vector2(520f, 32f), SubInk);
            CreateEntryButton(t, "CaseLetterBtn", "《桌上的信》 一封信，两个人，一间屋子", GoldBg, DarkInk, new Vector2(0f, 36f), new Vector2(660f, 52f), 16, OnSelectLetterDemo);
            CreateEntryButton(t, "CaseSciFiBtn", "《星轨漂流》 太空里，一次交接", GoldSoftBg, GoldText, new Vector2(0f, -26f), new Vector2(660f, 44f), 14, () => OnSelectGenreStarter("外景 科幻太空舱：宇航员在失重走廊交接能源核心。"));
            CreateEntryButton(t, "CaseXianxiaBtn", "《云巅问道》 云海之上，两人拔剑", SlateBg, DarkInk, new Vector2(-168f, -82f), new Vector2(322f, 42f), 13, () => OnSelectGenreStarter("外景 仙侠山巅：剑修在云海悬崖前拔剑对峙。"));
            CreateEntryButton(t, "CaseChaseBtn", "《霓虹极速》 夜街深处，两车交错", SlateBg, DarkInk, new Vector2(168f, -82f), new Vector2(322f, 42f), 13, () => OnSelectGenreStarter("外景 城市夜街追车：两辆车在立交桥下高速交错。"));
        }

        private static void AddOutline(Image image, Color color)
        {
            var outline = image.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(2f, 2f);
        }

        private static void CreateCard(Transform parent, string name, string title, string sub,
            Color bg, Color fg, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var go = RuntimeUiFactory.CreatePanel(parent, name, bg, pos, size);
            AddOutline(go.GetComponent<Image>(), OutlineGold);
            var btn = go.AddComponent<Button>();
            btn.onClick.AddListener(onClick);
            bool compact = size.y < 150f;
            RuntimeUiFactory.CreateTmpLabel(go.transform, "Title", title, compact ? 16 : 24,
                compact ? new Vector2(0f, 18f) : new Vector2(0f, 46f),
                compact ? new Vector2(size.x - 24f, 30f) : new Vector2(size.x - 40f, 40f), fg, FontStyle.Bold);
            RuntimeUiFactory.CreateTmpLabel(go.transform, "Sub", sub, compact ? 11 : 14,
                compact ? new Vector2(0f, -18f) : new Vector2(0f, -28f),
                compact ? new Vector2(size.x - 24f, 42f) : new Vector2(size.x - 40f, 88f), fg);
        }

        private static void CreateEntryButton(Transform parent, string name, string text, Color bg, Color fg,
            Vector2 pos, Vector2 size, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var go = RuntimeUiFactory.CreatePanel(parent, name, bg, pos, size);
            AddOutline(go.GetComponent<Image>(), new Color(0.949f, 0.937f, 0.914f, 0.18f));
            var btn = go.AddComponent<Button>();
            btn.onClick.AddListener(onClick);
            RuntimeUiFactory.CreateTmpLabel(go.transform, "Label", text, fontSize, Vector2.zero,
                size - new Vector2(16f, 6f), fg, FontStyle.Bold);
        }

        private void ShowCasesView(bool show)
        {
            if (_mainGroup != null) _mainGroup.SetActive(!show);
            if (_casesGroup != null) _casesGroup.SetActive(show);
            if (_statusLabel != null)
                _statusLabel.text = show ? "挑一个故事，随时能换" : "今天想拍什么？";
        }

        private void OnNewIdeaClicked()
        {
            WelcomeHubProjectState.BeginNewIdea();
            CloseOverlay();
            FindAnyObjectByType<DirectorDockPanel>()?.OpenScriptInput("", "请输入你的创意或剧本，点击「1. 拆解时间/地点/人物」");
        }

        private void OnSelectLetterDemo()
        {
            WelcomeHubProjectState.BeginLetterDemoCase();
            CloseOverlay();
            FindAnyObjectByType<DirectorDockPanel>()?.OpenScriptInput(
                WelcomeHubProjectState.LetterDemoScript, "已载入示范案例《桌上的信》，可直接拆解或修改");
        }

        private void OnSelectGenreStarter(string starterScript)
        {
            WelcomeHubProjectState.BeginNewIdea(starterScript, nonInterior: true);
            CloseOverlay();
            FindAnyObjectByType<DirectorDockPanel>()?.OpenScriptInput(
                starterScript, "场景已备好，写下你的第一句");
        }

        private void OnContinueClicked()
        {
            if (WelcomeHubProjectState.TryRestoreSavedProject(out string status))
            {
                CloseOverlay();
                FindAnyObjectByType<DirectorDockPanel>()?.OpenScriptInput(WelcomeHubProjectState.PendingScriptText, status);
                return;
            }
            if (_statusLabel != null) _statusLabel.text = status;
        }

        private void CloseOverlay()
        {
            IsOpen = false;
            Destroy(gameObject);
        }

        private void OnDestroy() => IsOpen = false;

        private void Update()
        {
            if (XrAiConnectionView.IsAnyPanelOpen) { CloseOverlay(); return; }
            if ((_head == null || _head.position.y < 0.30f) && Camera.main != null) _head = Camera.main.transform;
            UpdatePose(false);
        }

        private void UpdatePose(bool snap)
        {
            if (_head == null) return;
            TickPanelPose(snap);
        }
    }
}
