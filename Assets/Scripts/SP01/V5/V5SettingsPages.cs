// V5SettingsCenter 的页面层（partial）：5 个分类页的构建、刷新与动作路由。
// 复用 V5ModelSlots、V5ModelMemory 与 Sp01Sound。
using System;
using System.Collections.Generic;
using ShotField.Core;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;
namespace ShotField.SP01.V5
{
    public sealed partial class V5SettingsCenter
    {
        Transform[] m_Bg, m_Quality, m_Mode, m_Comfort, m_Snap, m_Song, m_TrackChips;
        SliderUi m_SlMem;
        TextMeshPro m_ValH, m_ValT, m_ValMusic, m_ValAmb, m_ValCue, m_ValMem, m_SoundStatus;
        readonly List<Transform> m_SlotChips = new List<Transform>();
        TextMeshPro m_ModelSummary, m_ModelDetail, m_MemSummary;
        Transform m_TgMemAuto, m_TgNet, m_TgLab, m_TgOffline, m_ClearBtn, m_ClearCancel;
        TextMeshPro m_ClearStatus, m_VersionLabel;
        string m_ActiveTrack = "llm";
        static readonly string[] TrackIds = { "llm", "3d", "image" };
        static readonly string[] TrackLabels = { "导演 AI", "3D 建模", "生图视觉" };
        TextMeshPro Txt(Transform p, string name, string text, float w, float h, float font,
            Color color, TextAlignmentOptions align, float x, float y)
            => LabelOf(AddLabel(p, name, text, w, h, font, color, align, x, y));
        void Helper(Transform p, string name, string text, float y)
            => AddLabel(p, name, text, .64f, .022f, 13.5f, V5SpatialKit.Muted, TextAlignmentOptions.Left, .125f, y);
        void RowTitle(Transform p, string text, float y)
            => AddLabel(p, "L_" + text, text, .22f, .028f, 18f, Color.white, TextAlignmentOptions.Left, -.085f, y);
        void SegTitle(Transform p, string title, string key, float y, string[] labels, out Transform[] chips)
        {
            RowTitle(p, title, y);
            chips = SegRow(p, key, new Vector3(.27f, y, 0f), .34f, .044f, labels);
        }
        void SliderRow(Transform p, string title, string key, string id, float y, int steps, out TextMeshPro value)
        {
            AddLabel(p, "L_" + key, title, .42f, .026f, 18f, Color.white, TextAlignmentOptions.Left, .015f, y);
            value = Txt(p, "Val" + key, "", .19f, .024f, 14.5f, V5SpatialKit.TextSoft, TextAlignmentOptions.Right, .35f, y);
            AddSlider(p, key, id, new Vector3(.125f, y - .034f, 0f), .64f, .040f, steps);
        }
        void ToggleRow(Transform p, string title, string key, float y, string hint, out Transform chip)
        {
            AddLabel(p, "L_" + key, title, .46f, .026f, 18f, Color.white, TextAlignmentOptions.Left, .035f, y);
            chip = ToggleChip(p, key, new Vector3(.375f, y, 0f), new Vector2(.12f, .038f));
            Helper(p, key + "Hint", hint, y - .032f);
        }
        void BuildPages()
        {
            for (int i = 0; i < 5; i++)
            {
                var go = new GameObject("Page_" + V5GameSettings.TabIds[i]);
                go.transform.SetParent(m_Card, false);
                m_Pages[i] = go.transform;
            }
            BuildSpacePage(m_Pages[0]); BuildSoundPage(m_Pages[1]); BuildControlPage(m_Pages[2]);
            BuildModelPage(m_Pages[3]); BuildPrivacyPage(m_Pages[4]);
            for (int i = 1; i < 5; i++) m_Pages[i].gameObject.SetActive(false);
        }
        void BuildSpacePage(Transform p)
        {
            SegTitle(p, "背景", "BG", .166f, V5GameSettings.BackgroundNames, out m_Bg);
            Helper(p, "BgHint", "透视看到现实桌面；暗厅压暗环境，更适合沉浸看片与夜戏。", .130f);
            SliderRow(p, "沙盘桌面高度", "DESK_H", "SL_DESK_H", .070f, 5, out m_ValH);
            SliderRow(p, "沙盘桌面倾角", "DESK_T", "SL_DESK_T", -.006f, 5, out m_ValT);
            SegTitle(p, "画质档位", "QUALITY", -.092f, V5GameSettings.QualityNames, out m_Quality);
            Helper(p, "QualityHint", "调整抗锯齿档位，平衡续航与画面清晰度。", -.128f);
        }
        void BuildSoundPage(Transform p)
        {
            SegTitle(p, "音乐曲目", "SONG", .166f, new[] { "天光入室", "搭景手记", "末班车窗" }, out m_Song);
            Helper(p, "SongHint", "切换后立即淡入新曲目；拍摄与回看时自动静音。", .130f);
            SliderRow(p, "音乐音量", "MUSIC", "SL_MUSIC", .064f, 4, out m_ValMusic);
            SliderRow(p, "环境声", "AMBIENCE", "SL_AMBIENCE", -.026f, 4, out m_ValAmb);
            SliderRow(p, "交互提示音", "CUE", "SL_CUE", -.116f, 4, out m_ValCue);
            m_SoundStatus = Txt(p, "SoundStatus", "", .64f, .024f, 14f, V5SpatialKit.TextSoft, TextAlignmentOptions.Left, .125f, -.196f);
        }
        void BuildControlPage(Transform p)
        {
            SegTitle(p, "创作模式", "MODE", .166f, new[] { "随手拍", "专业导演机" }, out m_Mode);
            Helper(p, "ModeHint", "随手拍快速出片；专业导演机解锁焦段、A/B 机位与构图读数。", .130f);
            SegTitle(p, "转向/移动舒适度", "COMFORT", .056f, V5GameSettings.ComfortNames, out m_Comfort);
            Helper(p, "ComfortHint", "舒适转向减少大幅转身与快速位移，长时间拍摄更稳。", .020f);
            SegTitle(p, "默认磁吸", "SNAP", -.056f, V5GameSettings.SnapNames, out m_Snap);
            Helper(p, "SnapHint", "新建物体默认吸附方式，也可在顶栏「磁吸」临时切换。", -.092f);
        }
        void BuildModelPage(Transform p)
        {
            m_TrackChips = SegRow(p, "TRACK", new Vector3(.125f, .168f, 0f), .64f, .044f, TrackLabels,
                new[] { "ACT_V5_MC_TRACK_llm", "ACT_V5_MC_TRACK_3d", "ACT_V5_MC_TRACK_image" });
            m_ModelSummary = Txt(p, "ModelSummary", "", .64f, .022f, 14f, V5SpatialKit.TextSoft, TextAlignmentOptions.Left, .125f, .130f);
            for (int i = 0; i < 6; i++)
                m_SlotChips.Add(V5SpatialKit.AddChip(p, "Slot" + i, new Vector3(-.0923f + (i % 3) * .2173f, i < 3 ? .090f : .042f, 0f),
                    new Vector2(.2053f, .040f), "", "ACT_V5_MC_SEL_offline"));
            m_ModelDetail = Txt(p, "ModelDetail", "", .64f, .022f, 12.5f, V5SpatialKit.Muted, TextAlignmentOptions.Left, .125f, -.002f);
            string[] a1 = { "粘贴 Key", "测试连接", "清空此轨" }, a1i = { "ACT_V5_MC_SYNC", "ACT_V5_MC_TEST", "ACT_V5_MC_CLEAR" };
            string[] a2 = { "导出多视角", "完整面板", "导出成片" }, a2i = { "ACT_V5_LF_EXPORTREF", "ACT_V5_LF_MODELCFG", "ACT_V5_LF_EXPORT" };
            for (int i = 0; i < 3; i++)
            {
                float x = -.0923f + i * .2173f;
                V5SpatialKit.AddChip(p, "MCa" + i, new Vector3(x, -.044f, 0f), new Vector2(.2053f, .040f), a1[i], a1i[i]);
                V5SpatialKit.AddChip(p, "MCb" + i, new Vector3(x, -.090f, 0f), new Vector2(.2053f, .040f), a2[i], a2i[i]);
            }
            m_MemSummary = Txt(p, "MemSummary", "", .64f, .022f, 13.5f, V5SpatialKit.TextSoft, TextAlignmentOptions.Left, .125f, -.132f);
            m_TgMemAuto = ToggleChip(p, "MEMAUTO", new Vector3(-.040f, -.170f, 0f), new Vector2(.31f, .038f));
            V5SpatialKit.AddChip(p, "Btn_MemTrim", new Vector3(.295f, -.170f, 0f), new Vector2(.30f, .038f), "释放未用模型", Prefix + "MEM_TRIM");
            AddLabel(p, "L_MemBudget", "本地模型内存预算", .42f, .024f, 16f, Color.white, TextAlignmentOptions.Left, .015f, -.206f);
            m_ValMem = Txt(p, "ValMem", "", .19f, .024f, 14.5f, V5SpatialKit.TextSoft, TextAlignmentOptions.Right, .35f, -.206f);
            m_SlMem = AddSlider(p, "MEM_BUDGET", "SL_MEM_BUDGET", new Vector3(.125f, -.240f, 0f), .64f, .036f, 4);
        }
        void BuildPrivacyPage(Transform p)
        {
            AddLabel(p, "L_KeyIsolation", "本机密钥隔离", .64f, .030f, 19f, Color.white, TextAlignmentOptions.Left, .125f, .166f);
            Helper(p, "KeyHint", "密钥只写入本机私有目录，不随工程或安装包分发，界面只显示掩码。", .136f);
            m_ClearBtn = V5SpatialKit.AddChip(p, "Btn_ClearKeys", new Vector3(.27f, .086f, 0f), new Vector2(.34f, .042f), "清除本机密钥", Prefix + "CLEARKEYS");
            m_ClearStatus = Txt(p, "ClearStatus", "", .64f, .022f, 13.5f, V5SpatialKit.Muted, TextAlignmentOptions.Left, .125f, .048f);
            m_ClearCancel = V5SpatialKit.AddChip(p, "Btn_ClearCancel", new Vector3(.27f, .008f, 0f), new Vector2(.20f, .034f), "取消清除", Prefix + "CLEARKEYS_CANCEL");
            ToggleRow(p, "联机同场（实验）", "NET", -.050f, "开启后可在实验室面板进入多人同场排戏，默认关闭。", out m_TgNet);
            ToggleRow(p, "观众实验室", "LAB", -.126f, "开启观众试看采样；关闭不影响本地离线剪辑与导出。", out m_TgLab);
            ToggleRow(p, "强制离线规则", "OFFLINE", -.202f, "开启后只走本地规则，不发起任何在线生成请求。", out m_TgOffline);
            m_VersionLabel = Txt(p, "Version", "", .64f, .022f, 13f, V5SpatialKit.Muted, TextAlignmentOptions.Left, .125f, -.270f);
        }
        void RefreshModel()
        {
            int trackIdx = Mathf.Max(0, Array.IndexOf(TrackIds, m_ActiveTrack));
            SetSelected(m_TrackChips, trackIdx);
            var active = V5ModelSlots.ActiveOfTrack(m_ActiveTrack);
            if (m_ModelSummary != null) m_ModelSummary.text = V5ModelSlots.StatusSummary() + " · 本地免费保底可用";
            var list = V5ModelSlots.SlotsOfTrack(m_ActiveTrack);
            for (int i = 0; i < m_SlotChips.Count; i++)
            {
                var chip = m_SlotChips[i];
                if (chip == null) continue;
                bool show = i < list.Count;
                if (chip.gameObject.activeSelf != show) chip.gameObject.SetActive(show);
                if (!show) continue;
                var item = list[i];
                var piece = chip.GetComponent<Sp01Piece>();
                if (piece != null) piece.pieceId = "ACT_V5_MC_SEL_" + item.id;
                var lbl = LabelOf(chip);
                if (lbl != null && lbl.text != item.shortName) lbl.text = item.shortName;
                var st = chip.GetComponent<Sp01ChipState>();
                if (st != null) st.selected = active != null && active.id == item.id;
            }
            if (m_ModelDetail != null && active != null)
            {
                string ep = string.IsNullOrEmpty(active.endpoint) ? "本地运行" : V5SpatialKit.Shorten(active.endpoint.Replace("https://", "").Replace("http://", ""), 16);
                m_ModelDetail.text = ep + " | " + V5SpatialKit.Shorten(active.model, 12) + " | " + V5ModelSlots.KeyStatus(active) + " | " + V5ModelMemory.PolicyOf(active);
            }
            V5ModelMemory.SyncSlots();
            if (m_MemSummary != null) m_MemSummary.text = V5ModelMemory.Summary() + " · 云端按需不占本机";
            RefreshSliderVisual("MEM_BUDGET");
            if (m_ValMem != null) m_ValMem.text = V5ModelMemory.BudgetMb + " MB";
            SetToggle(m_TgMemAuto, V5ModelMemory.AutoEvict, "自动释放：开", "自动释放：关");
        }
        void RefreshPrivacy()
        {
            SetToggle(m_TgNet, LabFeatureFlags.MultiplayerLabEnabled);
            SetToggle(m_TgLab, LabFeatureFlags.AudienceLabEnabled);
            var ai = FindAnyObjectByType<Sp01AiBridge>();
            SetToggle(m_TgOffline, ai != null ? ai.forceOffline : LabFeatureFlags.OfflineDemo);
            if (m_ClearBtn != null)
            {
                var lbl = LabelOf(m_ClearBtn);
                if (lbl != null) lbl.text = ClearConfirm ? "确认清除全部密钥？" : "清除本机密钥";
            }
            if (m_ClearCancel != null && m_ClearCancel.gameObject.activeSelf != ClearConfirm)
                m_ClearCancel.gameObject.SetActive(ClearConfirm);
            if (m_ClearStatus != null)
                m_ClearStatus.text = ClearConfirm ? "再点一次确认清除本机全部密钥；不会影响作品。"
                    : "本机已保存密钥 " + CountKeys() + " 项 · 清除后需重新配置";
            if (m_VersionLabel != null)
                m_VersionLabel.text = "镜场 ShotField · 版本 " + V5GameSettings.DisplayVersion + " · AGPL-3.0 开源协议";
        }
        int CountKeys()
        {
            int n = 0;
            var all = V5ModelSlots.Slots;
            for (int i = 0; i < all.Count; i++) if (all[i] != null && !string.IsNullOrEmpty(all[i].apiKey)) n++;
            if (!string.IsNullOrWhiteSpace(LocalAiConfig.LoadDeepSeek()?.ApiKey)) n++;
            if (!string.IsNullOrWhiteSpace(LocalAiConfig.LoadTripo()?.ApiKey)) n++;
            return n;
        }
        static bool TryOpt(string cmd, string key, out int idx)
        {
            idx = -1;
            string prefix = Prefix + key + "_";
            return cmd.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(cmd.Substring(prefix.Length), out idx);
        }
        string HandlePageCommand(string cmd)
        {
            if (TryOpt(cmd, "BG", out int v))
            {
                V5GameSettings.Background = v; V5GameSettings.ApplyBackground(); RefreshAllPages(); Click();
                return LastNote = "背景：" + V5GameSettings.BackgroundNames[Mathf.Clamp(v, 0, 1)];
            }
            if (TryOpt(cmd, "QUALITY", out v))
            {
                V5GameSettings.Quality = v; V5GameSettings.ApplyQuality(); RefreshAllPages(); Click();
                return LastNote = "画质：" + V5GameSettings.QualityNames[Mathf.Clamp(v, 0, 2)];
            }
            if (TryOpt(cmd, "MODE", out v))
            {
                V5GameSettings.SetProMode(v == 1); Close(); Click();
                return LastNote = v == 1 ? "已切换：专业扛机模式" : "已切换：手机新手模式";
            }
            if (TryOpt(cmd, "COMFORT", out v))
            {
                V5GameSettings.Comfort = v; RefreshAllPages(); Click();
                return LastNote = "舒适度：" + V5GameSettings.ComfortNames[Mathf.Clamp(v, 0, 1)];
            }
            if (TryOpt(cmd, "SNAP", out v))
            {
                V5GameSettings.SnapIndex = v; V5GameSettings.ApplySnap(m_Shell); RefreshAllPages(); Click();
                return LastNote = "默认磁吸：" + V5GameSettings.SnapNames[Mathf.Clamp(v, 0, 2)];
            }
            if (TryOpt(cmd, "SONG", out v))
            {
                v = Mathf.Clamp(v, 0, 2);
                var snd = FindAnyObjectByType<Sp01Sound>();
                if (snd != null) snd.SetSong(v); else { PlayerPrefs.SetInt("SP01.Sound.song", v); PlayerPrefs.Save(); }
                RefreshAllPages(); Click();
                return LastNote = "音乐曲目：" + Sp01Sound.SongName(v);
            }
            if (cmd.StartsWith(Prefix + "SL_", StringComparison.Ordinal))
            {
                string key = cmd.Substring((Prefix + "SL_").Length);
                if (m_Sliders.TryGetValue(key, out var ui))
                {
                    int next = (SliderIndexOf(key) + 1) % Mathf.Max(1, ui.steps);
                    ApplySlider(key, next, true);
                    return LastNote = "已调整：" + key + " = " + next;
                }
            }
            if (cmd == Prefix + "TG_MEMAUTO")
            {
                V5ModelMemory.SetAutoEvict(!V5ModelMemory.AutoEvict); RefreshAllPages(); Click();
                return LastNote = "模型内存：自动释放 " + (V5ModelMemory.AutoEvict ? "开" : "关");
            }
            if (cmd == Prefix + "MEM_TRIM")
            {
                int freed = V5ModelMemory.TrimUnused(); RefreshAllPages(); Click();
                return LastNote = freed > 0 ? "模型内存：已释放 " + freed + " MB" : "模型内存：没有可释放的未用模型";
            }
            if (cmd == Prefix + "TG_NET")
            {
                LabFeatureFlags.SetMultiplayerLabEnabled(!LabFeatureFlags.MultiplayerLabEnabled); RefreshAllPages(); Click();
                return LastNote = "联机同场（实验）：" + (LabFeatureFlags.MultiplayerLabEnabled ? "开" : "关");
            }
            if (cmd == Prefix + "TG_LAB")
            {
                LabFeatureFlags.SetAudienceLabEnabled(!LabFeatureFlags.AudienceLabEnabled); RefreshAllPages(); Click();
                return LastNote = "观众实验室：" + (LabFeatureFlags.AudienceLabEnabled ? "开" : "关");
            }
            if (cmd == Prefix + "TG_OFFLINE")
            {
                var ai = FindAnyObjectByType<Sp01AiBridge>();
                bool next = ai != null ? !ai.forceOffline : !LabFeatureFlags.OfflineDemo;
                Sp01GuideCard.SetOfflineMode(next); RefreshAllPages(); Click();
                return LastNote = next ? "已切为强制离线规则" : "已切为优先在线模式";
            }
            if (cmd == Prefix + "CLEARKEYS_CANCEL")
            {
                ClearConfirm = false; RefreshAllPages(); Click();
                return LastNote = "已取消清除密钥";
            }
            if (cmd == Prefix + "CLEARKEYS")
            {
                if (!ClearConfirm)
                {
                    if (CountKeys() == 0) { Click(); return LastNote = "未配置密钥，无需清除"; }
                    ClearConfirm = true; RefreshAllPages(); Click();
                    return LastNote = "请再次点击确认：清除本机全部密钥？";
                }
                int cleared = V5ModelSlots.ClearAllKeys();
                if (!string.IsNullOrWhiteSpace(LocalAiConfig.LoadDeepSeek()?.ApiKey)) { LocalAiConfig.SaveApiKey("deepseek", ""); cleared++; }
                if (!string.IsNullOrWhiteSpace(LocalAiConfig.LoadTripo()?.ApiKey)) { LocalAiConfig.SaveApiKey("tripo", ""); cleared++; }
                FindAnyObjectByType<Sp01AiBridge>()?.SnapshotConfig();
                ClearConfirm = false; RefreshAllPages(); Click();
                return LastNote = "已清空本机密钥 " + cleared + " 项（不影响作品）";
            }
            if (cmd == "ACT_V5_LF_EXPORTREF")
            {
                string proj = m_Shell != null ? m_Shell.ActiveProjectId() : V5HarnessKernel.Shared.ActiveProjectId();
                var manifest = V5ModelSlots.ExportViewpointReferences(proj);
                string note = "导出多视角：已导出 " + manifest.views.Count + " 张视图 + 清单";
                if (m_Shell != null && m_Shell.Experience != null) m_Shell.Experience.ForceFeedback(note); else LastNote = note;
                RefreshAllPages(); Click();
                return note;
            }
            if (cmd == "ACT_V5_LF_MODELCFG" || cmd == "ACT_V5_LF_EXPORT")
            {
                Close();
                return m_Shell != null && m_Shell.Experience != null ? m_Shell.Experience.HandleCommand(cmd) : "设置中心：未就绪";
            }
            if (cmd.StartsWith("ACT_V5_MC_TRACK_", StringComparison.Ordinal))
            {
                string tr = cmd.Substring("ACT_V5_MC_TRACK_".Length);
                if (Array.IndexOf(TrackIds, tr) >= 0) m_ActiveTrack = tr;
                RefreshAllPages(); Click();
                return LastNote = "模型配置：" + (tr == "3d" ? "3D 建模" : tr == "image" ? "生图视觉" : "导演 AI") + " 独立配置";
            }
            if (cmd.StartsWith("ACT_V5_MC_SEL_", StringComparison.Ordinal))
            {
                string id = cmd.Substring("ACT_V5_MC_SEL_".Length);
                var found = V5ModelSlots.Find(id);
                if (found != null && !string.IsNullOrEmpty(found.track)) m_ActiveTrack = found.track;
                string r = V5ModelSlots.SetActiveSlot(id);
                V5ModelMemory.Touch(id);
                RefreshAllPages(); Click();
                return LastNote = r;
            }
            var slot = V5ModelSlots.ActiveOfTrack(m_ActiveTrack);
            if (cmd == "ACT_V5_MC_SYNC")
            {
                LastNote = slot != null ? V5ModelSlots.PasteFromClipboardOrSync(slot.id) : "请先选定模型";
                RefreshAllPages(); Click();
                return LastNote;
            }
            if (cmd == "ACT_V5_MC_TEST")
            {
                LastNote = slot != null ? V5ModelSlots.TestSlot(slot.id) : "请先选定模型";
                RefreshAllPages(); Click();
                return LastNote;
            }
            if (cmd == "ACT_V5_MC_CLEAR")
            {
                if (slot == null) return LastNote = "请先选定模型";
                int cleared = V5ModelSlots.ClearTrackKeys(slot.track);
                LastNote = cleared > 0 ? "已清空本轨密钥 " + cleared + " 项（其它轨不受影响）" : "本轨暂无可清空的密钥";
                RefreshAllPages(); Click();
                return LastNote;
            }
            LastNote = "设置中心：未知操作 " + cmd;
            return LastNote;
        }
    }
}
