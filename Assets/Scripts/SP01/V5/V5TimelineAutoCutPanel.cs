// V5 剪映式 AI 自动粗剪 → 无损落入多轨精剪面板：
// 一键按 3 档节奏（紧凑/舒缓/叙事）调用 V5AutoCutEngine + V5HarnessKernel 生成 RoughCutTimelineDto，
// 落到可编辑多轨时间线（视频轨 Clip / 字幕轨 / BGM 节拍轨），人工可裁入出点、调顺序、切 A/B、
// 改字幕、删减/锁定单条片段；保留锁定片段不被重新粗剪覆盖；一键衔接既有 Sp01TakeDirector 护照保存
// 与 Sp01ExportBridge 16:9 参考导出链。全部世界空间暗玻璃图元，不新建第二套时间轴数据模型。

using System;
using System.Collections.Generic;
using System.IO;
using ShotField.RuntimeUI;
using ShotField.SP01.Harness;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5TimelineAutoCutPanel : MonoBehaviour
    {
        const float kW = 0.78f;
        const float kH = 0.48f;
        const float kRowClipY = 0.018f;

        V5StudioShellBridge m_Shell;
        Transform m_Root, m_Card, m_ClipRow, m_SubRow, m_AudioRow;
        TextMeshPro m_Title, m_Info, m_SubtitleInfo, m_AudioInfo;
        Transform m_BtnClose;
        readonly List<Transform> m_ClipCards = new List<Transform>();
        readonly List<Transform> m_ClipOutlines = new List<Transform>();
        readonly List<Transform> m_SubLabels = new List<Transform>();
        bool m_Built;
        int m_SelectedIndex;
        string m_SelectedClipId = "";

        public bool IsOpen { get; private set; }
        public string LastNote { get; private set; } = "粗剪：未打开";
        public string Rhythm { get; private set; } = "Balanced";
        public RoughCutTimelineDto Timeline => V5HarnessKernel.Shared.GetTimeline(ActiveProject());
        public int SelectedIndex => m_SelectedIndex;
        public RoughCutClipDto SelectedClip
        {
            get
            {
                var tl = Timeline;
                var vt = tl != null ? tl.VideoTrack : null;
                if (vt == null || vt.clips == null || vt.clips.Count == 0) return null;
                int i = Mathf.Clamp(m_SelectedIndex, 0, vt.clips.Count - 1);
                return vt.clips[i];
            }
        }
        public int ClipCount => Timeline != null && Timeline.VideoTrack != null ? Timeline.VideoTrack.clips.Count : 0;
        public string SelectedClipId => SelectedClip != null ? SelectedClip.clipId : "";
        public Transform UiRoot => m_Root;

        string ActiveProject() => m_Shell != null ? m_Shell.ActiveProjectId() : V5HarnessKernel.Shared.ActiveProjectId();

        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var rootGo = new GameObject("[V5TimelineAutoCutPanel]");
            rootGo.transform.SetParent(transform, false);
            m_Root = rootGo.transform;
            m_Card = V5SpatialKit.CreateCard(m_Root, "Card", "", new Vector2(kW, kH),
                V5SpatialKit.CardDark, false, SpatialUiKit.CornerCard);
            m_Title = V5SpatialKit.AddLabel(m_Card, "Title", "AI 粗剪 · 多轨精剪", kW - 0.16f, 0.056f, 46f,
                SpatialUiKit.TextPrimary, TextAlignmentOptions.Left, -0.025f, 0.196f).GetComponentInChildren<TextMeshPro>(true);
            m_Info = V5SpatialKit.AddLabel(m_Card, "Info", "等待 AI 粗剪", kW - 0.07f, 0.032f, 25f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, 0.145f).GetComponentInChildren<TextMeshPro>(true);
            m_BtnClose = V5SpatialKit.AddChip(m_Card, "Btn_Close", new Vector3(0.31f, 0.192f, 0f),
                new Vector2(.11f, .058f), "关闭", "ACT_V5_TL_CLOSE");

            MakeChip("RhythmPunchy", "紧凑", "ACT_V5_TL_CUT_PUNCHY", -.285f, .079f, .13f, .056f);
            MakeChip("RhythmCalm", "舒缓", "ACT_V5_TL_CUT_CALM", -.135f, .079f, .13f, .056f);
            MakeChip("RhythmBalanced", "叙事粗剪", "ACT_V5_TL_CUT_BALANCED", .023f, .079f, .15f, .056f);
            MakeChip("Frame", "剪辑与构图", "ACT_V5_TL_FRAME", .245f, .079f, .21f, .056f, true);

            V5SpatialKit.AddLabel(m_Card, "TrackVideo", "视频轨", 0.10f, 0.034f, 26f, V5SpatialKit.GoldSoft,
                TextAlignmentOptions.Left, -0.325f, kRowClipY);
            V5SpatialKit.AddLabel(m_Card, "TrackSub", "字幕轨", 0.10f, 0.034f, 26f, V5SpatialKit.GoldSoft,
                TextAlignmentOptions.Left, -0.325f, -0.056f);
            V5SpatialKit.AddLabel(m_Card, "TrackAudio", "配乐节拍", 0.10f, 0.034f, 26f, V5SpatialKit.GoldSoft,
                TextAlignmentOptions.Left, -0.325f, -0.097f);

            m_ClipRow = NewRow("ClipRow");
            m_SubRow = NewRow("SubRow");
            m_AudioRow = NewRow("AudioRow");
            m_AudioInfo = V5SpatialKit.AddLabel(m_AudioRow, "AudioInfo", "等待粗剪", 0.60f, 0.032f, 24f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0.09f, -0.097f).GetComponentInChildren<TextMeshPro>(true);

            MakeChip("TrimInMinus", "入点-", "ACT_V5_TL_TRIM_IN_MINUS", -0.30f, -0.143f, 0.112f, 0.040f);
            MakeChip("TrimInPlus", "入点+", "ACT_V5_TL_TRIM_IN_PLUS", -0.18f, -0.143f, 0.112f, 0.040f);
            MakeChip("TrimOutMinus", "出点-", "ACT_V5_TL_TRIM_OUT_MINUS", -0.06f, -0.143f, 0.112f, 0.040f);
            MakeChip("TrimOutPlus", "出点+", "ACT_V5_TL_TRIM_OUT_PLUS", 0.06f, -0.143f, 0.112f, 0.040f);
            MakeChip("MoveLeft", "左移", "ACT_V5_TL_MOVE_LEFT", 0.18f, -0.143f, 0.112f, 0.040f);
            MakeChip("MoveRight", "右移", "ACT_V5_TL_MOVE_RIGHT", 0.30f, -0.143f, 0.112f, 0.040f);

            MakeChip("SwapCam", "A/B机位", "ACT_V5_TL_CAM", -0.30f, -0.196f, 0.112f, 0.040f);
            MakeChip("EditSub", "字幕", "ACT_V5_TL_SUB", -0.18f, -0.196f, 0.112f, 0.040f);
            MakeChip("DeleteClip", "删减", "ACT_V5_TL_DEL", -0.06f, -0.196f, 0.112f, 0.040f);
            MakeChip("LockClip", "锁定", "ACT_V5_TL_LOCK", 0.06f, -0.196f, 0.112f, 0.040f);
            MakeChip("SavePassport", "保存", "ACT_V5_TL_SAVE", 0.18f, -0.196f, 0.112f, 0.040f);
            MakeChip("ExportRef", "导出", "ACT_V5_TL_EXPORT", 0.30f, -0.196f, 0.112f, 0.040f);

            V5SpatialKit.SetLayer(m_Root.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
            m_Root.gameObject.SetActive(false);
            m_Built = true;
        }

        Transform NewRow(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(m_Card, false);
            return go.transform;
        }

        Transform MakeChip(string name, string text, string id, float x, float y, float w, float h, bool primary = false)
        {
            return V5SpatialKit.AddChip(m_Card, "Btn_" + name, new Vector3(x, y, 0f), new Vector2(w, h),
                text, id, primary);
        }

        public void SetVisible(bool visible)
        {
            if (!m_Built || m_Root == null) return;
            bool want = IsOpen && visible;
            if (m_Root.gameObject.activeSelf != want) m_Root.gameObject.SetActive(want);
        }

        public void Open()
        {
            if (!m_Built) return;
            if (IsOpen && m_Root != null && m_Root.gameObject.activeSelf) { Refresh(); return; }
            if (m_Shell != null) m_Shell.NotifyOverlayOpened("timeline");
            IsOpen = true;
            if (m_Root != null) m_Root.gameObject.SetActive(true);
            Refresh();
            LayoutNow();
        }

        public void Close()
        {
            IsOpen = false;
            if (m_Root != null) m_Root.gameObject.SetActive(false);
            LastNote = "粗剪：面板已收起";
        }

        public string Toggle()
        {
            if (IsOpen) Close(); else Open();
            return LastNote;
        }

        public void OnProjectChanged()
        {
            m_SelectedIndex = 0;
            m_SelectedClipId = "";
            if (IsOpen) Refresh();
        }

        public string HandleCommand(string cmd)
        {
            if (cmd == "ACT_V5_TL_FRAME")
            {
                Close();
                return Sp01CommandMap.Route("ACT_DESK_FRAME");
            }
            if (cmd == "ACT_V5_TL_CLOSE") { Close(); return LastNote; }
            if (cmd == "ACT_V5_TL_CUT_PUNCHY") return OneClickAutoCut("Punchy");
            if (cmd == "ACT_V5_TL_CUT_CALM") return OneClickAutoCut("Calm");
            if (cmd == "ACT_V5_TL_CUT_BALANCED") return OneClickAutoCut("Balanced");
            if (!IsOpen) Open();
            if (cmd.StartsWith("ACT_V5_TL_SELECT_") && int.TryParse(cmd.Substring("ACT_V5_TL_SELECT_".Length), out int idx))
            {
                SelectClip(idx);
                return LastNote;
            }
            var clip = SelectedClip;
            if (clip == null) { LastNote = "粗剪：没有可编辑片段"; return LastNote; }
            var tl = Timeline;
            switch (cmd)
            {
                case "ACT_V5_TL_TRIM_IN_MINUS": return TrimSelected(true, -0.2f, tl);
                case "ACT_V5_TL_TRIM_IN_PLUS": return TrimSelected(true, 0.2f, tl);
                case "ACT_V5_TL_TRIM_OUT_MINUS": return TrimSelected(false, -0.2f, tl);
                case "ACT_V5_TL_TRIM_OUT_PLUS": return TrimSelected(false, 0.2f, tl);
                case "ACT_V5_TL_MOVE_LEFT": return MoveSelected(-1, tl);
                case "ACT_V5_TL_MOVE_RIGHT": return MoveSelected(1, tl);
                case "ACT_V5_TL_CAM": return ToggleCamera(clip, tl);
                case "ACT_V5_TL_SUB": return CycleSubtitle(clip, tl);
                case "ACT_V5_TL_DEL": return DeleteSelected(tl);
                case "ACT_V5_TL_LOCK": return ToggleLock(clip, tl);
                case "ACT_V5_TL_SAVE": return SavePassports();
                case "ACT_V5_TL_EXPORT": return ExportReference();
            }
            LastNote = "粗剪：未知命令 " + cmd;
            return LastNote;
        }

        public string SelectClip(int index)
        {
            var tl = Timeline;
            var vt = tl != null ? tl.VideoTrack : null;
            if (vt == null || vt.clips == null || vt.clips.Count == 0) { LastNote = "粗剪：没有片段"; return LastNote; }
            m_SelectedIndex = Mathf.Clamp(index, 0, vt.clips.Count - 1);
            m_SelectedClipId = vt.clips[m_SelectedIndex].clipId;
            Refresh();
            LastNote = $"粗剪：选中片段 {m_SelectedIndex + 1}/{vt.clips.Count}";
            return LastNote;
        }

        public string OneClickAutoCut(string rhythm)
        {
            if (!m_Built) return "粗剪：未就绪";
            var kernel = V5HarnessKernel.Shared;
            string proj = ActiveProject();
            var graph = kernel.CanvasFor(proj);
            var shots = graph.NodesOfKind(V5NodeKinds.CameraShot);
            if (shots.Count == 0) { LastNote = "AI 粗剪：画布中没有镜头节点，先生成一句话画布"; return LastNote; }
            var prev = kernel.GetTimeline(proj);
            string prevJson = prev != null ? JsonUtility.ToJson(prev) : "";
            string norm = V5AutoCutEngine.NormalizeRhythm(rhythm);
            Rhythm = norm;
            float target = prev != null && prev.targetDurationSeconds > 0f ? prev.targetDurationSeconds : 12f;
            string projId = kernel.ActiveProjectId();
            string ver = kernel.CurrentVersion(projId);
            var intent = new HarnessIntent
            {
                tool = HarnessToolNames.TimelineAutoCut,
                rhythm = norm,
                targetDurationSeconds = target
            };
            kernel.State.IssueApproval(projId, ver, intent, 1);
            var rec = kernel.Execute(new HarnessRequest
            {
                protocol = "sf.draft.1", projectId = projId, taskId = "v5autocut",
                requestId = "v5autocut_" + Guid.NewGuid().ToString("N").Substring(0, 10),
                baseVersion = ver, intent = intent
            });
            if (!rec.ok) { LastNote = "AI 粗剪失败：" + (rec.error != null ? rec.error.code + " " + rec.error.message : "未知"); return LastNote; }
            var tl = rec.resultData as RoughCutTimelineDto ?? kernel.GetTimeline(proj);
            if (tl == null) { LastNote = "AI 粗剪失败：无时间线"; return LastNote; }
            if (prev != null) PreserveLocked(prev, tl);
            Reflow(tl);
            SaveTimelineFile(proj, tl);
            m_SelectedIndex = 0;
            m_SelectedClipId = tl.VideoTrack != null && tl.VideoTrack.clips.Count > 0 ? tl.VideoTrack.clips[0].clipId : "";
            Open();
            LastNote = $"AI 粗剪：{RhythmLabel(norm)} · {tl.VideoTrack.clips.Count} 段 · {tl.durationSeconds:0.##}s（可无损精剪）";
            return LastNote;
        }

        static string RhythmLabel(string r)
        {
            if (r == "Punchy") return "紧凑";
            if (r == "Calm") return "舒缓";
            return "叙事";
        }

        static void PreserveLocked(RoughCutTimelineDto prev, RoughCutTimelineDto next)
        {
            var pvt = prev.VideoTrack;
            var nvt = next.VideoTrack;
            if (pvt == null || nvt == null) return;
            for (int i = 0; i < nvt.clips.Count; i++)
            {
                var c = nvt.clips[i];
                for (int j = 0; j < pvt.clips.Count; j++)
                {
                    var p = pvt.clips[j];
                    if (!p.locked || p.sourceShotId != c.sourceShotId) continue;
                    c.duration = p.duration;
                    c.sourceIn = p.sourceIn;
                    c.sourceOut = p.sourceOut;
                    c.camera = p.camera;
                    c.transitionIn = p.transitionIn;
                    c.editable = p.editable;
                    c.humanEdited = p.humanEdited;
                    c.locked = true;
                    break;
                }
            }
        }

        string TrimSelected(bool trimIn, float delta, RoughCutTimelineDto tl)
        {
            var clip = SelectedClip;
            if (clip == null || tl == null) { LastNote = "粗剪：没有选中片段"; return LastNote; }
            if (clip.locked) { LastNote = "粗剪：片段已锁定，先解锁再裁剪"; return LastNote; }
            if (!trimIn && delta < 0f) delta = -Mathf.Min(0.2f, Mathf.Max(0f, clip.duration - 0.3f));
            if (trimIn && delta > 0f) delta = Mathf.Min(0.2f, Mathf.Max(0f, clip.duration - 0.3f));
            if (trimIn)
            {
                clip.sourceIn = Mathf.Max(0f, clip.sourceIn + delta);
                clip.duration = Mathf.Max(0.3f, clip.duration - delta);
            }
            else
            {
                clip.duration = Mathf.Max(0.3f, clip.duration + delta);
            }
            clip.sourceIn = Round3(clip.sourceIn);
            clip.duration = Round3(clip.duration);
            clip.sourceOut = Round3(clip.sourceIn + clip.duration);
            clip.humanEdited = true;
            Reflow(tl);
            SaveTimelineFile(ActiveProject(), tl);
            Refresh();
            LastNote = $"精剪：{(trimIn ? "入点" : "出点")} {clip.clipId} IN {clip.sourceIn:0.##} OUT {clip.sourceOut:0.##}";
            return LastNote;
        }

        string MoveSelected(int dir, RoughCutTimelineDto tl)
        {
            var vt = tl != null ? tl.VideoTrack : null;
            if (vt == null || vt.clips.Count < 2) { LastNote = "粗剪：片段不足，无法移动"; return LastNote; }
            int i = Mathf.Clamp(m_SelectedIndex, 0, vt.clips.Count - 1);
            int j = i + dir;
            if (j < 0 || j >= vt.clips.Count) { LastNote = "粗剪：已到轨道边界"; return LastNote; }
            var a = vt.clips[i];
            var b = vt.clips[j];
            if (a.locked || b.locked) { LastNote = "粗剪：锁定片段不可移动"; return LastNote; }
            vt.clips[i] = b;
            vt.clips[j] = a;
            m_SelectedIndex = j;
            m_SelectedClipId = vt.clips[j].clipId;
            a.humanEdited = true;
            Reflow(tl);
            SaveTimelineFile(ActiveProject(), tl);
            Refresh();
            LastNote = $"精剪：{a.clipId} 已{(dir < 0 ? "左" : "右")}移";
            return LastNote;
        }

        string ToggleCamera(RoughCutClipDto clip, RoughCutTimelineDto tl)
        {
            if (clip.locked) { LastNote = "粗剪：片段已锁定"; return LastNote; }
            clip.camera = clip.camera == "A" ? "B" : "A";
            clip.humanEdited = true;
            SaveTimelineFile(ActiveProject(), tl);
            Refresh();
            LastNote = $"精剪：{clip.clipId} 切到机位 {clip.camera}";
            return LastNote;
        }

        string CycleSubtitle(RoughCutClipDto clip, RoughCutTimelineDto tl)
        {
            var st = tl != null ? tl.SubtitleTrack : null;
            if (st == null) { LastNote = "粗剪：无字幕轨"; return LastNote; }
            var sub = st.subtitles.Find(x => x.clipId == clip.clipId);
            if (sub == null) { LastNote = "粗剪：片段没有字幕条目"; return LastNote; }
            if (sub.locked) { LastNote = "粗剪：字幕已锁定"; return LastNote; }
            string[] samples =
            {
                "字幕占位 " + (m_SelectedIndex + 1).ToString("D2"),
                "【雨夜】按新构图重拍",
                "【对白】" + V5SpatialKit.Shorten(clip.title, 8),
                "【旁白】这一刻，光落在镜场"
            };
            int cur = Array.IndexOf(samples, sub.text);
            sub.text = samples[(cur + 1 + samples.Length) % samples.Length];
            sub.placeholder = sub.text.StartsWith("字幕占位");
            sub.humanEdited = true;
            SaveTimelineFile(ActiveProject(), tl);
            Refresh();
            LastNote = "精剪：字幕 → " + sub.text;
            return LastNote;
        }

        string DeleteSelected(RoughCutTimelineDto tl)
        {
            var vt = tl != null ? tl.VideoTrack : null;
            if (vt == null || vt.clips.Count <= 1) { LastNote = "粗剪：至少保留 1 个片段"; return LastNote; }
            int i = Mathf.Clamp(m_SelectedIndex, 0, vt.clips.Count - 1);
            var clip = vt.clips[i];
            if (clip.locked) { LastNote = "粗剪：片段已锁定，拒绝删减"; return LastNote; }
            vt.clips.RemoveAt(i);
            var st = tl.SubtitleTrack;
            if (st != null) st.subtitles.RemoveAll(x => x.clipId == clip.clipId);
            m_SelectedIndex = Mathf.Clamp(i, 0, vt.clips.Count - 1);
            m_SelectedClipId = vt.clips[m_SelectedIndex].clipId;
            Reflow(tl);
            SaveTimelineFile(ActiveProject(), tl);
            Refresh();
            LastNote = "精剪：已删减片段 " + clip.clipId;
            return LastNote;
        }

        string ToggleLock(RoughCutClipDto clip, RoughCutTimelineDto tl)
        {
            clip.locked = !clip.locked;
            var st = tl != null ? tl.SubtitleTrack : null;
            if (st != null) foreach (var s in st.subtitles) if (s.clipId == clip.clipId) s.locked = clip.locked;
            SaveTimelineFile(ActiveProject(), tl);
            Refresh();
            LastNote = clip.locked ? "精剪：已锁定 " + clip.clipId : "精剪：已解锁 " + clip.clipId;
            return LastNote;
        }

        string SavePassports()
        {
            SaveTimelineFile(ActiveProject(), Timeline);
            var dir = FindAnyObjectByType<Sp01TakeDirector>();
            string msg = dir != null ? dir.SaveBoth() : "无导演链";
            string path = Sp01ProjectDocument.SaveFromScene();
            LastNote = "保存：" + msg + (string.IsNullOrEmpty(path) ? "" : " · 场景已保存");
            return LastNote;
        }

        string ExportReference()
        {
            SaveTimelineFile(ActiveProject(), Timeline);
            var ex = FindAnyObjectByType<Sp01ExportBridge>();
            if (ex == null) { LastNote = "导出：未挂载 Sp01ExportBridge"; return LastNote; }
            ex.ExportAllDeliverables();
            string last = ex.LastReport.Count > 0 ? ex.LastReport[ex.LastReport.Count - 1] : "导出已执行";
            LastNote = "参考导出：" + last;
            return LastNote;
        }

        void Refresh()
        {
            if (!m_Built) return;
            var tl = Timeline;
            var vt = tl != null ? tl.VideoTrack : null;
            for (int i = m_ClipRow.childCount - 1; i >= 0; i--)
            {
                var c = m_ClipRow.GetChild(i);
                c.gameObject.SetActive(false);
                Destroy(c.gameObject);
            }
            m_ClipCards.Clear();
            m_ClipOutlines.Clear();
            for (int i = m_SubRow.childCount - 1; i >= 0; i--)
            {
                var c = m_SubRow.GetChild(i);
                c.gameObject.SetActive(false);
                Destroy(c.gameObject);
            }
            m_SubLabels.Clear();
            if (tl == null || vt == null || vt.clips.Count == 0)
            {
                if (m_Info != null) m_Info.text = "等待「一键AI粗剪」· 无Key离线规则引擎可用";
                if (m_SubtitleInfo != null) m_SubtitleInfo.text = "字幕：—";
                if (m_AudioInfo != null) m_AudioInfo.text = "BGM：等待粗剪";
                return;
            }
            int n = vt.clips.Count;
            float avail = 0.56f;
            float gap = n > 1 ? 0.008f : 0f;
            float cw = Mathf.Min(0.16f, (avail - gap * (n - 1)) / n);
            float start = -0.22f;
            for (int i = 0; i < n; i++)
            {
                var clip = vt.clips[i];
                float x = start + cw * 0.5f + i * (cw + gap);
                var card = V5SpatialKit.CreateCard(m_ClipRow, "Clip_" + i, "ACT_V5_TL_SELECT_" + i,
                    new Vector2(cw - 0.008f, 0.088f), V5SpatialKit.KindColor(V5NodeKinds.CameraShot),
                    true, SpatialUiKit.CornerControl);
                card.localPosition = new Vector3(x, kRowClipY, -0.002f);
                var outline = Sp01RailGfx.Plate("Outline", card, new Vector2(cw + 0.004f, 0.096f),
                    V5SpatialKit.Gold, 0.004f, SpatialUiKit.CornerControl);
                bool sel = i == Mathf.Clamp(m_SelectedIndex, 0, n - 1);
                if (outline != null) outline.gameObject.SetActive(sel);
                V5SpatialKit.AddLabel(card, "T", V5SpatialKit.Shorten(clip.title, 7), cw - 0.016f, 0.034f, 34f,
                    SpatialUiKit.TextPrimary, TextAlignmentOptions.Left, -0.002f, 0.016f);
                V5SpatialKit.AddLabel(card, "S", clip.camera + " · " + clip.duration.ToString("0.0") + "s"
                    + (clip.humanEdited ? " ·手改" : "") + (clip.locked ? " ·锁" : ""),
                    cw - 0.016f, 0.026f, 24f, V5SpatialKit.TextSoft, TextAlignmentOptions.Left, -0.002f, -0.02f);
                V5SpatialKit.SetLayer(card.gameObject, 5);
                m_ClipCards.Add(card);
                m_ClipOutlines.Add(outline);

                var st = tl.SubtitleTrack;
                string subText = "—";
                if (st != null)
                {
                    var sub = st.subtitles.Find(s => s.clipId == clip.clipId);
                    if (sub != null) subText = sub.text;
                }
                var subLab = V5SpatialKit.AddLabel(m_SubRow, "Sub_" + i, V5SpatialKit.Shorten(subText, (int)Mathf.Max(4, cw * 42f)),
                    cw - 0.008f, 0.028f, 21f, V5SpatialKit.TextSoft, TextAlignmentOptions.Left, x, -0.056f);
                m_SubLabels.Add(subLab);
            }
            var selClip = SelectedClip;
            if (m_Info != null)
            {
                string rhythmLabel = tl.rhythm == "Punchy" ? "紧凑" : tl.rhythm == "Calm" ? "舒缓" : "叙事";
                m_Info.text = V5ProductExperience.IsProMode
                    ? $"{rhythmLabel} · {tl.durationSeconds:0.##}s · {n} 段"
                      + (selClip != null ? $" · 选中 {selClip.clipId} {selClip.camera} IN {selClip.sourceIn:0.##} OUT {selClip.sourceOut:0.##}" : "")
                    : $"{rhythmLabel} · {tl.durationSeconds:0.##}s · {n} 段" + (selClip != null ? $" · 镜头 {m_SelectedIndex + 1}" : "");
            }
            if (m_SubtitleInfo != null)
            {
                var st = tl.SubtitleTrack;
                m_SubtitleInfo.text = st != null && st.subtitles.Count > 0 ? "字幕：" + V5SpatialKit.Shorten(selClip != null ? SubOf(st, selClip.clipId) : st.subtitles[0].text, 26) : "字幕：—";
            }
            if (m_AudioInfo != null)
            {
                var at = tl.AudioTrack;
                int beats = at != null ? at.beats.Count : 0;
                m_AudioInfo.text = at != null
                    ? (V5ProductExperience.IsProMode ? $"BGM：{tl.bpm:0} BPM · {beats} 拍 · 可编辑多轨" : $"配乐：{beats} 个节拍 · 可编辑")
                    : "配乐：—";
            }
            V5SpatialKit.SetLayer(m_ClipRow.gameObject, 5);
            V5SpatialKit.SetLayer(m_SubRow.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
        }

        static string SubOf(RoughCutTrackDto st, string clipId)
        {
            var sub = st.subtitles.Find(x => x.clipId == clipId);
            return sub != null ? sub.text : "—";
        }

        void SaveTimelineFile(string proj, RoughCutTimelineDto tl)
        {
            if (tl == null || string.IsNullOrEmpty(proj)) return;
            try
            {
                string dir = V5SubjectVault.ProjectDirectory(proj);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "roughcut_timeline.json"), JsonUtility.ToJson(tl, true));
                var graph = V5HarnessKernel.Shared.CanvasFor(proj);
                var rough = graph.NodesOfKind(V5NodeKinds.RoughCut);
                if (rough.Count > 0)
                {
                    rough[0].resultRef = tl.timelineId;
                    rough[0].body = tl.rhythm + " · " + tl.durationSeconds.ToString("0.##") + "s · clips=" + ClipCountOf(tl);
                    graph.SaveToFile(Path.Combine(dir, "canvas_graph.json"));
                }
            }
            catch (Exception e) { Debug.LogWarning("[V5TL] save failed " + e.GetType().Name); }
        }

        static int ClipCountOf(RoughCutTimelineDto tl) => tl != null && tl.VideoTrack != null ? tl.VideoTrack.clips.Count : 0;

        static float Round3(float v) => Mathf.Round(v * 1000f) / 1000f;

        public static void Reflow(RoughCutTimelineDto tl)
        {
            if (tl == null) return;
            var vt = tl.VideoTrack;
            if (vt == null) return;
            float cursor = 0f;
            for (int i = 0; i < vt.clips.Count; i++)
            {
                var c = vt.clips[i];
                c.order = i;
                c.timelineStart = Round3(cursor);
                c.duration = Mathf.Max(0.1f, c.duration);
                cursor += c.duration;
            }
            tl.durationSeconds = Round3(cursor);
            var st = tl.SubtitleTrack;
            if (st != null)
            {
                for (int i = 0; i < vt.clips.Count; i++)
                {
                    var c = vt.clips[i];
                    var sub = st.subtitles.Find(s => s.clipId == c.clipId);
                    if (sub == null) continue;
                    sub.sourceShotId = c.sourceShotId;
                    sub.start = Round3(c.timelineStart + Mathf.Min(0.1f, c.duration * 0.1f));
                    sub.duration = Round3(Mathf.Max(0.2f, c.duration - Mathf.Min(0.2f, c.duration * 0.2f)));
                }
            }
            var at = tl.AudioTrack;
            if (at != null && tl.bpm > 1f)
            {
                at.beats.Clear();
                float interval = 60f / tl.bpm;
                int idx = 0;
                for (float t = 0f; t <= tl.durationSeconds + 1e-4f && idx < 512; t += interval, idx++)
                {
                    bool down = idx % 4 == 0;
                    at.beats.Add(new RoughCutBeatDto
                    {
                        beatId = "beat_" + idx.ToString("D3"), time = Round3(t), index = idx,
                        downbeat = down, strength = down ? 1f : 0.65f, spatialLaneZ = at.spatialDepthMeters
                    });
                }
            }
        }

        void LateUpdate()
        {
            if (!m_Built || !IsOpen || m_Root == null || !m_Root.gameObject.activeSelf) return;
            LayoutNow();
        }

        void LayoutNow()
        {
            var cam = Camera.main;
            if (cam == null || m_Card == null) return;
            Transform basis = Application.isMobilePlatform ? (V5SpatialKit.Head(cam) ?? cam.transform) : cam.transform;
            Vector3 pos = basis.position + basis.forward * 1.02f - basis.up * 0.075f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            m_Card.position = pos;
            m_Card.rotation = Quaternion.LookRotation(pos - basis.position, basis.up);
            m_Card.localScale = Vector3.one;
        }
    }
}
