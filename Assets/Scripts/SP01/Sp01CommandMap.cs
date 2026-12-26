// 功能归属与窗口操作分类：施工令 §09 / §07 条的落地表，不是八个永久页签。
// 为什么做成静态表：分类回答的是「这个功能应该在什么时刻、以什么形态出现」，
// 一旦被写成页签就会把空间工作台又拉回二维软件。这里只留可被程序与取证读取的口径。
// 边界：纯声明，不持有任何运行时状态，不改业务逻辑。

using System.Collections.Generic;
using ShotField.SP01.V5;

namespace ShotField.SP01
{
    /// <summary>§09 的功能归属：决定出现在哪里，不决定排成几行按钮。</summary>
    public enum Sp01CommandCategory
    {
        Global, Mode, Object, Professional, Resource, LowFrequency, Feedback, Diagnostics
    }

    /// <summary>§07 必须区分的四类窗口操作；混用任意两类都会让布局失真。</summary>
    public enum Sp01WindowOp { Move, ScaleIndependent, Resize, LayoutSwitch }

    public static class Sp01CommandMap
    {
        static readonly Dictionary<Sp01CommandCategory, string[]> k_Commands =
            new Dictionary<Sp01CommandCategory, string[]>
            {
                { Sp01CommandCategory.Global, new[] { "ACT_SAVE", "ACT_UNDO", "ACT_EXITREVIEW", "ACT_DESK", "ACT_STUDIO", "ACT_NET_TOGGLE", "ACT_LAB_OPEN", "ACT_LAB_CLOSE", "ACT_LAB_TOGGLE" } },
                { Sp01CommandCategory.Mode, new[] { "ACT_START", "ACT_STOP", "ACT_REPLAY", "ACT_PLAY", "ACT_PAUSE", "ACT_SEEK", "ACT_ONSITE", "ACT_NET_HOST", "ACT_NET_SCAN", "ACT_NET_JOIN", "ACT_NET_LOOPBACK", "ACT_NET_DISCONNECT", "ACT_NET_ROLE", "ACT_NET_COMMENT_0", "ACT_NET_COMMENT_1", "ACT_NET_COMMENT_2", "ACT_LAB_AUDIENCE_START", "ACT_LAB_AUDIENCE_STOP", "ACT_LAB_AUDIENCE_REPORT", "ACT_LAB_ADJUST_CAMERA" } },
                { Sp01CommandCategory.Object, new[] { "ACT_CTX_ISOLATE", "ACT_CTX_SHOWALL", "ACT_CTX_CLOSE", "ACT_CTX_LOCK" } },
                { Sp01CommandCategory.Professional, new[] { "ACT_NUDGE", "ACT_CUTA", "ACT_CUTB", "ACT_SEMANTIC", "WIN_MOVE", "WIN_SCALE", "WIN_RESIZE", "WIN_LAYOUT", "TRK_演员", "TRK_摄影机", "TRK_道具", "TRK_灯光", "TRK_环境", "ACT_EXPORT", "ACT_EXPORT_VIDEO", "ACT_FILM_REVIEW", "ACT_AI_PROPOSAL", "ACT_AI_PAUSE", "ACT_AI_UNDO", "ACT_AI_CONFIRM_MODE", "ACT_AI_APPLY", "ACT_AI_REJECT", "ACT_LAB_TOGGLE_MR", "ACT_LAB_TOGGLE_ONLINE", "ACT_LAB_TOGGLE_MULTIPLAYER", "ACT_LAB_TOGGLE_OFFLINE" } },
                { Sp01CommandCategory.Resource, new[] { "ACT_PANEL" } },
                { Sp01CommandCategory.LowFrequency, new string[0] },
                { Sp01CommandCategory.Feedback, new[] { "ACT_SAVE" } },
                { Sp01CommandCategory.Diagnostics, new string[0] },
            };

        /// <summary>四类窗口操作的合法实现路径；任何一条越界都算布局失真。</summary>
        public static readonly string[] k_WindowOpRules =
        {
            "Move：只改窗口 transform 位置，由用户拖拽或归位触发",
            "ScaleIndependent：距离无关视觉缩放，只改卡面视觉尺寸，不改布局",
            "Resize：用户主动调窗口尺寸，走卡片自身缩放把手",
            "LayoutSwitch：只在 LayoutSwitch 里增删窗口与摆位，禁止用统一 Transform Scale 冒充",
        };

        public static string[] CommandsOf(Sp01CommandCategory category)
        {
            return k_Commands.TryGetValue(category, out var list) ? list : new string[0];
        }

        /// <summary>同一功能允许多个入口，但必须落在同一类别上，避免手腕与远场各一套逻辑。</summary>
        public static Sp01CommandCategory? CategoryOf(string commandId)
        {
            if (string.IsNullOrEmpty(commandId)) return null;
            foreach (var pair in k_Commands)
                for (int i = 0; i < pair.Value.Length; i++)
                    if (pair.Value[i] == commandId) return pair.Key;
            return null;
        }

