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
        private static readonly Color WarmWhite = new Color32(242, 239, 233, 255);
        private static readonly Color DarkInk = new Color32(35, 38, 43, 255);
        // 12-01 美术定版：案例条底 #2E3238 + 纸白字 #F2EFE9 = 11.23:1。
        // 原 SlateBg 底 + DarkInk 字只有 4.66:1，四条案例没有一条过 7:1，这是"糊成一团"的原因。
        private static readonly Color EntryBg = new Color32(46, 50, 56, 255);
        private static readonly Color GoldText = new Color32(201, 169, 97, 255);
        private static readonly Color BgColor = new Color32(30, 33, 38, 240);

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
            // 跳过引导必须能被射线命中：欢迎浮层显式置顶，不被 3200+ 的三卡画布遮住。
            canvas.overrideSorting = true;
            canvas.sortingOrder = 3400;
            _head = cam.transform;
            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(760f, 406f);
            rt.localScale = new Vector3(WorldScale, WorldScale, WorldScale);
            _panel = RuntimeUiFactory.CreatePanel(rt, "WelcomePanel", BgColor, Vector2.zero, rt.sizeDelta);
            _panel.GetComponent<Image>().raycastTarget = false;
            SpatialGlass.Apply(_panel.GetComponent<Image>(), BgColor, 36f);
            _panel.AddComponent<SpatialUiMotion>();
            var root = _panel.transform;
            var title = RuntimeUiFactory.CreateTmpLabel(root, "Title", "镜场 今天拍什么", 24,
                new Vector2(0f, 150f), new Vector2(680f, 48f), WarmWhite);
            title.characterSpacing = 7f;
            RuntimeUiFactory.CreateTmpLabel(root, "Subtitle", "1:1 拍对话与细节  |  1:20 排大型场面", 18,
                new Vector2(0f, 108f), new Vector2(650f, 34f), WarmWhite);
            BuildMainEntries(root);
            BuildCasesView(root);
            _casesGroup.SetActive(false);
            _statusLabel = RuntimeUiFactory.CreateTmpLabel(root, "HubStatus", WelcomeHubProjectState.HubStatus,
                16, new Vector2(-92f, -144f), new Vector2(446f, 38f), WarmWhite);
            SpatialUiMotion.AttachButtonMotion(_panel);
            IsOpen = true;
            UpdatePose(true);
            PlayRevealThenLock();
            var introFade = FindAnyObjectByType<StudioFadeTransition>();
            if (introFade != null) { introFade.PlayIntro(IntroHoldSeconds); StudioIntroLights.Play(IntroHoldSeconds); }
            DiagBuild();
        }

        private void BuildCasesView(Transform root)
        {
            _casesGroup = RuntimeUiFactory.CreatePanel(root, "CasesGroup", Color.clear, new Vector2(0f, -14f), new Vector2(710f, 250f));
            _casesGroup.GetComponent<Image>().raycastTarget = false;
            var t = _casesGroup.transform;
            CreateEntryButton(t, "BackBtn", "← 返回入口", EntryBg, WarmWhite, new Vector2(-276f, 98f), new Vector2(124f, 36f), 16, () => ShowCasesView(false));
            RuntimeUiFactory.CreateTmpLabel(t, "CasesHeader", WelcomeHubProjectState.CasesStatus, 16, new Vector2(70f, 98f), new Vector2(520f, 32f), WarmWhite);
            CreateEntryButton(t, "CaseStoreBtn", "《五毛钱的微光》 便利店与雨夜街道", EntryBg, WarmWhite, new Vector2(0f, 37f), new Vector2(660f, 48f), 18,
                () => OnSelectEditableCase("DirectorCases/ConvenienceStore"));
            CreateEntryButton(t, "CaseLetterBtn", "《桌上的信》 一间屋子", EntryBg, WarmWhite, new Vector2(-168f, -23f), new Vector2(322f, 44f), 16, OnSelectLetterDemo);
            CreateEntryButton(t, "CaseSciFiBtn", "《星轨漂流》 太空交接", EntryBg, WarmWhite, new Vector2(168f, -23f), new Vector2(322f, 44f), 16, () => OnSelectGenreStarter("外景 科幻太空舱：宇航员在失重走廊交接能源核心。"));
            CreateEntryButton(t, "CaseXianxiaBtn", "《云巅问道》 云海之上，两人拔剑", EntryBg, WarmWhite, new Vector2(-168f, -82f), new Vector2(322f, 44f), 16, () => OnSelectGenreStarter("外景 仙侠山巅：剑修在云海悬崖前拔剑对峙。"));
            CreateEntryButton(t, "CaseChaseBtn", "《霓虹极速》 夜街深处，两车交错", EntryBg, WarmWhite, new Vector2(168f, -82f), new Vector2(322f, 44f), 16, () => OnSelectGenreStarter("外景 城市夜街追车：两辆车在立交桥下高速交错。"));
        }

        private static void AddOutline(Image image, Color color)
        {
            var outline = image.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(2f, 2f);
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
                _statusLabel.text = show ? WelcomeHubProjectState.CasesStatus : WelcomeHubProjectState.HubStatus;
        }

        private void OnNewIdeaClicked()
        {
            // P0-2：外部分享进来的剧本不要被清空成空框，直接带入。
            string carried = WelcomeHubProjectState.TakeExternalDraft();
            bool hasCarried = !string.IsNullOrEmpty(carried);
            WelcomeHubProjectState.BeginNewIdea(carried, nonInterior: hasCarried);
            OpenWorkspace(TabletopDirector.ScaleMode.Immersive1to1);
            FindAnyObjectByType<DirectorDockPanel>()?.OpenScriptInput(carried,
                hasCarried ? "已带入外部导入的剧本，可直接点「拆解剧本」" : WelcomeHubProjectState.NewIdeaStatus);
        }

        private void OnSelectLetterDemo()
        {
            WelcomeHubProjectState.BeginLetterDemoCase();
            OpenWorkspace(TabletopDirector.ScaleMode.Immersive1to1);
            FindAnyObjectByType<DirectorDockPanel>()?.OpenScriptInput(
                WelcomeHubProjectState.LetterDemoScript, WelcomeHubProjectState.LetterStatus);
        }

        private void OnSelectEditableCase(string resourcePath)
        {
            var asset = Resources.Load<EditableCaseStage>(resourcePath);
            if (asset == null) { _statusLabel.text = "找不到案例布景"; return; }
            WelcomeHubProjectState.BeginEditableCase(resourcePath, asset.starterScript);
            if (!EditableCaseWorkspace.TryOpen(asset)) { _statusLabel.text = "案例布景暂时无法打开"; return; }
            OpenWorkspace(TabletopDirector.ScaleMode.TabletopMini);
            var dock = FindAnyObjectByType<DirectorDockPanel>();
            if (dock == null) return;
            dock.OpenScriptInput(asset.starterScript, "案例已打开，可重排走位和机位");
            dock.Close();
        }

        private void OnSelectGenreStarter(string starterScript)
        {
            WelcomeHubProjectState.BeginNewIdea(starterScript, nonInterior: true);
            OpenWorkspace(TabletopDirector.ScaleMode.TabletopMini);
            FindAnyObjectByType<DirectorDockPanel>()?.OpenScriptInput(
                starterScript, WelcomeHubProjectState.GenreStatus);
        }

        private void OnContinueClicked()
        {
            if (WelcomeHubProjectState.TryRestoreSavedProject(out string status))
            {
                if (!WelcomeHubProjectState.RestoreEditableCase())
                { _statusLabel.text = "项目的案例布景无法打开"; return; }
                RestoreTimelineShots();
                OpenWorkspace(!string.IsNullOrEmpty(WelcomeHubProjectState.CaseResource) ||
                    WelcomeHubProjectState.IsNonInteriorScope
                    ? TabletopDirector.ScaleMode.TabletopMini : TabletopDirector.ScaleMode.Immersive1to1);
                FindAnyObjectByType<DirectorDockPanel>()?.OpenScriptInput(TmpGlyph.Safe(WelcomeHubProjectState.PendingScriptText), status);
                return;
            }
            if (_statusLabel != null) _statusLabel.text = status;
        }

        private void OpenWorkspace(TabletopDirector.ScaleMode mode)
        {
            CloseOverlay();
            FindAnyObjectByType<TabletopDirector>()?.SwitchMode(mode);
        }

        private void CloseOverlay()
        {
            FindAnyObjectByType<FirstScreenBrandMoment>()?.DismissImmediate();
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
