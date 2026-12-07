using System;
using System.IO;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public enum LaunchEntryMode
    {
        None = 0,
        NewIdea = 1,
        DemoCase = 2,
        ContinueProject = 3
    }

    /// <summary>
    /// 欢迎页三入口与通用项目状态管理：
    /// 负责识别非室内题材、检测本地已保存项目/护照，以及恢复最近项目进度。
    /// </summary>
    public static partial class WelcomeHubProjectState
    {
        private const string HasSavedKey = "ShotField.HasSavedProject.v1";
        private const string LastScriptKey = "ShotField.LastScript.v1";
        private const string NonInteriorKey = "ShotField.NonInterior.v1";
        private const string ProjectIdKey = "ShotField.RecentProjectId.v1";

        public const string HubStatus = "";
        public const string CasesStatus = "挑一个故事，随时能换";
        public const string NewIdeaStatus = "写下创意或剧本，再点「拆解剧本」。";
        public const string LetterStatus = "已载入示范案例《桌上的信》，可直接拆解或修改";
        public const string GenreStatus = "场景已备好，写下你的第一句";

        public const string LetterDemoTitle = "《桌上的信》";
        public const string LetterDemoScript =
            "《桌上的信》\n第1场 内景 客厅 日\n桌上放着一封未拆开的信，茶几横在中央。\n老张：这封信你看了吗？\n小李：还没，我不敢看。";

        // 题材关键词表已迁到 TabletopScopeDetector（三态判定唯一真源），此处不再保留副本。

        public static LaunchEntryMode CurrentMode { get; private set; } = LaunchEntryMode.None;
        public static string CurrentProjectId { get; private set; } = Guid.NewGuid().ToString("N");
        public static string PendingScriptText { get; private set; } = string.Empty;
        /// <summary>P0-2：外部分享（ACTION_SEND / 文字分享）暂存的剧本，供欢迎页带入输入框，取用后清空。</summary>
        public static string ExternalDraft { get; private set; } = string.Empty;

        public static void SetExternalDraft(string rawScript)
        {
            ExternalDraft = (rawScript ?? string.Empty).Trim();
            if (ExternalDraft.Length > 0) BeginNewIdea(ExternalDraft);
        }

        public static string TakeExternalDraft()
        {
            string carried = ExternalDraft;
            ExternalDraft = string.Empty;
            return carried;
        }
        // 冷启动展示室内微缩片场。选择项目后，仍由入口或题材更新范围。
        public static bool IsNonInteriorScope { get; private set; }
        /// <summary>B6：底座三态（客厅 / 街景 / 中性网格）。IsNonInteriorScope 由它派生，别单独改。</summary>
        public static TabletopScope CurrentScope { get; private set; } = TabletopScope.Interior;

        /// <summary>写 scope + 同步非室内布尔 + 驱动底座。所有入口必须走这里，避免两处口径打架。</summary>
        public static void SetScope(TabletopScope scope)
        {
            CurrentScope = scope;
            IsNonInteriorScope = scope != TabletopScope.Interior;
            TabletopSetComposer.SetScope(scope);
        }

        public static bool HasSavedProject()
        {
            if (PlayerPrefs.GetInt(HasSavedKey, 0) == 1 &&
                (!string.IsNullOrWhiteSpace(PlayerPrefs.GetString(LastScriptKey, string.Empty)) ||
                 HasStoredStage() || HasSavedTimeline(PlayerPrefs.GetString(ProjectIdKey)))) return true;
            var index = GetSavedShotIndex();
            return index == null ? ReadPassports(null) > 0 : ReadIndexedPassports(index, null) > 0;
        }

        public static void BeginNewIdea(string starterScript = "", bool nonInterior = true)
        {
            StartRecentShotIndex();
            CurrentProjectId = Guid.NewGuid().ToString("N");
            CurrentMode = LaunchEntryMode.NewIdea;
            CaseResource = string.Empty;
            UnifiedProjectState.Current.BindProjectStage(CurrentProjectId, StageReference.IndoorLiving);
            PendingScriptText = starterScript ?? string.Empty;
            // 显式 false ⇒ 客厅；true ⇒ 由题材判三态（追车/城市→街景，科幻/仙侠→中性，卧室题材→客厅）。
            SetScope(nonInterior ? TabletopScopeDetector.Detect(PendingScriptText) : TabletopScope.Interior);
        }

        public static void BeginLetterDemoCase()
        {
            StartRecentShotIndex();
            CurrentProjectId = Guid.NewGuid().ToString("N");
            CurrentMode = LaunchEntryMode.DemoCase;
            CaseResource = string.Empty;
            UnifiedProjectState.Current.BindProjectStage(CurrentProjectId, StageReference.IndoorLiving);
            PendingScriptText = LetterDemoScript;
            SetScope(TabletopScope.Interior);
        }

        public static bool DetectNonInteriorScope(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return false;
            return TabletopScopeDetector.Detect(rawText) != TabletopScope.Interior;
        }

        public static bool SaveProjectMetadata(string scriptText, bool nonInterior)
        {
            if (!SaveProjectTimeline()) return false;
            IsNonInteriorScope = nonInterior;
            PlayerPrefs.SetInt(HasSavedKey, 1);
            PendingScriptText = (scriptText ?? string.Empty).Trim();
            PlayerPrefs.SetString(LastScriptKey, PendingScriptText);
            PlayerPrefs.SetInt(NonInteriorKey, nonInterior ? 1 : 0);
            PlayerPrefs.SetString(ProjectIdKey, CurrentProjectId);
            SaveEditableCase();
            if (_recentShots != null) PlayerPrefs.SetString(RecentShotsKey, JsonUtility.ToJson(_recentShots));
            PlayerPrefs.Save();
            return true;
        }

        public static bool TryRestoreSavedProject(out string status)
        {
            if (!HasSavedProject())
            {
                status = "还没有保存的故事，先挑一个故事或写下你的创意。";
                return false;
            }

            CurrentMode = LaunchEntryMode.ContinueProject;
            CaseResource = PlayerPrefs.GetString(CaseResourceKey);
            string savedId = PlayerPrefs.GetString(ProjectIdKey);
            CurrentProjectId = string.IsNullOrEmpty(savedId) ? Guid.NewGuid().ToString("N") : savedId;
            if (string.IsNullOrEmpty(CaseResource))
                UnifiedProjectState.Current.BindProjectStage(CurrentProjectId, StageReference.IndoorLiving);
            string savedScript = PlayerPrefs.GetString(LastScriptKey, string.Empty);
            bool nonInterior = PlayerPrefs.GetInt(NonInteriorKey, 0) == 1;
            PendingScriptText = savedScript;
            // 存档只落了"是否室内"一个比特，这里按剧本回推三态（追车→街景会被正确还原）。
            SetScope(nonInterior ? TabletopScopeDetector.Detect(savedScript) : TabletopScope.Interior);

            _recentShots = GetSavedShotIndex();
            int restoredShots = RestorePassportsIntoLibrary();
            if (restoredShots > 0 || !string.IsNullOrEmpty(savedScript) || HasStoredStage() || HasSavedTimeline(CurrentProjectId))
            {
                status = restoredShots > 0
                    ? $"已恢复项目：{restoredShots} 个镜头护照{(string.IsNullOrEmpty(savedScript) ? "" : "及上次剧本")}"
                    : "已打开上次保存的项目";
                return true;
            }

            status = "没有找到可恢复的故事，请先挑一个故事或写下你的创意。";
            return false;
        }

        private static int RestorePassportsIntoLibrary()
        {
            // ShotLibrary 可能挂在未激活的工作台根上，FindAnyObjectByType 默认漏 inactive；
            // 经 SpatialWorkbench.library 取引用，保证重开能真正回填镜头库。
            var wb = UnityEngine.Object.FindAnyObjectByType<SpatialWorkbench>(UnityEngine.FindObjectsInactive.Include);
            var lib = wb != null ? wb.library : UnityEngine.Object.FindAnyObjectByType<ShotLibrary>(UnityEngine.FindObjectsInactive.Include);
            if (lib == null) return 0;
            if (_recentShots != null) return ReadIndexedPassports(_recentShots, lib);
            int count = ReadPassports(lib);
            StartRecentShotIndex();
            foreach (var shot in lib.Shots) RegisterSavedShot(shot);
            return count;
        }

        private static int ReadPassports(ShotLibrary lib)
        {
            string folder = ShotPassportStore.ProjectFolder;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return 0;
            string[] directories;
            try { directories = Directory.GetDirectories(folder); }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
            int count = 0;
            foreach (var dir in directories)
            {
                string id = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(id) || id == "AutoSave") continue;
                try
                {
                    var dto = ShotPassportStore.LoadLatest(id, folder);
                    if (dto == null) continue;
                    if (lib == null) return 1;
                    var shot = dto.ToShot();
                    if (lib.Find(shot.shotId) == null) lib.AddLoaded(shot);
                    count++;
                }
                catch (Exception) { /* 跳过不兼容或非当前场次的护照文件 */ }
            }
            return count;
        }
    }
}
