using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01GuideCard
    {
        static bool? offlineChoice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearSessionChoice() => offlineChoice = null;

        void ApplySessionChoice()
        {
            if (offlineChoice.HasValue && FindAnyObjectByType<Sp01AiBridge>() is { } ai)
                ai.forceOffline = offlineChoice.Value;
        }

        void BuildHome()
        {
            Sp01RailGfx.Plate("Surface", panel, new Vector2(0.96f, 0.66f), SpatialUiKit.Window, 0.015f, SpatialUiKit.CornerWindow);
            BuildMainMenu();
            BuildIdeaView();
            BuildProjectsBrowser();
            BuildSettingsView();
            BuildSoundAndConfirm();
            ShowView("home");
        }

        void BuildMainMenu()
        {
            menu = Child(panel, "Home", 0f);
            Text(menu, "镜场 · ShotField", 0.245f, 0.84f, Sp01RailGfx.Role.Title);
            Text(menu, "一张桌子，一座片场 · 走进你想拍的故事", 0.180f, 0.84f, Sp01RailGfx.Role.Caption);
            Sp01RailGfx.Quad("BrandRule", menu, new Vector2(0.24f, 0.0025f), SpatialUiKit.Gold, -0.001f)
                .localPosition = new Vector3(0f, 0.142f, -0.001f);
            Button(menu, "idea", "从想法开始 · AI 建景", 0f, 0.078f, 0.78f, true);
            Button(menu, "blank", "+ 新建空白作品", -0.265f, -0.004f, 0.25f);
            Button(menu, "demo", "示例 · 五毛便利店", 0f, -0.004f, 0.25f);
            Button(menu, "coastal", "示例 · 海岸果冻岛", 0.265f, -0.004f, 0.25f);
            Button(menu, "learn", "30秒上手 · 拍第一镜", -0.20f, -0.086f, 0.38f);
            Button(menu, "settings", "设置 · 模型与声音", 0.20f, -0.086f, 0.38f);
            ids = Sp01Projects.List();
            if (ids.Length > 0) Button(menu, "list", "继续创作 · 我的作品", 0f, -0.172f, 0.78f);
            else Text(menu, "创作自动保存至本机 · 无网无 Key 均可使用", -0.172f, 0.82f, Sp01RailGfx.Role.Caption);
            if (Application.isMobilePlatform)
                Text(menu, "冷启后请待空间通道预热完成再点选", -0.245f, 0.82f, Sp01RailGfx.Role.Caption);
        }

        void BuildIdeaView()
        {
            ideaView = Child(panel, "Idea", 0f);
            Text(ideaView, "从一句想法开始 · 选择故事开拍", 0.22f, 0.84f, Sp01RailGfx.Role.Section);
            Text(ideaView, "优先联网时剧本会发送给模型服务，可在设置切换离线", 0.155f, 0.84f, Sp01RailGfx.Role.Caption);
            Button(ideaView, "ideabus", "雨夜末班车（公交站 · 双人交接）", 0f, 0.065f, 0.78f, true);
            Button(ideaView, "ideatemple", "山寺清晨 · 提灯", -0.20f, -0.015f, 0.38f);
            Button(ideaView, "ideabridge", "廊桥微光 · 水岸", 0.20f, -0.015f, 0.38f);
            Button(ideaView, "ideaclip", "使用剪贴板中的剧本", 0f, -0.095f, 0.78f);
            Button(ideaView, "back", "返回首页", 0f, -0.175f, 0.36f);
        }

        void BuildProjectsBrowser()
        {
            browser = Child(panel, "Projects", 0f);
            Text(browser, "继续创作 · 我的作品", 0.225f, 0.84f, Sp01RailGfx.Role.Section);
            browserCaption = Text(browser, "暂无作品", 0.125f, 0.84f, Sp01RailGfx.Role.Body);
            openPiece = Button(browser, "open", "打开选中作品", 0f, 0.010f, 0.78f, true);
            Button(browser, "prev", "上一个", -0.285f, -0.075f, 0.17f);
            Button(browser, "rename", "换名", -0.095f, -0.075f, 0.17f);
            Button(browser, "archive", "移出列表", 0.095f, -0.075f, 0.17f);
            Button(browser, "next", "下一个", 0.285f, -0.075f, 0.17f);
            Button(browser, "back", "返回首页", 0f, -0.165f, 0.36f);
            RefreshProjects();
        }

        Sp01Piece clearKeyButton, offlineButton;
        bool clearPending;

        void ShowClearPrompt(bool pending)
        {
            clearPending = pending;
            offlineButton.GetComponentInChildren<TMPro.TextMeshPro>(true).text = pending ? "确认清除两项" : "联网 / 离线模式";
            clearKeyButton.GetComponentInChildren<TMPro.TextMeshPro>(true).text = pending ? "取消" : "清除本机 Key";
        }

        void BuildSettingsView()
        {
            settingsView = Child(panel, "Settings", 0f);
            Text(settingsView, "AI 模型与偏好（密钥仅存本机，不随包分发）", 0.245f, 0.84f, Sp01RailGfx.Role.Section);
            settingsCaption = Text(settingsView, "", 0.150f, 0.84f, Sp01RailGfx.Role.Caption);
            Button(settingsView, "keyllm", "配置大模型 Key", -0.20f, 0.055f, 0.38f);
            Button(settingsView, "keytripo", "配置 Tripo 3D Key", 0.20f, 0.055f, 0.38f);
            offlineButton = Button(settingsView, "offline", "联网 / 离线模式", -0.20f, -0.025f, 0.38f);
            clearKeyButton = Button(settingsView, "clearkeys", "清除本机 Key", 0.20f, -0.025f, 0.38f);
            Button(settingsView, "net", "联机同场", -0.20f, -0.105f, 0.38f);
            Button(settingsView, "lab", "实验室 · 观众试看", 0.20f, -0.105f, 0.38f);
            Button(settingsView, "sound", "音乐与环境声", -0.20f, -0.185f, 0.38f, true);
            Button(settingsView, "back", "返回首页", 0.20f, -0.185f, 0.38f);
            RefreshSettings();
        }

        void RefreshProjects()
        {
            ids = Sp01Projects.List();
            if (ids.Length == 0)
            {
                if (browserCaption) browserCaption.text = "当前暂无已保存作品，请返回新建";
                if (openPiece) openPiece.pieceId = "ACT_PROJECT_blank";
                return;
            }
            selected = Mathf.Clamp(selected, 0, ids.Length - 1);
            SelectProject(0);
        }

        void SelectProject(int step)
        {
            if (ids == null || ids.Length == 0) { RefreshProjects(); return; }
            selected = (selected + step + ids.Length) % ids.Length;
            if (browserCaption) browserCaption.text = $"{Sp01Projects.Detail(ids[selected])}  ({selected + 1}/{ids.Length})";
            if (openPiece) openPiece.pieceId = "ACT_PROJECT_" + ids[selected];
        }

        string RenameSelected()
        {
            if (ids == null || ids.Length == 0) return "暂无可改名作品";
            string msg = Sp01Projects.Rename(ids[selected]);
            SelectProject(0);
            return msg;
        }

        string ArchiveSelected()
        {
            if (ids == null || ids.Length == 0) return "暂无可移出作品";
            string msg = Sp01Projects.Archive(ids[selected]);
            RefreshProjects();
            return msg;
        }

        void RefreshSettings()
        {
            if (!settingsCaption) return;
            ShowClearPrompt(false);
            var llm = DeepSeekConfig.Load();
            var tripo = TripoConfig.Load();
            var ai = FindAnyObjectByType<Sp01AiBridge>();
            bool off = ai != null && ai.forceOffline;
            settingsCaption.text = $"DeepSeek：{LocalAiConfig.Mask(llm?.ApiKey)} ｜ Tripo：{LocalAiConfig.Mask(tripo?.ApiKey)}\n模式：{(off ? "强制离线规则" : "优先在线（无网自动离线）")}";
        }

        string HandleSettingsAction(string action)
        {
            if (clearPending)
            {
                RefreshSettings();
                if (action != "offline") return "已取消清除";
                action = "confirmClear";
            }
            if (action == "offline")
            {
                var ai = FindAnyObjectByType<Sp01AiBridge>();
                if (ai != null) offlineChoice = ai.forceOffline = !ai.forceOffline;
                RefreshSettings();
                return ai != null && ai.forceOffline ? "已切为强制离线规则" : "已切为优先在线模式";
            }
            if (action == "clearkeys")
            {
                if (string.IsNullOrEmpty(DeepSeekConfig.Load()?.ApiKey) && string.IsNullOrEmpty(TripoConfig.Load()?.ApiKey))
                {
                    settingsCaption.text = "未配置密钥，无需清除";
                    return settingsCaption.text;
                }
                ShowClearPrompt(true);
                settingsCaption.text = "清除本机 DeepSeek 与 Tripo 密钥？清除后需重新配置";
                return settingsCaption.text;
            }
            if (action == "confirmClear")
            {
                LocalAiConfig.SaveApiKey("deepseek", "");
                LocalAiConfig.SaveApiKey("tripo", "");
                FindAnyObjectByType<Sp01AiBridge>()?.SnapshotConfig();
                RefreshSettings();
                return "已清除本机保存的测试密钥";
            }
            string raw = (GUIUtility.systemCopyBuffer ?? "").Trim();
            if (string.IsNullOrEmpty(raw)) return "剪贴板为空，请先复制 Key";
            if (action == "keyllm")
            {
                if (!raw.StartsWith("sk-")) return "DeepSeek Key 格式不匹配（应为 sk- 开头）";
                LocalAiConfig.SaveApiKey("deepseek", raw);
                FindAnyObjectByType<Sp01AiBridge>()?.SnapshotConfig();
                RefreshSettings();
                return "DeepSeek Key 已存入本机隔离区";
            }
            if (!raw.StartsWith("tsk_")) return "Tripo Key 格式不匹配（应为 tsk_ 开头）";
            LocalAiConfig.SaveApiKey("tripo", raw);
            FindAnyObjectByType<Sp01AiBridge>()?.SnapshotConfig();
            RefreshSettings();
            return "Tripo Key 已存入本机隔离区";
        }
    }
}
