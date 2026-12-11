// 功能归属与窗口操作分类：施工令 §09 / §07 条的落地表，不是八个永久页签。
// 为什么做成静态表：分类回答的是「这个功能应该在什么时刻、以什么形态出现」，
// 一旦被写成页签就会把空间工作台又拉回二维软件。这里只留可被程序与取证读取的口径。
// 边界：纯声明，不持有任何运行时状态，不改业务逻辑。

using System.Collections.Generic;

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
                { Sp01CommandCategory.Global, new[] { "ACT_SAVE", "ACT_UNDO", "ACT_EXITREVIEW" } },
                { Sp01CommandCategory.Mode, new[] { "ACT_START", "ACT_STOP", "ACT_REPLAY", "ACT_PLAY", "ACT_PAUSE", "ACT_SEEK", "ACT_ONSITE" } },
                { Sp01CommandCategory.Object, new[] { "ACT_CTX_ISOLATE", "ACT_CTX_SHOWALL", "ACT_CTX_CLOSE" } },
                { Sp01CommandCategory.Professional, new[] { "ACT_NUDGE", "ACT_CUTA", "ACT_CUTB", "WIN_MOVE", "WIN_SCALE", "WIN_RESIZE", "WIN_LAYOUT", "TRK_演员", "TRK_摄影机", "TRK_道具", "TRK_灯光", "TRK_环境" } },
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
            if (commandId.StartsWith("WIN_"))
            {
                var win = UnityEngine.Object.FindAnyObjectByType<Sp01WindowOps>();
                if (win == null) return "窗口：未挂载 Sp01WindowOps";
                win.Handle(commandId);
                return win.LastNote + "｜§09/" + CategoryOf(commandId);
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
                return ins.LastNote + "｜§09/" + CategoryOf(commandId);
            }
            if (commandId == "ACT_ONSITE")
            {
                var site = UnityEngine.Object.FindAnyObjectByType<Sp01OnSite>();
                if (site == null) return "片场：未挂载 Sp01OnSite";
                site.Toggle();
                return site.LastNote + "｜§09/" + CategoryOf(commandId);
            }
            // Slice 2 两条新入口：监视器三态与演员近场气泡。都只转给组件，不在这里写业务。
            if (commandId.StartsWith("ACT_MON"))
            {
                var desk = UnityEngine.Object.FindAnyObjectByType<Sp01MonitorDesk>();
                if (desk == null) return "监视器：未挂载画面调度";
                string view = commandId.StartsWith("ACT_MON_") ? commandId.Substring(8) : "";
                return desk.Show(view) + "｜§07/Feedback";
            }
            if (commandId.StartsWith("ACT_CAST_"))
            {
                var bubble = UnityEngine.Object.FindAnyObjectByType<Sp01CastBubble>();
                if (bubble == null) return "演员：未挂载近场气泡";
                bubble.Act(commandId.Substring(9));
                return bubble.LastNote + "｜§07/Object";
            }
            var cat = CategoryOf(commandId);
            return cat.HasValue ? "已登记未接处理：" + commandId + "｜§09/" + cat.Value : "未识别：" + commandId;
        }

        /// <summary>布局切换只允许增删与摆位；一旦走统一缩放就是假响应式。</summary>
        public static bool IsLayoutSwitchOnly(Sp01WindowOp op)
        {
            return op == Sp01WindowOp.LayoutSwitch;
        }
    }
}
