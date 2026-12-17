using System.Collections;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01GuideCard : MonoBehaviour
    {
        static Sp01GuideCard instance;
        /// <summary>V5 顶栏接管后隐藏旧的顶部三键（素材库 / 保存并返回首页 / 建景提案），避免重复入口。</summary>
        public static bool SuppressLegacyHeader;
        Transform panel, menu, browser, ideaView, settingsView;
        string[] ids = System.Array.Empty<string>();
        int selected;
        TMPro.TextMeshPro browserCaption, settingsCaption, lessonCaption;
        Sp01Piece openPiece, skipSeedButton;
        bool lesson;
        int lessonStep;

        public static bool LessonVisible =>
            instance != null && instance.lesson && instance.panel != null && instance.panel.gameObject.activeInHierarchy;

        public static void NotifyCommand(string commandId = null)
        {
            if (instance && !Sp01Projects.Home) instance.TrackTutorialCommand(commandId);
        }

        public static string Choose(string action)
        {
            if (!instance) return "工作台尚未就绪";
            if (action.StartsWith("sound")) return instance.SoundAction(action);
            if (action == "confirmEdit" || action == "cancelEdit") return instance.ResolveEdit(action);
            if (action=="assets")
            {
                var library = FindAnyObjectByType<Sp01AssetPanel>();
                if (!library) return "素材库尚未就绪";
                if (library.Requested) { library.Requested = false; return "已收起素材库"; }
                // 打开前先确认它真的显示得出来：被挡住就说明原因，不给「已打开」的假回执。
                string blocked = library.Unblock();
                if (!string.IsNullOrEmpty(blocked)) return "素材库打不开：" + blocked;
                library.Requested = true;
                return "已打开素材库，再点一次关闭";
            }
            if (action.StartsWith("plan")) return instance.PlanAction(action);
            if (action == "back") { instance.ShowView("home"); return "首页"; }
            if (action == "list") { instance.RefreshProjects(); instance.ShowView("list"); return "我的作品"; }
            if (action == "idea") { instance.ShowView("idea"); return "从想法开始"; }
            if (action == "settings") { instance.RefreshSettings(); instance.ShowView("settings"); return "AI 与凭据设置"; }
            if (action == "net") return Sp01CommandMap.Route("ACT_NET_TOGGLE");
            if (action == "lab") return Sp01CommandMap.Route("ACT_LAB_OPEN");
            if (action == "next" || action == "prev") { instance.SelectProject(action == "next" ? 1 : -1); return "选择作品"; }
            if (action == "rename" || action == "archive") return instance.PromptEdit(action);
            if (action == "ideabus" || action == "ideatemple" || action == "ideabridge" || action == "ideaclip") return Sp01Projects.OpenIdea(action.Substring(4));
            if (action == "keyllm" || action == "keytripo" || action == "clearkeys" || action == "offline")
                return instance.HandleSettingsAction(action);
            if (action == "stepnext") { instance.AdvanceStep(); return "下一步教学"; }
            if (action == "skipseed")
            {
                var stg = FindAnyObjectByType<Sp01ProjectStage>();
                if (stg != null) stg.CancelIdeaWait();
                return "已跳过 AI 等待";
            }
            if (action == "skip")
            {
                instance.lesson = false;
                if (instance.lessonCaption) instance.lessonCaption.text = "已跳过引导，可随时回首页重开";
                return "已结束引导";
            }
            return Sp01Projects.Open(action);
        }

        IEnumerator Start()
        {
            instance = this;
            // SP01 统一采用深色通透影院玻璃风，在 MR 白墙与暗厅下均保持高对比与层次感。
            SpatialUiKit.ApplyMode(true);
            sound = GetComponent<Sp01Sound>() ?? gameObject.AddComponent<Sp01Sound>();
            ApplySessionChoice();
            if (!Sp01Projects.Example && GetComponent<Sp01ProjectStage>() == null)
                gameObject.AddComponent<Sp01ProjectStage>();
            while (!Camera.main || !Sp01Root.Instance) yield return null;
            if (Sp01Projects.Home)
            {
                var rail = GetComponent<Sp01ToolRail>();
                if (rail != null) rail.SetVisible(false);
            }
            panel = Child(transform, "ProjectPanel", 0f);
            if (Sp01Projects.Home) BuildHome();
            else
            {
                EnsureTool<Sp01EditDesk>();
                EnsureTool<Sp01DeliverBar>();
                EnsureTool<Sp01AssetPanel>();
                EnsureTool<Sp01CastPath>();
                EnsureTool<Sp01CameraBubble>();
                EnsureTool<Sp01GroundingBudget>();
                EnsureTool<Sp01AudienceLab>();
                EnsureTool<Sp01LabPanel>();
                EnsureTool<Sp01NetworkPanel>();
                Sp01NetworkBridge.Ensure();
                BuildHeader();
                if (!lesson)
                {
                    BuildPlan();
                    Button(panel,"assets","素材库",-.29f,.04f,.20f);
                    skipSeedButton = Button(panel, "skipseed", "跳过AI等待", 0f, -0.046f, 0.28f);
                    if (skipSeedButton != null) skipSeedButton.gameObject.SetActive(false);
                }
                SetUiLayer(GameObject.Find("Sp01ToolRail"));
            }
            SetUiLayer(panel.gameObject);
            Position();
        }

        static void EnsureTool<T>() where T : MonoBehaviour
        {
            if (!FindAnyObjectByType<T>(FindObjectsInactive.Include))
                new GameObject("[" + typeof(T).Name + "]").AddComponent<T>();
        }

        static void SetUiLayer(GameObject root)
        {
            if (!root) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = 5;
        }

        Sp01EditDesk editDesk;
        Sp01ProjectStage projectStage;
        bool GetComponentInSceneDesk()
        {
            if (!editDesk) editDesk = FindAnyObjectByType<Sp01EditDesk>();
            return editDesk && editDesk.IsOpen;
        }

        void LateUpdate()
        {
            if (!panel || !Sp01Root.Instance) return;
            // 出片/抓帧期间必须让路：否则每帧把自己设回可见，成片里会拍进引导卡。
            if (Sp01CaptureIsolation.Suppressed)
            {
                if (panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
                return;
            }
            bool visible = !Sp01Session.Replaying && Sp01Session.Layout != Sp01WorkspaceHost.Mode.Review && !Sp01AudienceLab.ActiveReviewing && !(GetComponentInSceneDesk()) && !Sp01ExportBridge.FilmBusy && !Sp01ToolRail.Recording && !Sp01Root.Instance.IsOneToOne
                            && (lesson || Sp01Session.Layout != Sp01WorkspaceHost.Mode.Camera);   // 调机位时仅非教学页眉让位给监视器，教学第4步需保留引导与「下一步/跳过」
            if (panel.gameObject.activeSelf != visible) panel.gameObject.SetActive(visible);
            if (skipSeedButton != null)
            {
                if (!projectStage) projectStage = GetComponent<Sp01ProjectStage>() ?? FindAnyObjectByType<Sp01ProjectStage>();
                bool seeding = visible && projectStage != null && projectStage.IsSeedingIdea;
                if (skipSeedButton.gameObject.activeSelf != seeding) skipSeedButton.gameObject.SetActive(seeding);
            }
            if (!Sp01Projects.Home && !lesson && panel != null)
            {
                bool showHeader = !SuppressLegacyHeader;
                SetHeaderChild(panel, "home", showHeader);
                SetHeaderChild(panel, "assets", showHeader);
                SetHeaderChild(panel, "plan", showHeader);
            }
            if (visible && lesson && Time.frameCount % 15 == 0) RefreshLesson();
        }

        static void SetHeaderChild(Transform parent, string name, bool active)
        {
            if (parent == null) return;
            var t = parent.Find(name);
            if (t != null && t.gameObject.activeSelf != active) t.gameObject.SetActive(active);
        }

        void Position()
        {
            var cam = Camera.main;
            var volume = Sp01Root.Instance.Volume;
            if (Application.isMobilePlatform && volume)
            {
                if (Sp01Projects.Home)
                {
                    panel.localScale = Vector3.one * 1.72f;
                    panel.SetPositionAndRotation(volume.transform.position + new Vector3(0f, 0.44f, -0.72f), Quaternion.identity);
                }
                else
                {
                    // Header sits cleanly near top of the 2.4m SpatialCamera box (max y = +1.45m) without clipping.
                    panel.localScale = Vector3.one * 1.32f;
                    panel.SetPositionAndRotation(volume.transform.position + new Vector3(0f, 0.94f, -0.76f), Quaternion.identity);
                }
                return;
            }
            float depth = volume ? cam.WorldToViewportPoint(volume.transform.position).z - 0.72f : 0.85f;
            var center = new Vector3(0.5f, Sp01Projects.Home ? 0.62f : 0.915f, Mathf.Max(0.85f, depth));
            panel.localScale = Vector3.one * (Sp01Projects.Home ? 1.22f : 0.85f);
            panel.SetPositionAndRotation(cam.ViewportToWorldPoint(center), cam.transform.rotation);
        }

        void ShowView(string view)
        {
            if (soundView) soundView.gameObject.SetActive(view == "sound");
            if (editPrompt) editPrompt.gameObject.SetActive(view == "confirmEdit");
            if (view != "confirmEdit") pendingId = null;
            if (view != "settings" && clearPending) ShowClearPrompt(false);
            if (menu) menu.gameObject.SetActive(view == "home");
            if (browser) browser.gameObject.SetActive(view == "list");
            if (ideaView) ideaView.gameObject.SetActive(view == "idea");
            if (settingsView) settingsView.gameObject.SetActive(view == "settings");
        }

        static Transform Child(Transform parent, string title, float y)
        {
            var t = new GameObject(title).transform;
            t.SetParent(parent, false);
            t.localPosition = new Vector3(0f, y, -0.006f);
            return t;
        }

        static TMPro.TextMeshPro Text(Transform parent, string value, float y, float width = 0.82f, Sp01RailGfx.Role role = Sp01RailGfx.Role.Section)
        {
            var line = Child(parent, "Heading", y);
            Sp01RailGfx.Label(line, value, width, 0.068f, role);
            return line.GetComponentInChildren<TMPro.TextMeshPro>(true);
        }

        static Sp01Piece Button(Transform parent, string action, string label, float x, float y, float width, bool primary = false)
        {
            var t = Sp01RailGfx.Chip(parent, action, new Vector3(x, y, -0.009f), new Vector2(width, 0.062f),
                label, "ACT_PROJECT_" + action, Sp01RailGfx.Role.Control,
                primary ? Sp01RailGfx.Emphasis.Primary : Sp01RailGfx.Emphasis.Secondary);
            return t.GetComponent<Sp01Piece>();
        }
    }
}
