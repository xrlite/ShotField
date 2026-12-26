using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ShotField.Core;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    /// <summary>
    /// Round 2 验收：双栏精品设置中心（5 分类 / 分段·开关·滑块持久化 / 三轨开放模型 / 二次确认清 Key /
    /// 模型内存管理 / 首页与片场同一实例），并留存 5 个标签页截图。
    /// </summary>
    [TestFixture]
    public sealed class V5SettingsCenterTests
    {
        const string OutDir = @"F:\pico\05_验证记录\2026-12\20261218_r2_settings";
        const int MissingPref = int.MinValue;
        string _createdProject;
        object _priorOfflineChoice;
        bool _restoredChoice;
        object _priorStorageOverride;
        bool _restoredStorage;
        bool _priorIgnoreLogs;
        string _priorMode = "Beginner";
        readonly Dictionary<string, int> _prefs = new Dictionary<string, int>();
        byte[] _credBytes, _legacyBytes;
        bool _hadCred, _hadLegacy;

        static readonly string[] PrefKeys =
        {
            "SP01.Settings.Bg", "SP01.Settings.DeskHeight", "SP01.Settings.DeskTilt", "SP01.Settings.Quality",
            "SP01.Settings.Comfort", "SP01.Settings.Snap", "SP01.Sound.song", "SP01.Sound.volume",
            "SP01.Sound.ambience", "SP01.Sound.effects", "SP01.Memory.AutoEvict", "SP01.Memory.BudgetStep",
            "ShotField.V5.UxMode", "labs.multiplayer", "labs.audience", "labs.offline", "labs.mr", "labs.onlineGen", "labs.confirmed"
        };

        static Type T(string name)
        {
            var t = PlayModeTestHelpers.FindTypeByName(name);
            Assert.IsNotNull(t, "Missing type " + name);
            return t;
        }

        static object Get(Type t, object target, string name)
        {
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            if (p != null) return p.GetValue(target);
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            return f != null ? f.GetValue(target) : null;
        }

        static object Call(Type t, object target, string name, params object[] args)
        {
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
            {
                if (m.Name != name || m.GetParameters().Length != (args != null ? args.Length : 0)) continue;
                return m.Invoke(target, args);
            }
            Assert.Fail("Missing method " + t.Name + "." + name + "/" + (args != null ? args.Length : 0));
            return null;
        }

        static IEnumerator WaitFrames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static List<string> CollectTexts(Transform root)
        {
            var list = new List<string>();
            if (root == null) return list;
            foreach (var tmp in root.GetComponentsInChildren<TMP_Text>(false))
                if (tmp != null && tmp.enabled && !string.IsNullOrWhiteSpace(tmp.text)) list.Add(tmp.text);
            return list;
        }

        static void AssertNoOverflow(Transform root, string label)
        {
            Assert.IsNotNull(root, label + " root missing");
            foreach (var tmp in root.GetComponentsInChildren<TMP_Text>(false))
            {
                if (tmp == null || !tmp.enabled || string.IsNullOrWhiteSpace(tmp.text)) continue;
                Assert.IsFalse(tmp.isTextOverflowing, label + " 文字溢出: " + tmp.text);
            }
        }

        static bool HasText(List<string> texts, string needle)
        {
            for (int i = 0; i < texts.Count; i++) if (texts[i] != null && texts[i].Contains(needle)) return true;
            return false;
        }

        static Component FindPiece(string id)
        {
            var pieceT = T("Sp01Piece");
            foreach (var o in UnityEngine.Object.FindObjectsByType(pieceT, FindObjectsInactive.Exclude))
            {
                var c = o as Component;
                if (c != null && (Get(pieceT, c, "pieceId") as string) == id) return c;
            }
            return null;
        }

        static bool PieceSelected(string id)
        {
            var p = FindPiece(id);
            if (p == null) return false;
            var st = p.GetComponent(T("Sp01ChipState"));
            return st != null && (bool)Get(st.GetType(), st, "selected");
        }

        static void RenderCapture(string fileName, Camera cam)
        {
            Assert.IsNotNull(cam, "Camera missing for capture");
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            Directory.CreateDirectory(OutDir);
            string path = Path.Combine(OutDir, fileName);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.Destroy(rt);
            UnityEngine.Object.Destroy(tex);
            Debug.Log("[V5SET] capture " + path);
        }

        static IEnumerator Capture(string fileName)
        {
            yield return null;
            RenderCapture(fileName, Camera.main);
        }

        void BackupFile(string path, out byte[] bytes, out bool existed)
        {
            existed = File.Exists(path);
            bytes = existed ? File.ReadAllBytes(path) : null;
        }

        void RestoreFile(string path, byte[] bytes, bool existed)
        {
            try
            {
                if (existed) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, bytes); }
                else if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e) { Debug.LogWarning("[V5SET] restore file failed " + e.GetType().Name); }
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _priorIgnoreLogs = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            _prefs.Clear();
            for (int i = 0; i < PrefKeys.Length; i++) _prefs[PrefKeys[i]] = PlayerPrefs.HasKey(PrefKeys[i]) ? PlayerPrefs.GetInt(PrefKeys[i]) : MissingPref;
            BackupFile(LocalAiConfig.PersistentPath, out _credBytes, out _hadCred);
            BackupFile(LocalAiConfig.LegacyPersistentPath, out _legacyBytes, out _hadLegacy);
            var guideT = PlayModeTestHelpers.FindTypeByName("Sp01GuideCard");
            var choice = guideT?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
            if (choice != null) { _priorOfflineChoice = choice.GetValue(null); choice.SetValue(null, true); _restoredChoice = true; }
            var expT = PlayModeTestHelpers.FindTypeByName("V5ProductExperience");
            if (expT != null) _priorMode = Get(expT, null, "IsProMode") is bool pro && pro ? "Pro" : "Beginner";
            LabFeatureFlags.SetOfflineDemo(true);
            string dir = Path.Combine(Path.GetTempPath(), "shotfield_v5_r2_settings");
            Directory.CreateDirectory(dir);
            var slotsT = PlayModeTestHelpers.FindTypeByName("V5ModelSlots");
            if (slotsT != null)
            {
                var f = slotsT.GetField("StorageRootOverride", BindingFlags.Public | BindingFlags.Static);
                if (f != null) { _priorStorageOverride = f.GetValue(null); f.SetValue(null, dir); _restoredStorage = true; Call(slotsT, null, "ResetCache"); }
            }
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var centerT = PlayModeTestHelpers.FindTypeByName("V5SettingsCenter");
                if (centerT != null)
                {
                    var c = UnityEngine.Object.FindAnyObjectByType(centerT);
                    if (c != null) Call(centerT, c, "Close");
                }
                var slotsT = PlayModeTestHelpers.FindTypeByName("V5ModelSlots");
                if (_restoredStorage && slotsT != null)
                {
                    var f = slotsT.GetField("StorageRootOverride", BindingFlags.Public | BindingFlags.Static);
                    f?.SetValue(null, _priorStorageOverride);
                    _restoredStorage = false;
                }
                foreach (var kv in _prefs)
                {
                    if (kv.Value == MissingPref) PlayerPrefs.DeleteKey(kv.Key);
                    else PlayerPrefs.SetInt(kv.Key, kv.Value);
                }
                PlayerPrefs.Save();
                LabFeatureFlags.Load();
                Call(T("V5GameSettings"), null, "ResetCache");
                Call(T("V5ModelMemory"), null, "ResetStatic");
                Call(slotsT, null, "ResetCache");
                var expT = PlayModeTestHelpers.FindTypeByName("V5ProductExperience");
                var uxT = PlayModeTestHelpers.FindTypeByName("V5UxMode");
                var exp = expT != null ? UnityEngine.Object.FindAnyObjectByType(expT) : null;
                if (exp != null && uxT != null) Call(expT, exp, "SetMode", Enum.Parse(uxT, _priorMode));
                RestoreFile(LocalAiConfig.PersistentPath, _credBytes, _hadCred);
                RestoreFile(LocalAiConfig.LegacyPersistentPath, _legacyBytes, _hadLegacy);
                if (_restoredChoice)
                {
                    var guideT = PlayModeTestHelpers.FindTypeByName("Sp01GuideCard");
                    var choice = guideT?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
                    choice?.SetValue(null, _priorOfflineChoice);
                    _restoredChoice = false;
                }
                var projectsT = PlayModeTestHelpers.FindTypeByName("Sp01Projects");
                if (projectsT != null)
                {
                    if (!(bool)Get(projectsT, null, "Home")) Call(projectsT, null, "Open", "home");
                    if (!string.IsNullOrEmpty(_createdProject))
                    {
                        string dir = Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects", _createdProject);
                        if (Directory.Exists(dir)) Call(projectsT, null, "Archive", _createdProject);
                        _createdProject = null;
                    }
                }
                yield return WaitFrames(4);
            }
            finally
            {
                LogAssert.ignoreFailingMessages = prev;
                LogAssert.ignoreFailingMessages = _priorIgnoreLogs;
            }
        }

        [UnityTest]
        public IEnumerator SettingsCenter_DualColumn_Tabs_Controls_ModelConfig_ClearKeys_Memory_AllPass()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
            yield return WaitFrames(8);
            var projectsT = T("Sp01Projects");
            var chanT = T("Sp01SpatialChannel");
            var centerT = T("V5SettingsCenter");
            var slotsT = T("V5ModelSlots");
            var memT = T("V5ModelMemory");
            var expT = T("V5ProductExperience");
            var shellT = T("V5StudioShellBridge");
            var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
            Assert.IsNotNull(channel, "SpatialChannel missing");
            Assert.IsTrue((bool)Get(projectsT, null, "Home"), "test starts at Home");

            // 首页入口打开双栏设置中心
            Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_settings");
            yield return WaitFrames(3);
            var center = UnityEngine.Object.FindAnyObjectByType(centerT);
            Assert.IsNotNull(center, "shared V5SettingsCenter missing");
            Assert.IsTrue((bool)Get(centerT, center, "IsOpen"), "home settings must open dual-column center");
            var root = (Transform)Get(centerT, center, "UiRoot");
            Assert.IsNotNull(root, "settings UiRoot missing");
            var oldPanel = GameObject.Find("ProjectPanel");
            Assert.IsTrue(oldPanel == null || !oldPanel.activeInHierarchy, "old home panel must yield to settings center");

            string[] tabs = { "SPACE", "SOUND", "CONTROL", "MODEL", "PRIVACY" };
            string[] tabExpect = { "画面与空间", "声音与氛围", "操控与模式", "AI 与 3D 模型", "隐私与关于" };
            for (int i = 0; i < tabs.Length; i++)
            {
                Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_" + tabs[i]);
                yield return WaitFrames(2);
                Assert.AreEqual(i, Convert.ToInt32(Get(centerT, center, "TabIndex")), "tab switch " + tabs[i]);
                var texts = CollectTexts(root);
                Assert.IsTrue(HasText(texts, tabExpect[i]), "page title visible: " + tabExpect[i]);
                Assert.IsFalse(HasText(texts, "配置大模型 Key") || HasText(texts, "配置 Tripo 3D Key"), "old hardcoded provider buttons must be gone");
                AssertNoOverflow(root, "tab " + tabs[i]);
            }

            // 1) 画面与空间：分段/滑块/画质持久化
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_SPACE");
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_BG_1");
            yield return null;
            Assert.AreEqual(1, PlayerPrefs.GetInt("SP01.Settings.Bg", -1), "background segmented persists");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_BG_0");
            yield return null;
            Call(centerT, center, "SetSliderValue", "DESK_H", 4);
            yield return null;
            Assert.AreEqual(4, PlayerPrefs.GetInt("SP01.Settings.DeskHeight", -1), "desk height slider persists");
            Call(centerT, center, "SetSliderValue", "DESK_H", 2);
            Call(centerT, center, "SetSliderValue", "DESK_T", 3);
            yield return null;
            Assert.AreEqual(3, PlayerPrefs.GetInt("SP01.Settings.DeskTilt", -1), "desk tilt slider persists");
            Call(centerT, center, "SetSliderValue", "DESK_T", 2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_QUALITY_2");
            yield return null;
            Assert.AreEqual(2, PlayerPrefs.GetInt("SP01.Settings.Quality", -1), "quality segmented persists");
            Assert.AreEqual(4, QualitySettings.antiAliasing, "quality applies antiAliasing");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_QUALITY_1");
            yield return WaitFrames(2);
            var spaceTexts = CollectTexts(root);
            Assert.IsTrue(HasText(spaceTexts, "沙盘桌面高度") && HasText(spaceTexts, "画质档位"), "space controls visible");
            AssertNoOverflow(root, "SPACE");
            yield return Capture("01_画面与空间.png");

            // 2) 声音与氛围：曲目/音量/环境/提示音实时反馈与持久化
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_SOUND");
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_SONG_1");
            yield return null;
            Assert.AreEqual(1, PlayerPrefs.GetInt("SP01.Sound.song", -1), "music track persists");
            Call(centerT, center, "SetSliderValue", "MUSIC", 3);
            Call(centerT, center, "SetSliderValue", "AMBIENCE", 1);
            Call(centerT, center, "SetSliderValue", "CUE", 2);
            yield return WaitFrames(2);
            Assert.AreEqual(3, PlayerPrefs.GetInt("SP01.Sound.volume", -1), "music volume persists");
            Assert.AreEqual(1, PlayerPrefs.GetInt("SP01.Sound.ambience", -1), "ambience persists");
            Assert.AreEqual(2, PlayerPrefs.GetInt("SP01.Sound.effects", -1), "cue persists");
            var soundTexts = CollectTexts(root);
            Assert.IsTrue(HasText(soundTexts, "搭景手记") && HasText(soundTexts, "音乐 强") && HasText(soundTexts, "环境 轻") && HasText(soundTexts, "提示 中"), "sound live readout visible: " + string.Join("|", soundTexts));
            AssertNoOverflow(root, "SOUND");
            yield return Capture("02_声音与氛围.png");

            // 3) 操控与模式：舒适度/磁吸默认/创作模式分段
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_CONTROL");
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_COMFORT_1");
            yield return null;
            Assert.AreEqual(1, PlayerPrefs.GetInt("SP01.Settings.Comfort", -1), "comfort segmented persists");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_SNAP_1");
            yield return null;
            Assert.AreEqual(1, PlayerPrefs.GetInt("SP01.Settings.Snap", -1), "snap segmented persists");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            Assert.IsNotNull(shell, "V5StudioShellBridge missing");
            Assert.AreEqual("Surface", Get(shellT, shell, "SnapMode").ToString(), "snap default applied to shell");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_MODE_1");
            yield return WaitFrames(3);
            Assert.AreEqual("Pro", Get(expT, UnityEngine.Object.FindAnyObjectByType(expT), "Mode").ToString(), "mode segmented switches to Pro");
            Assert.AreEqual(1, PlayerPrefs.GetInt("ShotField.V5.UxMode", -1), "mode persists");
            Assert.IsFalse((bool)Get(centerT, center, "IsOpen"), "mode change closes center to show new layout");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_OPEN");
            yield return WaitFrames(2);
            Assert.IsTrue((bool)Get(centerT, center, "IsOpen"), "settings reopen");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_CONTROL");
            yield return WaitFrames(2);
            Assert.IsTrue(PieceSelected("ACT_V5_SET_MODE_1"), "Pro segment shown selected after reopen");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_MODE_0");
            yield return WaitFrames(3);
            Assert.AreEqual("Beginner", Get(expT, UnityEngine.Object.FindAnyObjectByType(expT), "Mode").ToString(), "mode back to Beginner");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_OPEN");
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_CONTROL");
            yield return WaitFrames(2);
            Assert.IsTrue(PieceSelected("ACT_V5_SET_COMFORT_1") && PieceSelected("ACT_V5_SET_SNAP_1"), "persisted segmented states restored");
            AssertNoOverflow(root, "CONTROL");
            yield return Capture("03_操控与模式.png");

            // 4) AI 与 3D 模型：三轨开放配置 / 剪贴板粘贴 / 导出多视角 / 模型内存管理
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_MODEL");
            yield return WaitFrames(2);
            var modelTexts = CollectTexts(root);
            Assert.IsTrue(HasText(modelTexts, "导演 AI") && HasText(modelTexts, "3D 建模") && HasText(modelTexts, "生图视觉"), "three tracks visible");
            Assert.IsTrue(HasText(modelTexts, "粘贴 Key") && HasText(modelTexts, "测试连接") && HasText(modelTexts, "清空此轨"), "open config actions visible");
            Assert.IsTrue(HasText(modelTexts, "本地免费") && HasText(modelTexts, "模型内存"), "local free fallback and memory visible");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_TRACK_3d");
            yield return WaitFrames(2);
            Assert.AreEqual("3d", Get(centerT, center, "m_ActiveTrack") as string, "track switches to 3d");
            Assert.IsTrue(HasText(CollectTexts(root), "内置建模") && HasText(CollectTexts(root), "自定义 3D"), "3d track slots visible");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_TRACK_llm");
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_SEL_jimeng");
            yield return WaitFrames(2);
            Assert.AreEqual("jimeng", (string)Get(slotsT, null, "ActiveId"), "slot selected");
            GUIUtility.systemCopyBuffer = "https://example.invalid/v1/chat/completions|unit-model-llm|unit-test-dummy-token-0001";
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_SYNC");
            yield return WaitFrames(2);
            var jimeng = Call(slotsT, null, "Find", "jimeng");
            Assert.AreEqual("unit-model-llm", Get(jimeng.GetType(), jimeng, "model") as string, "clipboard 地址|模型|Key binds model");
            string probeToken = "unit-test-dummy-token-0001";
            Assert.IsFalse(HasText(CollectTexts(root), probeToken), "credential must never appear in UI");
            Assert.IsTrue(HasText(CollectTexts(root), "本地已配置"), "configured status visible");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_TEST");
            yield return null;
            Assert.IsTrue((Get(centerT, center, "LastNote") as string ?? "").Contains("配置完整"), "local connection check passes: " + Get(centerT, center, "LastNote"));
            Call(slotsT, null, "ConfigureSlot", "custom_3d", "https://example.invalid/v1/mesh", "custom-3d-v1", "unit-test-3d-key-0002");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_TRACK_3d");
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_SEL_custom_3d");
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_TRACK_llm");
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_CLEAR");
            yield return WaitFrames(2);
            Assert.IsFalse((bool)Call(slotsT, null, "HasKey", Call(slotsT, null, "Find", "jimeng")), "clear track clears llm key");
            Assert.IsTrue((bool)Call(slotsT, null, "HasKey", Call(slotsT, null, "Find", "custom_3d")), "clear track must not touch 3d key");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_SEL_jimeng");
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_MC_SYNC");
            yield return WaitFrames(2);
            Assert.IsTrue((bool)Call(slotsT, null, "HasKey", Call(slotsT, null, "Find", "jimeng")), "llm key rebound for privacy clear test");
            string exportNote = Call(centerT, center, "HandleCommand", "ACT_V5_LF_EXPORTREF") as string;
            Assert.IsTrue(exportNote != null && exportNote.Contains("导出多视角") && exportNote.Contains("已导出"), "viewpoint export feedback: " + exportNote);
            yield return WaitFrames(2);
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TG_MEMAUTO");
            yield return null;
            Assert.IsFalse((bool)Get(memT, null, "AutoEvict"), "memory auto evict toggle off");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TG_MEMAUTO");
            yield return null;
            Assert.IsTrue((bool)Get(memT, null, "AutoEvict"), "memory auto evict toggle on");
            Call(centerT, center, "SetSliderValue", "MEM_BUDGET", 2);
            yield return null;
            Assert.AreEqual(2, PlayerPrefs.GetInt("SP01.Memory.BudgetStep", -1), "memory budget slider persists");
            Assert.AreEqual(512, Convert.ToInt32(Get(memT, null, "BudgetMb")), "memory budget applied");
            Call(memT, null, "Register", "unit.mem.model", "测试模型", "3d", false, 64, false);
            yield return null;
            string trimNote = Call(centerT, center, "HandleCommand", "ACT_V5_SET_MEM_TRIM") as string;
            Assert.IsTrue(trimNote != null && trimNote.Contains("模型内存"), "memory trim feedback: " + trimNote);
            yield return WaitFrames(2);
            Assert.IsTrue(HasText(CollectTexts(root), "模型内存"), "memory summary visible");
            AssertNoOverflow(root, "MODEL");
            yield return Capture("04_AI与3D模型.png");

            // 5) 隐私与关于：密钥隔离 / 实验开关 / 版本声明 / 清除密钥二次确认
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_PRIVACY");
            yield return WaitFrames(2);
            var privTexts = CollectTexts(root);
            Assert.IsTrue(HasText(privTexts, "本机密钥隔离") && HasText(privTexts, "清除本机密钥") && HasText(privTexts, "联机同场") && HasText(privTexts, "观众实验室") && HasText(privTexts, "AGPL-3.0"), "privacy/about items visible");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TG_NET");
            yield return null;
            Assert.IsTrue(LabFeatureFlags.MultiplayerLabEnabled, "multiplayer toggle on");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TG_NET");
            yield return null;
            Assert.IsFalse(LabFeatureFlags.MultiplayerLabEnabled, "multiplayer toggle off");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TG_LAB");
            yield return null;
            Assert.IsTrue(LabFeatureFlags.AudienceLabEnabled, "audience lab toggle on");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TG_LAB");
            yield return null;
            Assert.IsFalse(LabFeatureFlags.AudienceLabEnabled, "audience lab toggle off");
            AssertNoOverflow(root, "PRIVACY");
            yield return Capture("05_隐私与关于.png");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_CLEARKEYS");
            yield return WaitFrames(2);
            Assert.IsTrue((bool)Get(centerT, center, "ClearConfirm"), "first clear click asks confirm");
            Assert.IsTrue((bool)Call(slotsT, null, "HasKey", Call(slotsT, null, "Find", "jimeng")), "key survives first clear click");
            Assert.IsTrue(HasText(CollectTexts(root), "确认清除"), "confirm prompt visible");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_CLEARKEYS_CANCEL");
            yield return null;
            Assert.IsFalse((bool)Get(centerT, center, "ClearConfirm"), "cancel clears confirm state");
            Assert.IsTrue((bool)Call(slotsT, null, "HasKey", Call(slotsT, null, "Find", "jimeng")), "cancel keeps key");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_CLEARKEYS");
            yield return null;
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_CLEARKEYS");
            yield return WaitFrames(2);
            Assert.IsFalse((bool)Get(centerT, center, "ClearConfirm"), "confirm resets after clearing");
            Assert.IsFalse((bool)Call(slotsT, null, "HasKey", Call(slotsT, null, "Find", "jimeng")), "llm key cleared after second click");
            Assert.IsFalse((bool)Call(slotsT, null, "HasKey", Call(slotsT, null, "Find", "custom_3d")), "3d key cleared after second click");
            Assert.IsTrue((Get(centerT, center, "LastNote") as string ?? "").Contains("已清空本机密钥"), "clear feedback: " + Get(centerT, center, "LastNote"));

            // 6) 首页与片场入口共用同一套中心，状态同步
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_CLOSE");
            yield return WaitFrames(2);
            Assert.IsFalse((bool)Get(centerT, center, "IsOpen"), "close button closes center");
            Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_blank");
            yield return WaitFrames(4);
            float deadline = Time.realtimeSinceStartup + 20f;
            while ((bool)Get(projectsT, null, "Home") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse((bool)Get(projectsT, null, "Home"), "blank project must open");
            _createdProject = Get(projectsT, null, "CurrentId") as string;
            yield return WaitFrames(8);
            var centerScene = UnityEngine.Object.FindAnyObjectByType(centerT);
            Assert.AreSame(center, centerScene, "home and scene share the same settings center instance");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_TOP");
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Get(centerT, center, "IsOpen"), "scene top-right settings opens the same center");
            var expScene = UnityEngine.Object.FindAnyObjectByType(expT);
            Assert.IsTrue((bool)Get(expT, expScene, "IsTopExpanded"), "scene settings state synced");
            Assert.IsFalse(((Transform)Get(expT, expScene, "HighFreqRoot")).gameObject.activeInHierarchy, "settings hides scene HUD");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_SOUND");
            yield return WaitFrames(2);
            var sceneSound = CollectTexts(root);
            Assert.IsTrue(HasText(sceneSound, "搭景手记") && HasText(sceneSound, "音乐 强"), "persisted sound values visible in scene: " + string.Join("|", sceneSound));
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_TAB_CONTROL");
            yield return WaitFrames(2);
            Assert.IsTrue(PieceSelected("ACT_V5_SET_MODE_0"), "persisted Beginner mode selected in scene");
            AssertNoOverflow(root, "scene settings");
            yield return Capture("06_片场入口同一设置中心.png");
            Call(chanT, channel, "HandleActionTap", "ACT_V5_SET_CLOSE");
            yield return WaitFrames(2);
            Debug.Log("[V5SET] test complete project=" + _createdProject);
        }
    }
}
