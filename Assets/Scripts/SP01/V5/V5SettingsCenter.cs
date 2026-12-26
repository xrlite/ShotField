// 精品 VR 双栏设置中心（首页与片场共用同一实例）：
//  · 左侧 5 个一级分类（纯白胶囊选中态 + 深炭字），右侧按语义使用分段胶囊 / 开关 / 阶梯滑块；
//  · 世界锚定在用户前方约 1.32m、微倾 4°（打开时定位一次，不逐帧锁脸）；Hover 微抬沿用 Sp01ChipState，点击走 Sp01Sound；
//  · 不修改禁区文件；所有控件走 Sp01Piece → Sp01SpatialChannel / Sp01PointerInput 既有统一链路；Awake 不建任何物体。
using System;
using System.Collections.Generic;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;
namespace ShotField.SP01.V5
{
    [DisallowMultipleComponent]
    public sealed partial class V5SettingsCenter : MonoBehaviour
    {
        public static V5SettingsCenter Instance { get; private set; }
        public const string Prefix = "ACT_V5_SET_";
        const float kW = 0.98f, kH = 0.60f, kDist = 1.32f, kTilt = 4f;
        sealed class SliderUi
        {
            public string key;
            public Transform root, fill, thumb;
            public int steps = 4;
            public float width = 0.34f, height = 0.040f;
        }
        V5StudioShellBridge m_Shell;
        Transform m_Root, m_Card;
        readonly Transform[] m_Nav = new Transform[5];
        readonly Transform[] m_Pages = new Transform[5];
        readonly Dictionary<string, SliderUi> m_Sliders = new Dictionary<string, SliderUi>();
        TextMeshPro m_PageTitle, m_PageSub;
        bool m_Built;
        public bool IsOpen { get; private set; }
        public int TabIndex { get; private set; }
        public string ActiveTabId => V5GameSettings.TabIds[Mathf.Clamp(TabIndex, 0, 4)];
        public Transform UiRoot => m_Card;
        public bool ClearConfirm { get; private set; }
        public string LastNote { get; private set; } = "设置中心：未打开";
        void Awake() { if (Instance == null) Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }
        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var go = new GameObject("[V5SettingsCenter]");
            go.transform.SetParent(transform, false);
            m_Root = go.transform;
            m_Card = V5SpatialKit.CreateCard(m_Root, "Card", "", new Vector2(kW, kH), V5SpatialKit.CardDark, false, SpatialUiKit.CornerWindow);
            BuildChrome();
            V5SpatialKit.SetLayer(m_Root.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
            m_Root.gameObject.SetActive(false);
            m_Built = true;
        }
        void BuildChrome()
        {
            AddLabel(m_Card, "Brand", "设置", .20f, .038f, 28f, Color.white, TextAlignmentOptions.Left, -.36f, .252f);
            AddLabel(m_Card, "BrandSub", "镜场 · ShotField", .20f, .024f, 13f, V5SpatialKit.Muted, TextAlignmentOptions.Left, -.36f, .224f);
            var div = Sp01RailGfx.Plate("Divider", m_Card, new Vector2(.0016f, .50f), SpatialUiKit.Hairline, .002f, 1f);
            div.localPosition = new Vector3(-.238f, -.004f, .002f);
            for (int i = 0; i < 5; i++)
            {
                float y = .166f - i * .071f;
                m_Nav[i] = V5SpatialKit.AddChip(m_Card, "Nav_" + V5GameSettings.TabIds[i],
                    new Vector3(-.357f, y, 0f), new Vector2(.205f, .058f), V5GameSettings.TabLabels[i], Prefix + "TAB_" + V5GameSettings.TabIds[i], false, i == 0);
            }
            V5SpatialKit.AddChip(m_Card, "Nav_Close", new Vector3(-.357f, -.236f, 0f), new Vector2(.205f, .052f), "完成", Prefix + "CLOSE", true);
            AddLabel(m_Card, "AutoSave", "设置自动保存到本机", .205f, .022f, 12f, V5SpatialKit.Muted, TextAlignmentOptions.Center, -.357f, -.274f);
            m_PageTitle = LabelOf(AddLabel(m_Card, "PageTitle", "", .62f, .038f, 26f, Color.white, TextAlignmentOptions.Left, .125f, .252f));
            m_PageSub = LabelOf(AddLabel(m_Card, "PageSub", "", .62f, .024f, 14f, V5SpatialKit.Muted, TextAlignmentOptions.Left, .125f, .220f));
        }
        static TextMeshPro LabelOf(Transform t) => t != null ? t.GetComponentInChildren<TextMeshPro>(true) : null;
        // ── 共用控件工厂（供页面 partial 调用）──
        internal Transform AddLabel(Transform parent, string name, string text, float w, float h, float font,
            Color color, TextAlignmentOptions align, float x, float y)
            => V5SpatialKit.AddLabel(parent, name, text, w, h, font, color, align, x, y);
        internal Transform[] SegRow(Transform page, string key, Vector3 pos, float width, float height,
            string[] labels, string[] ids = null)
        {
            int n = labels != null ? labels.Length : 0;
            var res = new Transform[n];
            float gap = .006f;
            float w = (width - gap * (n - 1)) / Mathf.Max(1, n);
            for (int i = 0; i < n; i++)
            {
                float x = pos.x - width * .5f + w * .5f + i * (w + gap);
                string id = ids != null && i < ids.Length && !string.IsNullOrEmpty(ids[i]) ? ids[i] : Prefix + key + "_" + i;
                res[i] = V5SpatialKit.AddChip(page, "Opt_" + key + "_" + i, new Vector3(x, pos.y, 0f), new Vector2(w, height), labels[i], id);
            }
            return res;
        }
        internal Transform ToggleChip(Transform page, string key, Vector3 pos, Vector2 size)
        {
            return V5SpatialKit.AddChip(page, "Tg_" + key, pos, size, "关", Prefix + "TG_" + key);
        }
        SliderUi AddSlider(Transform page, string key, string id, Vector3 pos, float width, float height, int steps)
        {
            var chip = V5SpatialKit.AddChip(page, "Sl_" + key, pos, new Vector2(width, height), "", Prefix + id);
            var ui = new SliderUi { key = key, root = chip, width = width, height = height, steps = steps };
            var fill = Sp01RailGfx.Plate("Fill", chip, new Vector2(width * .5f, height * .34f), V5SpatialKit.Gold, -.003f, 18f);
            var thumb = Sp01RailGfx.Plate("Thumb", chip, new Vector2(.016f, height * .62f), SpatialUiKit.SelectedFill, -.004f, 18f);
            ui.fill = fill; ui.thumb = thumb;
            var drag = chip.gameObject.AddComponent<Sp01ControlDrag>();
            drag.Bind(chip, (phase, local) => OnSliderDrag(key, phase, local));
            m_Sliders[key] = ui;
            return ui;
        }
        void OnSliderDrag(string key, TouchPhase phase, Vector3 local)
        {
            if (!IsOpen || phase == TouchPhase.Canceled) return;
            if (!m_Sliders.TryGetValue(key, out var ui) || ui == null) return;
            float t = Mathf.Clamp01(local.x / Mathf.Max(.02f, ui.width) + .5f);
            int idx = Mathf.RoundToInt(t * (ui.steps - 1));
            ApplySlider(key, idx, phase == TouchPhase.Ended);
        }
        public void SetSliderValue(string key, int index)
        {
            if (!m_Sliders.ContainsKey(key)) return;
            ApplySlider(key, index, false);
        }
        void ApplySlider(string key, int index, bool playClick)
        {
            if (!m_Sliders.TryGetValue(key, out var ui)) return;
            index = Mathf.Clamp(index, 0, Mathf.Max(0, ui.steps - 1));
            switch (key)
            {
                case "DESK_H": V5GameSettings.DeskHeight = index; V5GameSettings.ApplyDesk(); break;
                case "DESK_T": V5GameSettings.DeskTilt = index; V5GameSettings.ApplyDesk(); break;
                case "MUSIC": SetSoundLevel("volume", index); break;
                case "AMBIENCE": SetSoundLevel("ambience", index); break;
                case "CUE": SetSoundLevel("effects", index); break;
                case "MEM_BUDGET": V5ModelMemory.SetBudgetStep(index); break;
            }
            RefreshAllPages();
            if (playClick) Click();
            Debug.Log("[V5SET] slider " + key + "=" + index);
        }
        void SetSoundLevel(string kind, int index)
        {
            var s = FindAnyObjectByType<Sp01Sound>();
            if (s != null)
            {
                if (kind == "volume") s.SetVolume(index);
                else if (kind == "ambience") s.SetAmbience(index);
                else s.SetCue(index);
                return;
            }
            PlayerPrefs.SetInt("SP01.Sound." + kind, Mathf.Clamp(index, 0, 3));
            PlayerPrefs.Save();
        }
        // ── 开关 / 持久化（由页面 partial 调用）──
        internal int SliderIndexOf(string key)
        {
            switch (key)
            {
                case "DESK_H": return V5GameSettings.DeskHeight;
                case "DESK_T": return V5GameSettings.DeskTilt;
                case "MUSIC": return SoundIndex("volume");
                case "AMBIENCE": return SoundIndex("ambience");
                case "CUE": return SoundIndex("effects");
                case "MEM_BUDGET": return V5ModelMemory.BudgetStep;
            }
            return 0;
        }
        internal int SoundIndex(string kind)
        {
            var s = FindAnyObjectByType<Sp01Sound>();
            if (s != null) return kind == "volume" ? s.MusicLevel : kind == "ambience" ? s.AmbienceLevel : s.CueLevel;
            return Mathf.Clamp(PlayerPrefs.GetInt("SP01.Sound." + kind, kind == "effects" ? 1 : 2), 0, 3);
        }
        internal void RefreshSliderVisual(string key)
        {
            if (!m_Sliders.TryGetValue(key, out var ui) || ui == null || ui.root == null) return;
            int idx = Mathf.Clamp(SliderIndexOf(key), 0, ui.steps - 1);
            float t = ui.steps <= 1 ? 0f : idx / (float)(ui.steps - 1);
            float half = ui.width * .5f - .012f;
            float x = Mathf.Lerp(-half, half, t);
            if (ui.thumb != null) ui.thumb.localPosition = new Vector3(x, 0f, -.004f);
            if (ui.fill != null)
            {
                float left = -half, w = Mathf.Max(.004f, x - left);
                Sp01RailGfx.Resize(ui.fill, new Vector2(w, ui.height * .34f), 18f);
                ui.fill.localPosition = new Vector3(left + w * .5f, 0f, -.003f);
            }
        }
        // ── 打开 / 关闭 / 布局 ──
        public void Open(int tab = -1)
        {
            if (!m_Built) return;
            if (m_Shell != null) m_Shell.NotifyOverlayOpened("settings");
            if (tab >= 0) TabIndex = Mathf.Clamp(tab, 0, 4);
            IsOpen = true;
            ClearConfirm = false;
            m_Root.gameObject.SetActive(true);
            if (m_Pages[0] == null) BuildPages();
            V5GameSettings.ApplyAll();
            V5ModelMemory.SyncSlots();
            SwitchTab(TabIndex, true);
            RefreshAnchor();
            LastNote = "设置中心：已打开 · " + V5GameSettings.TabLabels[TabIndex];
        }
        public void Close()
        {
            if (!IsOpen && m_Root != null && !m_Root.gameObject.activeSelf) return;
            IsOpen = false;
            ClearConfirm = false;
            if (m_Root != null) m_Root.gameObject.SetActive(false);
            LastNote = "设置中心：已关闭";
        }
        public string Toggle()
        {
            if (IsOpen) { Close(); return LastNote; }
            Open();
            return LastNote;
        }
        public void SwitchTab(int index, bool silent = false)
        {
            if (!m_Built) return;
            if (m_Pages[0] == null) BuildPages();
            TabIndex = Mathf.Clamp(index, 0, 4);
            for (int i = 0; i < 5; i++)
            {
                if (m_Pages[i] != null) m_Pages[i].gameObject.SetActive(i == TabIndex);
                var st = m_Nav[i] != null ? m_Nav[i].GetComponent<Sp01ChipState>() : null;
                if (st != null) st.selected = i == TabIndex;
            }
            if (m_PageTitle != null) m_PageTitle.text = V5GameSettings.TabLabels[TabIndex];
            if (m_PageSub != null) m_PageSub.text = V5GameSettings.TabSubs[TabIndex];
            RefreshAllPages();
            if (!silent)
            {
                Click();
                LastNote = "设置中心：" + V5GameSettings.TabLabels[TabIndex];
                Debug.Log("[V5SET] tab=" + ActiveTabId);
            }
        }
        /// <summary>世界锚定：只在打开/切窗刷新时摆一次位姿（前方 1.32m、微倾 4°，不锁脸）。</summary>
        public void RefreshAnchor()
        {
            if (!m_Built || m_Card == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            Transform basis = Application.isMobilePlatform ? (V5SpatialKit.Head(cam) ?? cam.transform) : cam.transform;
            Vector3 pos = basis.position + basis.forward * kDist - basis.up * .015f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            m_Card.position = pos;
            m_Card.rotation = Quaternion.LookRotation(pos - basis.position, basis.up) * Quaternion.Euler(kTilt, 0f, 0f);
            m_Card.localScale = Vector3.one;
        }
        void LateUpdate()
        {
            if (!m_Built || m_Root == null) return;
            bool want = IsOpen && !Sp01CaptureIsolation.Suppressed;
            if (m_Root.gameObject.activeSelf != want) m_Root.gameObject.SetActive(want);
        }
        void Click()
        {
            var s = FindAnyObjectByType<Sp01Sound>();
            if (s != null) s.Click();
        }
        void RefreshAllPages() { RefreshSpace(); RefreshSound(); RefreshControl(); RefreshModel(); RefreshPrivacy(); }
        static void SetSelected(Transform[] chips, int idx)
        {
            if (chips == null) return;
            for (int i = 0; i < chips.Length; i++)
            {
                var st = chips[i] != null ? chips[i].GetComponent<Sp01ChipState>() : null;
                if (st != null) st.selected = i == idx;
            }
        }
        static void SetToggle(Transform chip, bool on, string onText = "开", string offText = "关")
        {
            if (chip == null) return;
            var lbl = LabelOf(chip);
            if (lbl != null && lbl.text != (on ? onText : offText)) lbl.text = on ? onText : offText;
            var st = chip.GetComponent<Sp01ChipState>();
            if (st != null) st.selected = on;
        }
        void RefreshSpace()
        {
            SetSelected(m_Bg, V5GameSettings.Background);
            SetSelected(m_Quality, V5GameSettings.Quality);
            RefreshSliderVisual("DESK_H"); RefreshSliderVisual("DESK_T");
            if (m_ValH != null) m_ValH.text = V5GameSettings.HeightNames[V5GameSettings.DeskHeight] + " · " + (0.46f + (V5GameSettings.DeskHeight - 2) * .04f).ToString("F2") + "m";
            if (m_ValT != null) m_ValT.text = V5GameSettings.TiltNames[V5GameSettings.DeskTilt] + " · " + (25f + (V5GameSettings.DeskTilt - 2) * 4f).ToString("F0") + "°";
        }
        void RefreshSound()
        {
            int song = SoundIndex("song"), vol = SoundIndex("volume"), amb = SoundIndex("ambience"), cue = SoundIndex("effects");
            SetSelected(m_Song, song);
            foreach (var key in new[] { "MUSIC", "AMBIENCE", "CUE" }) RefreshSliderVisual(key);
            if (m_ValMusic != null) m_ValMusic.text = Sp01Sound.LevelName(vol);
            if (m_ValAmb != null) m_ValAmb.text = Sp01Sound.LevelName(amb);
            if (m_ValCue != null) m_ValCue.text = Sp01Sound.LevelName(cue);
            if (m_SoundStatus != null)
                m_SoundStatus.text = "配乐《" + Sp01Sound.SongName(song) + "》 · 音乐 " + Sp01Sound.LevelName(vol)
                    + " · 环境 " + Sp01Sound.LevelName(amb) + " · 提示 " + Sp01Sound.LevelName(cue);
        }
        void RefreshControl()
        {
            SetSelected(m_Mode, V5ProductExperience.IsProMode ? 1 : 0);
            SetSelected(m_Comfort, V5GameSettings.Comfort);
            SetSelected(m_Snap, V5GameSettings.SnapIndex);
        }
        public string HandleCommand(string cmd)
        {
            if (!m_Built) return "设置中心：未就绪";
            if (cmd == Prefix + "OPEN") { Open(TabIndex); return LastNote; }
            if (cmd == Prefix + "OPEN_AUDIO") { Open(1); Click(); return LastNote; }
            if (cmd == Prefix + "CLOSE") { Click(); Close(); return LastNote; }
            if (cmd.StartsWith(Prefix + "TAB_", StringComparison.Ordinal))
            {
                string id = cmd.Substring((Prefix + "TAB_").Length);
                int idx = Array.IndexOf(V5GameSettings.TabIds, id);
                if (idx < 0) return "设置中心：未知分类 " + id;
                SwitchTab(idx);
                return LastNote;
            }
            if (!IsOpen) Open(TabIndex);
            return HandlePageCommand(cmd);
        }
    }
}
