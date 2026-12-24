// V5 语音导演：三源合一指令路由（真机麦克风 / 语音转写文本槽与快捷口令 / 本地零成本中文语义解析）。
// 所有指令统一走现有业务链（Sp01SpatialChannel 动作、V5 命令路由、Harness 撤销栈）执行并支持撤销；
// 每次执行写 [SP01IP] voice 日志，供模拟器取证；无麦/无权限时降级为离线文本指令模式并在 UI 上诚实标注。

using System.Collections.Generic;
using ShotField.Core;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5VoiceDirector : MonoBehaviour
    {
        const float kW = 0.54f;
        const float kH = 0.36f;
        static readonly string[] QuickText = { "开拍", "停", "切机位 B", "推近", "演员右移", "改近景", "撤销", "试语音输入", "关闭" };

        V5StudioShellBridge m_Shell;
        Transform m_Root, m_Card;
        TextMeshPro m_Status, m_Transcript, m_Result;
        readonly Transform[] m_Quick = new Transform[QuickText.Length];
        bool m_Built;
        ISpeechService m_Speech;
        string m_LastTranscript = "等待指令";
        string m_LastResult = "点下方口令试试";
        bool m_MicListening;

        public bool IsOpen { get; private set; }
        public string LastNote { get; private set; } = "语音导演：未打开";
        public Transform UiRoot => m_Card;
        public string ModeLabel { get; private set; } = "离线文本指令模式";
        public int LastExecutedIndex { get; private set; } = -1;

        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var rootGo = new GameObject("[V5VoiceDirector]");
            rootGo.transform.SetParent(transform, false);
            m_Root = rootGo.transform;
            m_Card = V5SpatialKit.CreateCard(m_Root, "Card", "", new Vector2(kW, kH),
                V5SpatialKit.CardDark, false, SpatialUiKit.CornerCard);
            V5SpatialKit.AddLabel(m_Card, "Title", "语音导演", kW - 0.10f, 0.046f, 36f,
                Color.white, TextAlignmentOptions.Left, -0.03f, 0.142f);
            m_Status = V5SpatialKit.AddLabel(m_Card, "Mode", "", kW - 0.09f, 0.030f, 21f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, 0f, 0.104f).GetComponentInChildren<TextMeshPro>(true);
            m_Transcript = V5SpatialKit.AddLabel(m_Card, "Transcript", "", kW - 0.09f, 0.034f, 22f,
                SpatialUiKit.TextPrimary, TextAlignmentOptions.Left, 0f, 0.064f).GetComponentInChildren<TextMeshPro>(true);
            m_Result = V5SpatialKit.AddLabel(m_Card, "Result", "", kW - 0.09f, 0.030f, 19f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, 0.026f).GetComponentInChildren<TextMeshPro>(true);

            for (int i = 0; i < QuickText.Length; i++)
            {
                int col = i % 3;
                int row = i / 3;
                float x = -0.165f + col * 0.165f;
                float y = -0.040f - row * 0.052f;
                bool close = i == QuickText.Length - 1;
                m_Quick[i] = V5SpatialKit.AddChip(m_Card, "Quick_" + i, new Vector3(x, y, 0f),
                    new Vector2(0.150f, 0.042f), QuickText[i], "ACT_V5_VOICE_Q" + i, i == 0 && !close);
            }
            V5SpatialKit.SetLayer(m_Root.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
            m_Root.gameObject.SetActive(false);
            m_Built = true;
            DetectSource();
        }

        /// <summary>探针：是否有可用麦克风。无麦/模拟器一律降级为离线文本指令模式（真机拾音 pending-真机）。</summary>
        void DetectSource()
        {
            bool hasMic = false;
            try { hasMic = Microphone.devices != null && Microphone.devices.Length > 0; }
            catch { hasMic = false; }
            if (Application.isMobilePlatform && !hasMic) hasMic = false;
            ModeLabel = hasMic
                ? "已检测到麦克风 · 语音识别待验证"
                : "离线文本指令模式 · 未检测到麦克风";
        }

        public void SetVisible(bool visible)
        {
            if (!m_Built || m_Root == null) return;
            bool want = IsOpen && visible;
            if (m_Root.gameObject.activeSelf != want) m_Root.gameObject.SetActive(want);
        }

        public string Toggle()
        {
            if (IsOpen) Close(); else Open();
            return LastNote;
        }

        public void Open()
        {
            if (!m_Built) return;
            DetectSource();
            if (m_Shell != null) m_Shell.NotifyOverlayOpened("voice");
            IsOpen = true;
            if (m_Root != null) m_Root.gameObject.SetActive(true);
            Refresh();
            LayoutNow();
            LastNote = ModeLabel;
        }

        public void Close()
        {
            IsOpen = false;
            if (m_Root != null) m_Root.gameObject.SetActive(false);
            LastNote = "已收起语音导演";
        }

        public string HandleCommand(string cmd)
        {
            if (!m_Built) return "语音导演暂不可用";
            if (cmd == "ACT_V5_VOICE") { Toggle(); return LastNote; }
            if (cmd == "ACT_V5_VOICE_CLOSE") { Close(); return LastNote; }
            if (!IsOpen) Open();
            if (!string.IsNullOrEmpty(cmd) && cmd.StartsWith("ACT_V5_VOICE_Q", System.StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(cmd.Substring("ACT_V5_VOICE_Q".Length), out idx) && idx >= 0 && idx < QuickText.Length)
                    return ExecuteTranscript(QuickText[idx]);
            }
            if (!string.IsNullOrEmpty(cmd) && cmd.StartsWith("ACT_V5_VOICE_TEXT:", System.StringComparison.Ordinal))
                return ExecuteTranscript(cmd.Substring("ACT_V5_VOICE_TEXT:".Length));
            LastNote = "请选择快捷口令";
            return LastNote;
        }

        /// <summary>三源合一入口：真机转写 / 模拟注入 / 离线文本槽，统一从这句话路由。</summary>
        public string ExecuteTranscript(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return SetResult("未收到指令，请重试");
            string t = text.Trim();
            m_LastTranscript = t;
            Debug.Log("[SP01IP] voice transcript=\"" + t + "\" mode=" + ModeLabel);
            if (t == "试语音输入")
            {
                StartMicAttempt();
                Refresh();
                return SetResult(m_MicListening ? "已请求试音，识别待验证" : "麦克风不可用，请点快捷口令");
            }
            if (t == "关闭") { Close(); return LastNote; }
            string r = RouteParsed(t);
            Debug.Log("[SP01IP] voice result=\"" + r + "\"");
            Refresh();
            return SetResult(r);
        }

        string SetResult(string r)
        {
            m_LastResult = r ?? "";
            LastNote = m_LastResult;
            if (m_Shell != null && m_Shell.Experience != null) m_Shell.Experience.ForceFeedback(m_LastResult);
            else
            {
                var ch = FindAnyObjectByType<Sp01SpatialChannel>();
                if (ch != null) ch.FeedbackText = m_LastResult;
                Debug.Log("[V5SHELL] " + m_LastResult);
            }
            Refresh();
            return m_LastResult;
        }

        void StartMicAttempt()
        {
            m_MicListening = false;
            try
            {
                bool hasMic = Microphone.devices != null && Microphone.devices.Length > 0;
                if (!hasMic) return;
                if (m_Speech == null) m_Speech = FindAnyObjectByType<PicoSpeechService>();
                if (m_Speech != null)
                {
                    m_Speech.StartListening(30);
                    m_MicListening = true;
                }
            }
            catch { m_MicListening = false; }
        }

        string RouteParsed(string raw)
        {
            string t = raw.ToLowerInvariant();
            var channel = FindAnyObjectByType<Sp01SpatialChannel>();
            if (Contains(t, "撤销", "撤回", "回退"))
            {
                string d = m_Shell != null ? m_Shell.UndoLastStep() : "撤销：未就绪";
                if (channel != null && (d.Contains("无可撤") || d.Contains("空")))
                {
                    channel.HandleActionTap("ACT_UNDO");
                    d = "撤销：已执行";
                }
                return d;
            }
            if (Contains(t, "@剧本", "改这镜", "改近景", "改镜头", "改稿", "这镜"))
                return VoiceRetake(raw);
            if (Contains(t, "停拍", "停止", "停下来", "结束拍摄") || t == "停")
            {
                if (channel == null) return "暂时无法停拍";
                channel.HandleActionTap("ACT_STOP");
                return "已发送停拍指令";
            }
            if (Contains(t, "开拍", "开始拍摄", "开始录制", "开始录", "开机"))
            {
                if (channel == null) return "暂时无法开拍";
                channel.HandleActionTap("ACT_START");
                return "已发送开拍指令";
            }
            if (Contains(t, "机位b", "机位 b", "切到b", "切换b", "切b", "b机位", "机位二", "机位乙"))
                return Route("ACT_V5_PRO_CAM_B");
            if (Contains(t, "机位a", "机位 a", "切到a", "切换a", "切a", "a机位", "机位一"))
                return Route("ACT_V5_PRO_CAM_A");
            if (Contains(t, "粗剪", "帮我剪", "自动剪"))
                return Route("ACT_V5_PH_AICUT");
            if (Contains(t, "查看剧组", "几个人", "剧组状态"))
            {
                V5ElasticCrewRoster.Shared.SyncActorsFromScene();
                return V5ElasticCrewRoster.Shared.DescribeRoster();
            }
            if (Contains(t, "换下个角色", "切换角色", "换个角色", "演下一个"))
                return V5ElasticCrewRoster.Shared.CycleNextFreeActor(V5ElasticCrewRoster.LocalDirectorId);
            if (Contains(t, "锁定表演", "锁定角色", "锁住这段"))
            {
                var local = V5ElasticCrewRoster.Shared.EnsureLocalMember();
                string targetId = !string.IsNullOrEmpty(local.boundActorId)
                    ? local.boundActorId
                    : (m_Shell != null && m_Shell.SelectedPiece != null ? m_Shell.SelectedPiece.pieceId : "");
                return string.IsNullOrEmpty(targetId)
                    ? "请先选中或认领一位演员"
                    : V5ElasticCrewRoster.Shared.MarkTakeRecorded(targetId, true, local.memberId);
            }
            if (Contains(t, "解锁表演", "解锁角色"))
            {
                var roster = V5ElasticCrewRoster.Shared;
                var local = roster.EnsureLocalMember();
                string targetId = !string.IsNullOrEmpty(local.boundActorId)
                    ? local.boundActorId
                    : (m_Shell != null && m_Shell.SelectedPiece != null ? m_Shell.SelectedPiece.pieceId : "");
                if (string.IsNullOrEmpty(targetId))
                {
                    var slots = roster.ActorSlots;
                    for (int i = 0; i < slots.Count; i++)
                        if (!string.IsNullOrEmpty(slots[i].lockedByMemberId)) { targetId = slots[i].actorId; break; }
                }
                return string.IsNullOrEmpty(targetId)
                    ? "请先选中一位演员"
                    : roster.UnlockActor(targetId);
            }
            if (Contains(t, "推近", "拉近", "推进", "特写", "近一点"))
            {
                if (channel == null) return "暂时无法推近";
                channel.HandleActionTap("ACT_NUDGE");
                return "已推近一格";
            }
            if (Contains(t, "拉远", "广角", "退一点", "退后"))
            {
                var dir = FindAnyObjectByType<Sp01TakeDirector>();
                if (dir == null) return "暂时无法拉远";
                return dir.Adjust("wide");
            }
            if (Contains(t, "角色乙", "配角", "第二个演员", "演员二"))
                return VoiceMoveSecond(raw, t);
            if (Contains(t, "向右", "右移", "往右", "右一点"))
                return VoiceMoveActor(1, 0, "向右");
            if (Contains(t, "向左", "左移", "往左", "左一点"))
                return VoiceMoveActor(-1, 0, "向左");
            if (Contains(t, "向前", "往前", "前移"))
                return VoiceMoveActor(0, 1, "向前");
            if (Contains(t, "向后", "往后", "后移", "后退"))
                return VoiceMoveActor(0, -1, "向后");
            if (Contains(t, "演员", "主角") && Contains(t, "右", "挪", "移动", "走"))
                return VoiceMoveActor(1, 0, "向右");
            return "没听懂，试试「开拍」或「演员右移」";
        }

        string Route(string cmd) => Sp01CommandMap.Route(cmd) ?? "未识别";

        static bool Contains(string text, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
                if (!string.IsNullOrEmpty(keys[i]) && text.Contains(keys[i])) return true;
            return false;
        }

        string VoiceRetake(string raw)
        {
            if (m_Shell == null || m_Shell.RetakeFlow == null) return "暂时无法调整镜头";
            string nodeId = m_Shell.Canvas != null ? m_Shell.Canvas.SelectedNodeId : "";
            if (string.IsNullOrEmpty(nodeId))
            {
                var graph = V5HarnessKernel.Shared.CanvasFor(m_Shell.ActiveProjectId());
                var shots = graph.NodesOfKind(V5NodeKinds.CameraShot);
                if (shots.Count > 0) nodeId = shots[0].id;
                else
                {
                    var all = graph.nodes;
                    if (all != null && all.Count > 0) nodeId = all[0].id;
                }
            }
            if (string.IsNullOrEmpty(nodeId)) return "先点「AI 设想片场」生成镜头";
            string r = m_Shell.RetakeFlow.OpenForNode(nodeId);
            if (m_Shell.RetakeFlow.Ticket != null) m_Shell.RetakeFlow.Ticket.instruction = raw;
            string preview = m_Shell.RetakeFlow.StartPreview();
            return r + " · " + preview;
        }

        Sp01WorldItem[] Actors()
        {
            var items = FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Exclude);
            var list = new List<Sp01WorldItem>();
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null) continue;
                string s = items[i].Source ?? "";
                if (s == "actor" || s == "extra" || s.Contains("actor")) list.Add(items[i]);
            }
            return list.ToArray();
        }

        string VoiceMoveActor(int dx, int dz, string dirLabel)
        {
            var arr = Actors();
            if (arr.Length == 0) return "请先添加演员";
            var target = arr[0];
            for (int i = 0; i < arr.Length; i++)
                if (arr[i].Source == "actor") { target = arr[i]; break; }
            return MoveItem(target, dx, dz, "主演", dirLabel);
        }

        string VoiceMoveSecond(string raw, string lower)
        {
            var arr = Actors();
            if (arr.Length < 2) return "请先添加第二位演员";
            Sp01WorldItem target = null;
            for (int i = 0; i < arr.Length; i++)
            {
                string nm = arr[i] != null ? arr[i].name : "";
                if (!string.IsNullOrEmpty(nm) && raw.Contains(nm.Substring(0, 1))) { target = arr[i]; break; }
            }
            if (target == null)
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i].Source == "extra") { target = arr[i]; break; }
            if (target == null) target = arr[arr.Length - 1];
            if (Contains(lower, "左")) return MoveItem(target, -1, 0, "角色乙", "向左");
            if (Contains(lower, "前")) return MoveItem(target, 0, 1, "角色乙", "向前");
            if (Contains(lower, "后")) return MoveItem(target, 0, -1, "角色乙", "向后");
            return MoveItem(target, 1, 0, "角色乙", "向右");
        }

        string MoveItem(Sp01WorldItem item, int dx, int dz, string who, string dirLabel)
        {
            if (item == null) return "未找到演员";
            var piece = item.GetComponent<Sp01Piece>();
            string id = piece != null ? piece.pieceId : "";
            if (string.IsNullOrEmpty(id)) return "无法移动，请重新选择演员";
            Vector3 before = Sp01EntityRegistry.ToBase(item.transform.position);
            float yaw = item.transform.eulerAngles.y - (Sp01EntityRegistry.Stage != null ? Sp01EntityRegistry.Stage.eulerAngles.y : 0f);
            Vector3 after = before + new Vector3(dx * 0.08f, 0f, dz * 0.08f);
            if (!Sp01EntityRegistry.ApplyBasePose(id, after, yaw))
                return "演员暂时无法移动";
            Sp01ProjectDocument.SaveFromScene();
            if (m_Shell != null)
                m_Shell.PushUndo(id, () => Sp01EntityRegistry.ApplyBasePose(id, before, yaw));
            return who + dirLabel + "移动 8 厘米（可撤销）";
        }

        void Refresh()
        {
            if (!m_Built) return;
            if (m_Status != null) m_Status.text = ModeLabel;
            if (m_Transcript != null) m_Transcript.text = "指令 · " + m_LastTranscript;
            if (m_Result != null) m_Result.text = V5SpatialKit.Shorten(m_LastResult, 34);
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
            Vector3 pos = basis.position + basis.forward * 1.02f - basis.up * 0.04f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            m_Card.position = pos;
            m_Card.rotation = Quaternion.LookRotation(pos - basis.position, basis.up);
            m_Card.localScale = Vector3.one;
        }
    }
}
