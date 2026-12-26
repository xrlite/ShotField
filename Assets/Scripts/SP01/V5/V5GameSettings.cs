// V5 设置中心的数据与副作用层：双栏设置中心的持久化偏好（PlayerPrefs）+ 模型内存管理。
// 与首页 / 片场共用同一份数据与同一实例（V5SettingsCenter）；不动工程权威状态。
// 约束：音频走既有 Sp01Sound、模型槽走既有 V5ModelSlots、材质走既有 UI 底板池。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01.V5
{
    /// <summary>精品设置中心持久化的用户偏好与轻量应用侧效果。</summary>
    public static class V5GameSettings
    {
        public const string KeyBg = "SP01.Settings.Bg";
        public const string KeyDeskH = "SP01.Settings.DeskHeight";
        public const string KeyDeskT = "SP01.Settings.DeskTilt";
        public const string KeyQuality = "SP01.Settings.Quality";
        public const string KeyComfort = "SP01.Settings.Comfort";
        public const string KeySnap = "SP01.Settings.Snap";
        public const string KeyMode = "ShotField.V5.UxMode";

        public static readonly string[] TabLabels = { "画面与空间", "声音与氛围", "操控与模式", "AI 与 3D 模型", "隐私与关于" };
        public static readonly string[] TabIds = { "SPACE", "SOUND", "CONTROL", "MODEL", "PRIVACY" };
        public static readonly string[] TabSubs =
        {
            "背景、沙盘视角与画质", "配乐、环境声与提示音", "创作模式、舒适度与默认磁吸",
            "三轨开放模型、本地保底与内存", "密钥隔离、实验开关与关于"
        };
        public static readonly string[] BackgroundNames = { "透视", "暗厅" };
        public static readonly string[] QualityNames = { "流畅", "均衡", "精细" };
        public static readonly string[] ComfortNames = { "舒适转向", "自由平滑" };
        public static readonly string[] SnapNames = { "贴地", "贴面", "网格" };
        public static readonly string[] HeightNames = { "很低", "较低", "标准", "较高", "很高" };
        public static readonly string[] TiltNames = { "平视", "微俯", "标准", "微仰", "高俯" };
        public static readonly int[] BudgetSteps = { 128, 256, 512, 1024 };

        static bool s_HaveDeskBase;
        static Vector3 s_BasePos, s_BaseEuler;
        static int s_LastBg = -1;

        public static int Background
        {
            get => PlayerPrefs.GetInt(KeyBg, 0) == 1 ? 1 : 0;
            set { PlayerPrefs.SetInt(KeyBg, value == 1 ? 1 : 0); PlayerPrefs.Save(); }
        }
        public static int DeskHeight
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(KeyDeskH, 2), 0, 4);
            set { PlayerPrefs.SetInt(KeyDeskH, Mathf.Clamp(value, 0, 4)); PlayerPrefs.Save(); }
        }
        public static int DeskTilt
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(KeyDeskT, 2), 0, 4);
            set { PlayerPrefs.SetInt(KeyDeskT, Mathf.Clamp(value, 0, 4)); PlayerPrefs.Save(); }
        }
        public static int Quality
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(KeyQuality, 1), 0, 2);
            set { PlayerPrefs.SetInt(KeyQuality, Mathf.Clamp(value, 0, 2)); PlayerPrefs.Save(); }
        }
        public static int Comfort
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(KeyComfort, 0), 0, 1);
            set { PlayerPrefs.SetInt(KeyComfort, value == 1 ? 1 : 0); PlayerPrefs.Save(); }
        }
        /// <summary>三级磁吸默认项：0 贴地 / 1 贴面 / 2 网格。</summary>
        public static int SnapIndex
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(KeySnap, 0), 0, 2);
            set { PlayerPrefs.SetInt(KeySnap, Mathf.Clamp(value, 0, 2)); PlayerPrefs.Save(); }
        }
        public static V5SnapLevel SnapLevel => SnapIndex == 2 ? V5SnapLevel.Grid : SnapIndex == 1 ? V5SnapLevel.Surface : V5SnapLevel.Ground;
        public static int SnapIndexOf(V5SnapLevel mode) => mode == V5SnapLevel.Grid ? 2 : mode == V5SnapLevel.Surface ? 1 : 0;
        public static bool ProMode => V5ProductExperience.IsProMode;

        public static string DisplayVersion
        {
            get
            {
                string v = Application.version;
                return string.IsNullOrEmpty(v) || v.StartsWith("0.0.1", StringComparison.Ordinal) ? "0.2.1" : v;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetCache() { s_HaveDeskBase = false; s_LastBg = -1; }

        public static void ApplyBackground()
        {
            bool dark = Background == 1;
            // 默认「透视」不改场景现状（避免打开设置时覆盖海岸岛等案例的专用环境光）；仅切换时生效。
            if (!dark && s_LastBg < 0) { s_LastBg = 0; return; }
            s_LastBg = Background;
            var amb = dark ? new Color(0.25f, 0.26f, 0.29f) : new Color(0.46f, 0.48f, 0.52f);
            var bg = dark ? new Color(0.055f, 0.065f, 0.085f) : new Color(0.16f, 0.175f, 0.205f);
            var policy = UnityEngine.Object.FindAnyObjectByType<Sp01AmbientPolicy>();
            if (policy != null)
            {
                policy.sandboxAmbient = amb;
                policy.sandboxBackground = bg;
                policy.liftCameraBackground = true;
            }
            var rig = UnityEngine.Object.FindAnyObjectByType<ScaleRig>();
            bool one = rig != null && rig.IsOneToOne;
            if (one) return;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = amb;
            var cam = Camera.main;
            if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor) cam.backgroundColor = bg;
        }

        public static void ApplyDesk()
        {
            var rig = UnityEngine.Object.FindAnyObjectByType<ScaleRig>();
            if (rig == null) return;
            if (!s_HaveDeskBase)
            {
                s_BasePos = rig.sandboxCameraPosition;
                s_BaseEuler = rig.sandboxCameraEuler;
                s_HaveDeskBase = true;
            }
            var wantPos = s_BasePos + Vector3.up * ((DeskHeight - 2) * 0.04f);
            var wantEuler = s_BaseEuler + new Vector3((DeskTilt - 2) * 4f, 0f, 0f);
            bool changed = (rig.sandboxCameraPosition - wantPos).sqrMagnitude > 1e-8f
                           || (rig.sandboxCameraEuler - wantEuler).sqrMagnitude > 1e-8f;
            rig.sandboxCameraPosition = wantPos;
            rig.sandboxCameraEuler = wantEuler;
            if (!changed || !Application.isPlaying || Sp01Projects.Home || rig.IsOneToOne) return;
            rig.ApplyInstant(false);
        }

        public static void ApplyQuality()
        {
            QualitySettings.antiAliasing = Quality == 0 ? 0 : Quality == 1 ? 2 : 4;
        }

        public static void ApplySnap(V5StudioShellBridge shell = null)
        {
            var sh = shell != null ? shell : V5StudioShellBridge.Instance;
            if (sh != null) sh.SetSnapMode(SnapLevel);
        }

        public static void SetProMode(bool pro)
        {
            var exp = V5StudioShellBridge.Instance != null ? V5StudioShellBridge.Instance.Experience : null;
            if (exp != null) { exp.SetMode(pro ? V5UxMode.Pro : V5UxMode.Beginner); return; }
            PlayerPrefs.SetInt(KeyMode, pro ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>打开设置中心时套用当前持久化偏好（桌面/画质/磁吸；默认值等于现状，不改变场景状态）。</summary>
        public static void ApplyAll()
        {
            ApplyQuality();
            ApplySnap();
            ApplyBackground();
            ApplyDesk();
        }
    }

    /// <summary>
    /// 轻量模型内存管理：把模型按「本地常驻 / 本地按需 / 云端按需」分类，
    /// 记录驻留占用并在超预算时按最近最少使用（LRU）释放；设置中心「AI 与 3D 模型」页直接展示与操作。
    /// 说明：当前先提供策略层与登记表，后续接入实际 GLB/纹理卸载时只需调用 Register/Touch/Release。
    /// </summary>
    public static class V5ModelMemory
    {
        public const string KeyAuto = "SP01.Memory.AutoEvict";
        public const string KeyBudget = "SP01.Memory.BudgetStep";

        sealed class Entry
        {
            public string id, label, track;
            public bool cloud, pinned;
            public int sizeMb;
            public float lastUse;
        }

        static readonly Dictionary<string, Entry> s_Entries = new Dictionary<string, Entry>();
        static readonly HashSet<string> s_Seen = new HashSet<string>();
        static float s_Clock;
        public static int EvictedCount { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetStatic()
        {
            s_Entries.Clear(); s_Seen.Clear(); s_Clock = 0f; EvictedCount = 0;
        }

        public static bool AutoEvict => PlayerPrefs.GetInt(KeyAuto, 1) != 0;
        public static int BudgetStep => Mathf.Clamp(PlayerPrefs.GetInt(KeyBudget, 1), 0, V5GameSettings.BudgetSteps.Length - 1);
        public static int BudgetMb => V5GameSettings.BudgetSteps[BudgetStep];

        public static void SetAutoEvict(bool on)
        {
            PlayerPrefs.SetInt(KeyAuto, on ? 1 : 0);
            PlayerPrefs.Save();
            if (on) Trim();
        }

        public static void SetBudgetStep(int step)
        {
            PlayerPrefs.SetInt(KeyBudget, Mathf.Clamp(step, 0, V5GameSettings.BudgetSteps.Length - 1));
            PlayerPrefs.Save();
            if (AutoEvict) Trim();
        }

        public static bool IsCloud(V5ModelSlot slot)
        {
            if (slot == null || slot.kind == "offline") return false;
            string ep = slot.endpoint ?? "";
            bool local = ep.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase)
                         || ep.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase)
                         || ep.StartsWith("http://[::1]", StringComparison.OrdinalIgnoreCase);
            return !local && ep.StartsWith("http", StringComparison.OrdinalIgnoreCase);
        }

        public static string PolicyOf(V5ModelSlot slot)
        {
            if (slot == null) return "未知";
            if (slot.kind == "offline") return "本地常驻";
            return IsCloud(slot) ? "云端按需" : "本地按需";
        }

        static int SizeOf(V5ModelSlot slot) => slot.track == "3d" ? 16 : slot.track == "image" ? 10 : 6;

        /// <summary>把尚未登记过的模型槽登记进内存表（已释放的槽不会因刷新被重新加回）。</summary>
        public static void SyncSlots()
        {
            var all = V5ModelSlots.Slots;
            for (int i = 0; i < all.Count; i++)
            {
                var s = all[i];
                if (s == null || string.IsNullOrEmpty(s.id) || !s_Seen.Add(s.id)) continue;
                bool cloud = IsCloud(s);
                bool pinned = s.kind == "offline" || s.id == "builtin3d";
                Register(s.id, s.shortName, s.track, cloud, cloud ? 0 : SizeOf(s), pinned);
            }
        }

        public static void Register(string id, string label, string track, bool cloud, int sizeMb, bool pinned = false)
        {
            if (string.IsNullOrEmpty(id)) return;
            s_Seen.Add(id);
            if (s_Entries.TryGetValue(id, out var e))
            {
                e.label = label; e.track = track; e.cloud = cloud; e.sizeMb = sizeMb; e.pinned = pinned; e.lastUse = ++s_Clock;
                return;
            }
            s_Entries[id] = new Entry { id = id, label = label, track = track, cloud = cloud, sizeMb = sizeMb, pinned = pinned, lastUse = ++s_Clock };
        }

        public static void Touch(string id)
        {
            if (s_Entries.TryGetValue(id, out var e)) e.lastUse = ++s_Clock;
        }

        public static void Release(string id) { s_Entries.Remove(id); }

        public static int LocalCount { get { int n = 0; foreach (var e in s_Entries.Values) if (!e.cloud) n++; return n; } }
        public static int CloudCount { get { int n = 0; foreach (var e in s_Entries.Values) if (e.cloud) n++; return n; } }
        public static int UsedMb { get { int n = 0; foreach (var e in s_Entries.Values) if (!e.cloud) n += e.sizeMb; return n; } }

        /// <summary>自动释放：超出本地预算时按 LRU 淘汰未固定项。</summary>
        public static int Trim()
        {
            if (!AutoEvict) return 0;
            int freed = 0;
            while (UsedMb > BudgetMb)
            {
                Entry oldest = null;
                foreach (var e in s_Entries.Values)
                {
                    if (e.cloud || e.pinned) continue;
                    if (oldest == null || e.lastUse < oldest.lastUse) oldest = e;
                }
                if (oldest == null) break;
                s_Entries.Remove(oldest.id);
                freed += oldest.sizeMb;
                EvictedCount++;
            }
            if (freed > 0) Debug.Log("[V5MEM] auto trim freed=" + freed + "mb used=" + UsedMb + "/" + BudgetMb);
            return freed;
        }

        /// <summary>手动释放所有未固定的本地缓存模型（不动常驻保底模型与云端按需项）。</summary>
        public static int TrimUnused()
        {
            var drop = new List<string>();
            int freed = 0;
            foreach (var e in s_Entries.Values)
            {
                if (e.cloud || e.pinned) continue;
                drop.Add(e.id);
                freed += e.sizeMb;
            }
            for (int i = 0; i < drop.Count; i++) s_Entries.Remove(drop[i]);
            if (freed > 0) { EvictedCount += drop.Count; Debug.Log("[V5MEM] manual trim freed=" + freed + "mb count=" + drop.Count); }
            return freed;
        }

        public static string Summary() =>
            "模型内存 · 本地 " + LocalCount + " · 云端 " + CloudCount + " · 已用 " + UsedMb + " / " + BudgetMb + " MB";
    }
}
