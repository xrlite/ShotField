using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>V4 自适应云晶玻璃空间欢迎浮层：单主行动 + 两次级入口，统一走 SpatialUiKit。</summary>
    [DefaultExecutionOrder(32000)]
    public sealed partial class WelcomeHubOverlay : MonoBehaviour
    {
        private const float WorldScale = 0.00135f;

        public static bool IsOpen { get; private set; }
        /// <summary>本次运行里用户是否已经通过首屏进入项目。启动阶段的模式切换一律不算用户意图。</summary>
        public static bool HasEnteredProject { get; private set; }
        private Transform _head;
        private GameObject _panel, _mainGroup, _casesGroup;
        private TMP_Text _statusLabel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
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
            rt.sizeDelta = new Vector2(780f, 440f);
            rt.localScale = new Vector3(WorldScale, WorldScale, WorldScale);
            _panel = SpatialUiKit.Surface(rt, "WelcomePanel", Vector2.zero, rt.sizeDelta,
                SpatialUiKit.CornerWindow, SpatialUiKit.Window, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            _panel.GetComponent<Image>().raycastTarget = false;
            _panel.AddComponent<SpatialUiMotion>();
            var root = _panel.transform;
            var title = RuntimeUiFactory.CreateTmpLabel(root, "Title", "镜场 今天拍什么", (int)SpatialUiKit.Title,
                new Vector2(0f, 168f), new Vector2(700f, 48f), SpatialUiKit.TextPrimary, FontStyle.Bold);
            title.characterSpacing = 7f;
            RuntimeUiFactory.CreateTmpLabel(root, "Subtitle", "1:1 拍对话与细节  |  1:20 排大型场面",
                (int)SpatialUiKit.Subtitle, new Vector2(0f, 126f), new Vector2(680f, 34f), SpatialUiKit.TextSecondary);
            BuildMainEntries(root);
            BuildCasesView(root);
            _casesGroup.SetActive(false);
            _statusLabel = RuntimeUiFactory.CreateTmpLabel(root, "HubStatus", WelcomeHubProjectState.HubStatus,
                (int)SpatialUiKit.Caption, new Vector2(-104f, -158f), new Vector2(468f, 42f), SpatialUiKit.TextSecondary);
            SpatialUiMotion.AttachButtonMotion(_panel);
            IsOpen = true;
            UpdatePose(true);
            PlayRevealThenLock();
            var introFade = FindAnyObjectByType<StudioFadeTransition>();
            if (introFade != null) { introFade.PlayIntro(IntroHoldSeconds); StudioIntroLights.Play(IntroHoldSeconds); }
            DiagBuild();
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
            bool resume1to1 = WelcomeHubProjectState.LastMode1to1; // 先读：下面的恢复过程本身可能切模式
            if (WelcomeHubProjectState.TryRestoreSavedProject(out string status))
            {
                if (!WelcomeHubProjectState.RestoreEditableCase())
                { _statusLabel.text = "项目的案例布景无法打开"; return; }
                RestoreTimelineShots();
                // 回到用户离开时的尺度：上次在 1:1 现场就直接进现场（该题材不允许进 1:1 时退回沙盘）。
                OpenWorkspace(resume1to1 && WelcomeHubProjectState.CanResume1to1
                    ? TabletopDirector.ScaleMode.Immersive1to1 : TabletopDirector.ScaleMode.TabletopMini);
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
            HasEnteredProject = true;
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
