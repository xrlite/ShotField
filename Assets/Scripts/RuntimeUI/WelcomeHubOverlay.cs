using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 空间三入口欢迎浮层（黑金磨砂玻璃质感）：
    /// 启动时引导用户选择「我有一个创意」「从案例开始」或「继续我的项目」，
    /// 不破坏既有场景层级与射线配置，选定后平滑让位。
    /// </summary>
    public sealed partial class WelcomeHubOverlay : MonoBehaviour
    {
        private static readonly Color BgColor = new Color(0.08f, 0.09f, 0.12f, 0.94f);
        private static readonly Color GoldBg = new Color(0.79f, 0.66f, 0.38f, 0.95f);
        private static readonly Color GoldSoftBg = new Color(0.24f, 0.21f, 0.15f, 0.94f);
        private static readonly Color SlateBg = new Color(0.18f, 0.20f, 0.25f, 0.92f);
        private static readonly Color GoldText = new Color(0.89f, 0.75f, 0.44f, 1f);
        private static readonly Color DarkInk = new Color(0.08f, 0.09f, 0.12f, 1f);
        private static readonly Color SubInk = new Color(0.86f, 0.85f, 0.80f, 0.92f);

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
            // B1：0.001 → 0.00135，面板世界尺寸 760×410 → 1.026×0.5535 m。
            // 锚位/重贴判据（45°/0.8s/1.5m/0.5m）全走世界坐标与度，不依赖本缩放，故无需联动改。
            // B2（2026-11-29 · WorkBuddy 模拟器实测）：0.00135 → 0.0020，世界尺寸 1.52×0.82 m。
            // 依据：pico-cli 空间截图 emu_welcome_01.png，面板在头显里只占约 27% 画幅宽，
            // 13 px 副标题的实际视角高度 ≈ 0.9°，低于可读下限，三张卡片的说明文字完全读不出。
            // 0.0020 后 20 px 标题 ≈ 1.8°、13 px 副标题 ≈ 1.2°，且 62° 画幅宽仍留有边距。
            // 只放大缩放，不动 AnchorDistance=1.25——它与 ReplaceDistance=1.5 的距离余量绑定。
            rt.localScale = Vector3.one * 0.0020f;

            _panel = RuntimeUiFactory.CreatePanel(rt, "WelcomePanel", BgColor, Vector2.zero, rt.sizeDelta);
            SpatialGlass.Apply(_panel.GetComponent<Image>(), BgColor, 28f);
            _panel.AddComponent<SpatialUiMotion>();

            var root = _panel.transform;
            // B1 实测修正：28 号 Bold 的行高需 40.6 px，原框高 40 差 0.6 px，TMP(Truncate) 直接
            // 生成 0 个字符 → 整条标题不显示。框高提到 44（实测 need 40.6），横向仍 680。
            RuntimeUiFactory.CreateTmpLabel(root, "Title", "镜场 今天拍什么", 28, new Vector2(0f, 162f), new Vector2(680f, 44f), GoldText, FontStyle.Bold);
            RuntimeUiFactory.CreateTmpLabel(root, "Subtitle", "挑一个故事，或者写下你自己的故事。", 16, new Vector2(0f, 126f), new Vector2(680f, 28f), SubInk);

            BuildMainEntries(root);
            BuildCasesView(root);
            _casesGroup.SetActive(false);

            _statusLabel = RuntimeUiFactory.CreateTmpLabel(root, "HubStatus", "今天想拍什么？", 14, new Vector2(-80f, -168f), new Vector2(520f, 30f), GoldText);
            CreateEntryButton(root, "SkipHubBtn", "先去沙盘看看", SlateBg, SubInk, new Vector2(280f, -168f), new Vector2(148f, 34f), 13, CloseOverlay);
            // 重置召回（C-1）：hub 开着时胶囊栏被 SetSuppressed 收起，那个「重置面前」点不到，故在 hub 上补一个。
            CreateEntryButton(root, "ResetHubBtn", "移到眼前", SlateBg, SubInk, new Vector2(282f, -134f), new Vector2(144f, 30f), 13, RecallToFront);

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
                !hasSaved ? GoldBg : SlateBg, !hasSaved ? DarkInk : Color.white, new Vector2(-228f, 4f), OnNewIdeaClicked);
            CreateCard(_mainGroup.transform, "CasesBtn", "从案例开始", "先看一段现成的戏\n再换别的故事",
                !hasSaved ? GoldSoftBg : SlateBg, !hasSaved ? GoldText : Color.white, new Vector2(0f, 4f), () => ShowCasesView(true));
            string contSub = hasSaved ? "恢复上次保存的项目进度\n与分镜护照状态" : "这里还空着\n先去拍第一场";
            CreateCard(_mainGroup.transform, "ContinueBtn", "继续我的项目", contSub,
                hasSaved ? GoldBg : SlateBg, hasSaved ? DarkInk : SubInk, new Vector2(228f, 4f), OnContinueClicked);
        }

        private void BuildCasesView(Transform root)
        {
            _casesGroup = RuntimeUiFactory.CreatePanel(root, "CasesGroup", Color.clear, new Vector2(0f, -14f), new Vector2(710f, 250f));
            _casesGroup.GetComponent<Image>().raycastTarget = false;
            var t = _casesGroup.transform;
            CreateEntryButton(t, "BackBtn", "← 返回入口", SlateBg, SubInk, new Vector2(-276f, 98f), new Vector2(124f, 34f), 14, () => ShowCasesView(false));
            RuntimeUiFactory.CreateTmpLabel(t, "CasesHeader", "挑一个故事，随时能换", 15, new Vector2(70f, 98f), new Vector2(520f, 32f), SubInk);
            CreateEntryButton(t, "CaseLetterBtn", "《桌上的信》 一封信，两个人，一间屋子", GoldBg, DarkInk, new Vector2(0f, 36f), new Vector2(660f, 52f), 16, OnSelectLetterDemo);
            CreateEntryButton(t, "CaseSciFiBtn", "《星轨漂流》 太空里，一次交接", GoldSoftBg, GoldText, new Vector2(0f, -26f), new Vector2(660f, 44f), 14, () => OnSelectGenreStarter("外景 科幻太空舱：宇航员在失重走廊交接能源核心。"));
            CreateEntryButton(t, "CaseXianxiaBtn", "《云巅问道》 云海之上，两人拔剑", SlateBg, SubInk, new Vector2(-168f, -82f), new Vector2(322f, 42f), 13, () => OnSelectGenreStarter("外景 仙侠山巅：剑修在云海悬崖前拔剑对峙。"));
            CreateEntryButton(t, "CaseChaseBtn", "《霓虹极速》 夜街深处，两车交错", SlateBg, SubInk, new Vector2(168f, -82f), new Vector2(322f, 42f), 13, () => OnSelectGenreStarter("外景 城市夜街追车：两辆车在立交桥下高速交错。"));
        }

        private static void CreateCard(Transform parent, string name, string title, string sub,
            Color bg, Color fg, Vector2 pos, UnityEngine.Events.UnityAction onClick)
        {
            var go = RuntimeUiFactory.CreatePanel(parent, name, bg, pos, new Vector2(212f, 206f));
            SpatialGlass.Apply(go.GetComponent<Image>(), bg, 22f);
            var btn = go.AddComponent<Button>();
            btn.onClick.AddListener(onClick);
            RuntimeUiFactory.CreateTmpLabel(go.transform, "Title", title, 20,
                new Vector2(0f, 46f), new Vector2(190f, 36f), fg, FontStyle.Bold);
            RuntimeUiFactory.CreateTmpLabel(go.transform, "Sub", sub, 13,
                new Vector2(0f, -28f), new Vector2(188f, 88f), fg);
        }

        private static void CreateEntryButton(Transform parent, string name, string text, Color bg, Color fg,
            Vector2 pos, Vector2 size, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var go = RuntimeUiFactory.CreatePanel(parent, name, bg, pos, size);
            SpatialGlass.Apply(go.GetComponent<Image>(), bg, 18f);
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
            TickPanelPose(snap);   // 锁位/重贴全在 WelcomeHubOverlay.Anchor.cs
        }
    }
}