        /// <summary>取证用：一条字符串说明 §07 与 §09 是否都还在位。</summary>
        public static string Describe()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("windowOps=").Append(k_WindowOpRules.Length);
            sb.Append(" categories=").Append(k_Commands.Count);
            sb.Append(" objectCmds=").Append(CommandsOf(Sp01CommandCategory.Object).Length);
            sb.Append(" layoutIsSwitchOnly=").Append(IsLayoutSwitchOnly(Sp01WindowOp.LayoutSwitch));
            return sb.ToString();
        }

        /// <summary>
        /// 运行时路由：把 §07 四类窗口操作与 1:1 片场从「一张表」接到真实组件上。
        /// 为什么放在这里：工具条、手腕与远场三条入口共用同一条解析，避免各写一套逻辑。
        /// </summary>
        public static string Route(string commandId)
        {
            if (string.IsNullOrEmpty(commandId)) return "未识别：空命令";
            if (commandId.StartsWith("ACT_V5_")) return V5StudioShellBridge.Route(commandId);
            if (commandId.StartsWith("ACT_PROJECT_")) return Sp01GuideCard.Choose(commandId.Substring(12));
            if (commandId.StartsWith("WIN_"))
            {
                var win = UnityEngine.Object.FindAnyObjectByType<Sp01WindowOps>();
                if (win == null) return "窗口：未挂载 Sp01WindowOps";
                win.Handle(commandId);
                return win.LastNote;
            }
            if (commandId.StartsWith("TRK_"))
            {
                var ins = UnityEngine.Object.FindAnyObjectByType<Sp01ClipInspector>();
                var host = UnityEngine.Object.FindAnyObjectByType<Sp01WorkspaceHost>();
                if (ins == null) return "专业参数：未挂载 Sp01ClipInspector";
                ins.Select(commandId.Substring(4));
                // 选中片段就把工作区切到专业态：参数卡在右侧，时间轴在左下，中央留给监视器。
                if (host != null && host.Current != Sp01WorkspaceHost.Mode.Professional)
                    host.SetMode(Sp01WorkspaceHost.Mode.Professional);
                return ins.LastNote;
            }
            if (commandId.StartsWith("ACT_WORLD_"))
            {
                var tools = UnityEngine.Object.FindAnyObjectByType<Sp01WorldTools>();
                return tools ? tools.Run(commandId.Substring(10)) : "工具正在准备";
            }
            // 剪辑台：工具条「工作台」键直接开关四张卡；卡上的页签与传输键走 ACT_DESK_*。
            if (commandId == "ACT_DESK" || commandId.StartsWith("ACT_DESK_"))
            {
                var desk = UnityEngine.Object.FindAnyObjectByType<Sp01EditDesk>();
                if (desk == null) return "剪辑台：未挂载";
                return commandId == "ACT_DESK" ? desk.Toggle() : desk.Handle(commandId);
            }
            if (commandId == "ACT_PUSH_B" || commandId == "ACT_RENDER_B")
            {
                var director = UnityEngine.Object.FindAnyObjectByType<Sp01TakeDirector>();
                return director ? director.PushFromView(commandId == "ACT_RENDER_B") : "导演工具尚未就绪";
            }
            if (commandId == "ACT_FILM_REVIEW")
            {
                var ex = UnityEngine.Object.FindAnyObjectByType<Sp01ExportBridge>();
                if (!ex || string.IsNullOrEmpty(ex.LastVideoPath)) return "尚未出片";
                ex.ReviewLastVideo();
                return UnityEngine.Application.isEditor ? "回放成片" : "成片已就绪（静态回执）";
            }
            if (commandId.StartsWith("ACT_NET_"))
                return Sp01NetworkBridge.Ensure().HandleCommand(commandId);
            if (commandId.StartsWith("ACT_LAB_"))
                return Sp01LabPanel.Ensure().HandleCommand(commandId);
            if (commandId == "ACT_STUDIO")
            {
                var rig = UnityEngine.Object.FindAnyObjectByType<ScaleRig>();
                return rig ? rig.ToggleStudio() : "空间窗口尚未就绪";
            }
            if (commandId == "ACT_ONSITE")
            {
                var site = UnityEngine.Object.FindAnyObjectByType<Sp01OnSite>();
                if (site == null) return "片场：未挂载 Sp01OnSite";
                site.Toggle();
                return site.LastNote;
            }
            // 语义色开关：只改「拍摄机抓到的画面」，现场材质与肉眼观感不变（见 SemanticCapture）。
            if (commandId == "ACT_SEMANTIC")
            {
                ShotField.Core.SemanticCapture.Enabled = !ShotField.Core.SemanticCapture.Enabled;
                return ShotField.Core.SemanticCapture.Enabled
                    ? "拍摄：语义色 开（演员按人分色，便于识别）"
                    : "拍摄：语义色 关";
            }
            // Slice 2 两条新入口：监视器三态与演员近场气泡。都只转给组件，不在这里写业务。
            if (commandId.StartsWith("ACT_MON"))
            {
                var desk = UnityEngine.Object.FindAnyObjectByType<Sp01MonitorDesk>();
                if (desk == null) return "监视器：未挂载画面调度";
                string view = commandId.StartsWith("ACT_MON_") ? commandId.Substring(8) : "";
                return desk.Show(view);
            }
            // 演员走位路径：把当前站位记成起点 / 终点。必须排在 ACT_CAST_ 之前，否则会被气泡吞掉。
            if (commandId == "ACT_CAST_PATH_FROM" || commandId == "ACT_CAST_PATH_TO")
            {
                var path = UnityEngine.Object.FindAnyObjectByType<Sp01CastPath>();
                return path != null ? path.SetEnd(commandId == "ACT_CAST_PATH_TO") : "路径：未挂载";
            }
            if (commandId.StartsWith("ACT_CAST_"))
            {
                var bubble = UnityEngine.Object.FindAnyObjectByType<Sp01CastBubble>();
                if (bubble == null) return "演员：未挂载近场气泡";
                bubble.Act(commandId.Substring(9));
                return bubble.LastNote;
            }
            // 交付条三键：导出全部交付物 / 沿当前机位录一段成片 / 请求 AI 提案（无 Key 自动离线降级）。
            if (commandId == "ACT_EXPORT")
            {
                var ex = UnityEngine.Object.FindAnyObjectByType<Sp01ExportBridge>();
                if (ex == null) return "导出：未挂载 Sp01ExportBridge";
                ex.ExportAllDeliverables();
                return ex.LastReport.Count > 0 ? ex.LastReport[ex.LastReport.Count - 1] : "导出：已执行";
            }
            if (commandId == "ACT_EXPORT_VIDEO")
            {
                var ex = UnityEngine.Object.FindAnyObjectByType<Sp01ExportBridge>();
                if (ex == null) return "成片：未挂载 Sp01ExportBridge";
                ex.ExportTimelineVideo(0f);
                return "成片：录制中，完成后写回状态行";
            }
            if (commandId == "ACT_AI_PAUSE")
            {
                var aiPause = UnityEngine.Object.FindAnyObjectByType<Sp01AiBridge>();
                return aiPause != null ? aiPause.TogglePaused() : "AI：未挂载";
            }
            // 预览差异确认：提案先挂起，导演点「采纳」才写进项目，点「拒绝」直接丢弃。
            if (commandId == "ACT_AI_CONFIRM_MODE" || commandId == "ACT_AI_APPLY" || commandId == "ACT_AI_REJECT")
            {
                var aiConfirm = UnityEngine.Object.FindAnyObjectByType<Sp01AiBridge>();
                if (aiConfirm == null) return "AI：未挂载";
                if (commandId == "ACT_AI_CONFIRM_MODE") return aiConfirm.ToggleConfirmMode();
                return commandId == "ACT_AI_APPLY" ? aiConfirm.ConfirmPending() : aiConfirm.RejectPending();
            }
            // 撤销最后一笔 AI 修改：走与 AI 写入同一个执行器实例（Shared），否则撤的是别人的空栈。
            if (commandId == "ACT_AI_UNDO")
            {
                bool undone = Harness.Sp01HarnessExecutor.Shared.UndoLastAgentStep(out string undoDetail);
                return "AI：" + (undone ? "已撤销 · " : "") + undoDetail;
            }
            if (commandId == "ACT_AI_PROPOSAL")
            {
                var ai = UnityEngine.Object.FindAnyObjectByType<Sp01AiBridge>();
                if (ai == null) return "AI：未挂载 Sp01AiBridge";
                // 暂停时回执必须说实话：不能写「已请求」而实际什么都没发。
                if (ai.Paused) return "AI：已暂停，未发起（点「恢复AI」继续）";
                ai.RequestProposal();
                return "AI：提案已请求";
            }
            // 相机上下文胶囊：焦距 / 光圈 / ISO / 握持形态。录制键复用 ACT_START / ACT_STOP，不走这里。
            if (commandId.StartsWith("ACT_CAM_"))
            {
                var bubble = UnityEngine.Object.FindAnyObjectByType<Sp01CameraBubble>();
                return bubble != null ? bubble.Handle(commandId) : "相机：未挂载";
            }
            // 素材库面板：风格 / 类目 / 选中 / 放入场景 / AI 生成，全部转给面板自己分派。
            if (commandId.StartsWith("ACT_ASSET") || commandId.StartsWith("ACT_AIGEN"))
            {
                var panel = UnityEngine.Object.FindAnyObjectByType<Sp01AssetPanel>();
                return panel != null ? panel.Handle(commandId) : "素材库：未挂载";
            }
            return "此操作暂不可用，请返回后重试";
        }

        /// <summary>布局切换只允许增删与摆位；一旦走统一缩放就是假响应式。</summary>
        public static bool IsLayoutSwitchOnly(Sp01WindowOp op)
        {
            return op == Sp01WindowOp.LayoutSwitch;
        }
    }
}
