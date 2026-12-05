using System.Linq;
using ShotField.RuntimeUI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.EditorTools
{
    internal static class Rc2WorkspaceVerifier
    {
        [MenuItem("ShotField/Verifiers/RC2/Check welcome choices")]
        private static void VerifyWelcomeChoices()
        {
            RequirePlayMode();
            Check("welcome open", WelcomeHubOverlay.IsOpen);
            Check("no preview image", GameObject.Find("ViewfinderPreview") == null);
            bool saved = WelcomeHubProjectState.HasSavedProject();
            var resume = GameObject.Find("ContinueBtn");
            Check("continue entry always shown", resume != null);
            Check("continue enabled only with local save",
                resume != null && resume.GetComponent<Button>().IsInteractable() == saved);
            var skip = GameObject.Find("SkipGuideBtn").GetComponent<RectTransform>();
            Check("skip button height", skip.rect.height >= 44f);
            var ai = ShotField.Core.DeepSeekConfig.Load();
            Debug.Log($"[WELCOME-FLOW] saved={saved} onlineConfigured={ai != null && ai.IsConfigured}");
        }

        [MenuItem("ShotField/Verifiers/RC2/Check scale round trip")]
        private static void VerifyScaleRoundTrip()
        {
            RequirePlayMode();
            if (WelcomeHubOverlay.IsOpen) Click("NewIdeaBtn");
            var table = Object.FindAnyObjectByType<TabletopDirector>();
            Check("opens in 1:1", table.currentMode == TabletopDirector.ScaleMode.Immersive1to1);
            Check("1:1 roots isolated", table.sceneRoot1to1.gameObject.activeInHierarchy &&
                !table.tabletopProxyRoot.gameObject.activeInHierarchy);
            var follower = Object.FindObjectsByType<TabletopProxyFollower>(FindObjectsInactive.Include)
                .FirstOrDefault(item => item.director == table && item.actor != null);
            Check("miniature has an actor binding", follower != null && follower.proxy != null);
            var actor = follower.actor;
            var start = actor.position;
            var rotation = actor.rotation;
            var library = Object.FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include).library;
            table.SwitchMode(TabletopDirector.ScaleMode.TabletopMini);
            Check("1:20 roots isolated", table.tabletopProxyRoot.gameObject.activeInHierarchy &&
                !table.sceneRoot1to1.gameObject.activeInHierarchy);
            var target = start + new Vector3(0.25f, 0f, 0.10f);
            follower.proxy.position = table.WorldToTabletop(target);
            table.SyncProxyToWorld(follower.proxy, actor);
            table.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
            try
            {
                Check("same actor after 1:20 position edit", Vector3.Distance(actor.position, target) < 0.001f);
                Check("same shot library", library != null &&
                    library == Object.FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include).library);
            }
            finally { actor.SetPositionAndRotation(start, rotation); }
        }

        [MenuItem("ShotField/Verifiers/RC2/Show tabletop")]
        private static void ShowTabletop()
        {
            RequirePlayMode();
            Object.FindAnyObjectByType<DirectorDockPanel>()?.Close();
            Object.FindAnyObjectByType<TabletopDirector>().SwitchMode(TabletopDirector.ScaleMode.TabletopMini);
        }

        [MenuItem("ShotField/Verifiers/RC2/Open saved story")]
        private static void OpenSavedStory()
        {
            RequirePlayMode();
            Click("ContinueBtn");
            var bench = Object.FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include);
            var saved = bench != null && bench.library != null
                ? bench.library.Shots.Count(shot => shot.savedRevision > 0) : 0;
            Debug.Log($"[RC2-CALLBACK] welcome={WelcomeHubOverlay.IsOpen} scope={WelcomeHubProjectState.CurrentScope} " +
                $"scriptChars={WelcomeHubProjectState.PendingScriptText.Length} passports={saved}");
        }

        [MenuItem("ShotField/Verifiers/RC2/Enter full-scale set")]
        private static void EnterFullScale()
        {
            RequirePlayMode();
            Object.FindAnyObjectByType<DirectorDockPanel>().OpenTab(1);
            Click("Enter1to1Btn");
        }

        [MenuItem("ShotField/Verifiers/RC2/Check camera controls")]
        private static void VerifyCameraControls()
        {
            RequirePlayMode();
            Object.FindAnyObjectByType<DirectorDockPanel>().OpenTab(2);
            var tabletop = Object.FindAnyObjectByType<TabletopDirector>();
            Check("1:1", tabletop.currentMode == TabletopDirector.ScaleMode.Immersive1to1);
            var bench = Object.FindAnyObjectByType<SpatialWorkbench>();
            var camera = bench.library.ShotCamera;
            var shooter = Object.FindAnyObjectByType<CameraShootingConsole>();
            Check("director camera independent", camera != null && camera != Camera.main);
            int expectedSlot = 0;
            foreach (string button in new[] { "Cam1Btn", "Cam2Btn", "Cam3Btn" })
            {
                Click(button);
                Check(button, shooter.ActiveSlot == expectedSlot++);
            }
            foreach (string button in new[] { "PresetWide", "PresetTwo", "PresetClose", "PresetFollow" })
            {
                Click(button);
                Debug.Log($"[RC2-CAMERA] {button} slot={shooter.ActiveSlot + 1} " +
                    $"fov={camera.fieldOfView:F1} style={shooter.Style}");
            }
            var stabilizer = camera.GetComponent<SteadicamDriver>();
            Check("steadicam writeback", stabilizer != null && stabilizer.applyToCamera &&
                stabilizer.Mode == CameraStabilizerMode.Steadicam);
            Click("GridBtn");
            Check("framing grid", shooter.FramingVisible && GameObject.Find("MonitorFramingGrid") != null);
        }

        [MenuItem("ShotField/Verifiers/RC2/Check timeline controls")]
        private static void VerifyTimelineControls()
        {
            RequirePlayMode();
            var workspace = Object.FindAnyObjectByType<ThreeCardWorkspace>();
            workspace.HideAll();
            Object.FindAnyObjectByType<DirectorDockPanel>().OpenTab(3);
            Click("OpenTlCardBtn");
            var timeline = workspace.GetCard(ThreeCardWorkspace.TimelineId).GetComponent<TimelineCardView>();
            Check("5 visible tracks", timeline.ActiveTrackCount == 5);
            int previous = timeline.ClipCount;
            Click("AddClipPlus");
            Check("new clip", timeline.ClipCount == previous + 1);
            Click("Play");
            Check("playing", Object.FindAnyObjectByType<DirectorTimeline>().isPlaying);
            Click("Pause");
            Click("CompareScriptBtn");
            Check("source script panel", GameObject.Find("RawTxt") != null);
        }

        [MenuItem("ShotField/Verifiers/RC2/Open export page")]
        private static void OpenExportPage()
        {
            RequirePlayMode();
            var workspace = Object.FindAnyObjectByType<ThreeCardWorkspace>();
            workspace.HideAll();
            var compare = GameObject.Find("CloseCompare");
            if (compare != null) Click("CloseCompare");
            Object.FindAnyObjectByType<DirectorDockPanel>().OpenTab(4);
        }

        [MenuItem("ShotField/Verifiers/RC2/Check export controls")]
        private static void VerifyExportControls()
        {
            RequirePlayMode();
            Click("ExportLocalBtn");
            var info = GameObject.Find("ExportInfo").GetComponent<TMPro.TMP_Text>();
            Check("reference ZIP written", info.text.Contains("已保存"));
            Click("ExportVideoBtn");
            Check("video reaches Android platform guard", info.text.Contains("Android"));
        }

        private static void RequirePlayMode()
        {
            if (!Application.isPlaying) throw new System.InvalidOperationException("Use Play Mode.");
        }

        private static void Click(string name)
        {
            var button = Object.FindObjectsByType<Button>()
                .FirstOrDefault(candidate => candidate.name == name && candidate.IsInteractable());
            if (button == null) throw new System.InvalidOperationException("Active button unavailable: " + name);
            button.onClick.Invoke();
            Debug.Log("[RC2-CALLBACK] " + name);
        }

        private static void Check(string name, bool condition)
        {
            if (!condition) throw new System.InvalidOperationException("[RC2-VERIFY] FAIL " + name);
            Debug.Log("[RC2-VERIFY] PASS " + name);
        }
    }
}
