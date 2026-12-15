// 素材库面板：风格（大类）→ 二级类目 → 缩略图网格 → 详情卡。
//
// 布局按 12-05 施工令 C3 与用户拍板重排：左大类、上搜索、中类目 + 网格、右详情；
// 类目先有、素材靠共建——空类目也要显示出来，而不是藏着。
// 交互：点格子 = 选中（详情卡显示小图与参数）；拖格子 = 放置（预览件，松手落盘）；
//       详情卡「放入场景」= 显式放置；「上传 / 共建」= 共建入口（建设中）。
// 形态：世界空间 2D（官方口径里素材库属于「页面型内容」），只在工具条展开时出现。
// 构建细节见 Sp01AssetPanel.Build.cs，生成链路见 Sp01AssetPanel.Spawn.cs。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01AssetPanel : MonoBehaviour
    {
        [Tooltip("离眼睛的距离（米）。实测 1.0 m 时条目字只有 0.94°，拉到 0.9 m 并放大字号")]
        public float distance = 0.9f;
        [Tooltip("相对视线的下沉量（米）。负值＝上移：实测 0.02 时底边被展开的工具条盖住，详情卡按钮点不到")]
        public float drop = -0.08f;
        [Tooltip("相对视线的右移量（米）。面板加宽到 1.02 m 后居中即可")]
        public float right = 0f;

        Transform m_Root;
        Transform m_Content;
        bool m_Built;
        public bool Requested { get; set; }

        string m_Style = "写实";
        string m_Group = "";
        int m_Selected = -1;   // 统一目录序号，-1 = 未选
        bool m_GenMode;         // true = 正在显示「AI 生成」提示词
        int m_LastCount = -1;

        /// <summary>AI 生成预设：名称 / 风格 / 二级类目 / 提示词。设备端没有输入法，先用预设让用户点。</summary>
        static readonly string[][] k_GenPresets =
        {
            new[] { "飞剑",   "修仙", "玄幻武器", "一柄悬浮的青铜飞剑，剑身有云纹，低面数，单体道具" },
            new[] { "灵芝",   "修仙", "植被",     "一株发光的灵芝，蓝色荧光，低面数，单体道具" },
            new[] { "无人机", "科幻", "道具",     "一架小型四旋翼无人机，哑光白，低面数，单体道具" },
            new[] { "煤油灯", "写实", "道具",     "一盏老式煤油提灯，暖黄光，低面数，单体道具" },
            // SC02《夜班便利店》概念图拆出来的两件剧情道具（应急灯补「灯具」空类目，招财猫补道具量）。
            new[] { "应急灯", "写实", "灯具",     "一盏便携式应急灯，暖白光，塑料外壳带提手，低面数，单体道具" },
            new[] { "招财猫", "写实", "道具",     "一只陶瓷招财猫摆件，白色带金色铃铛，低面数，单体道具" },
        };

        /// <summary>自挂载：不改任何既有文件的 Awake。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (FindAnyObjectByType<Sp01AssetPanel>() != null) return;
            new GameObject("[Sp01AssetPanel]").AddComponent<Sp01AssetPanel>();
        }

        void Update()
        {
            if (!m_Built) Build();
            if (m_Root == null) return;
            // 出片/抓帧期间必须让路：否则每帧把自己设回可见，成片里会拍进素材库卡面。
            if (Sp01CaptureIsolation.Suppressed)
            {
                if (m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(false);
                return;
            }
            var rail = FindAnyObjectByType<Sp01ToolRail>();
            var desk = FindAnyObjectByType<Sp01EditDesk>();
            var site = FindAnyObjectByType<Sp01OnSite>();
            // 1:1 片场里不出现素材库：片场要突出人物、摄影机与监看。
            // 2026-12-13 实测：进 1:1 后面板仍占住上半屏，场景被完全挡住。
            bool show = Requested && !Sp01ToolRail.Recording && !Sp01Session.Replaying && !Sp01Projects.Home && rail != null && rail.Visible && !rail.Collapsed
                        && (desk == null || !desk.IsOpen) && (site == null || !site.Inside)
                        && Sp01Session.Layout != Sp01WorkspaceHost.Mode.Camera;   // 调机位时把上半屏让给监视器
            if (m_Root.gameObject.activeSelf != show) m_Root.gameObject.SetActive(show);
            if (!show) return;
            if (Sp01AssetCatalog.Count != m_LastCount) { m_LastCount = Sp01AssetCatalog.Count; Rebuild(); }
            Follow();
            RenderNextThumb();
        }

        void Follow()
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (Application.isEditor)
            {
                m_Root.SetPositionAndRotation(cam.ViewportToWorldPoint(new Vector3(.5f,.41f,1.15f)),cam.transform.rotation);
                m_Root.localScale = Vector3.one * .85f;
                return;
            }
            var eye = Sp01UiAnchor.Of(cam);
            Vector3 want = eye.position + eye.forward * distance
                         + Vector3.down * drop + eye.right * right;
            m_Root.position = Vector3.Lerp(m_Root.position, want, 0.45f);
            var dir = m_Root.position - eye.position;
            if (dir.sqrMagnitude < 0.0001f) return;
            m_Root.rotation = Quaternion.Slerp(m_Root.rotation,
                Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(-20f, 0f, 0f), 0.35f);
        }

        /// <summary>打开前把挡住面板的状态清掉；清不掉就返回原因——绝不出现「已打开」却看不见。
        /// 2026-12-14 实测：工具条收起时点「素材库」，回执写「已打开」，面板却因为 show 条件
        /// 要求工具条展开而不显示，用户以为按钮坏了。</summary>
        public string Unblock()
        {
            if (Sp01Projects.Home) return "还在首页，先进入一个作品";
            if (Sp01ToolRail.Recording) return "正在拍摄，先点「停止」";
            if (Sp01Session.Replaying) return "正在回看，先点叉回到沙盘";
            if (Sp01CaptureIsolation.Suppressed || Sp01ExportBridge.FilmBusy) return "成片导出或回放中，先退出";
            var site = FindAnyObjectByType<Sp01OnSite>();
            if (site != null && site.Inside) return "1:1 片场里不显示素材库，先回沙盘";
            var desk = FindAnyObjectByType<Sp01EditDesk>();
            if (desk != null && desk.IsOpen) return "剪辑台打开时不显示素材库，先收起剪辑台";
            var rail = FindAnyObjectByType<Sp01ToolRail>();
            if (rail != null) { rail.SetVisible(true); if (rail.Collapsed) rail.SetCollapsed(false); }
            return "";
        }

        /// <summary>命令入口：风格 / 类目 / 选中 / 放入场景 / 上传共建。</summary>
        public string Handle(string commandId)
        {
            if (string.IsNullOrEmpty(commandId)) return "素材库：空命令";
            if (commandId == "ACT_ASSET_PLACE") return PlaceSelected();
            if (commandId == "ACT_ASSET_UPLOAD") return "素材库：上传/共建入口建设中";
            if (commandId == "ACT_ASSET_AIGEN")
            {
                m_GenMode = !m_GenMode;
                m_Selected = -1;
                Rebuild();
                return m_GenMode ? "素材库：AI 生成（点一个提示词）" : "素材库：返回目录";
            }
            // 前缀 "ACT_AIGEN_" 是 10 个字符，序号从第 10 位起。
            if (commandId.StartsWith("ACT_AIGEN_")) return Generate(commandId.Substring(10));
            // 前缀 "ACT_ASSETSTYLE_" / "ACT_ASSETGROUP_" 都是 15 个字符，序号从第 15 位起。
            if (commandId.StartsWith("ACT_ASSETSTYLE_")) return PickStyle(commandId.Substring(15));
            if (commandId.StartsWith("ACT_ASSETGROUP_")) return PickGroup(commandId.Substring(15));
            if (commandId.StartsWith("ACT_ASSET_")) return PickAsset(commandId.Substring(10));
            return "素材库：未知命令";
        }

        /// <summary>按预设提示词生成一个模型，生成完自动进对应风格与类目。</summary>
        string Generate(string s)
        {
            int i;
            if (!int.TryParse(s, out i) || i < 0 || i >= k_GenPresets.Length) return "素材库：生成序号无效";
            var p = k_GenPresets[i];
            var ai = FindAnyObjectByType<Sp01AiBridge>();
            if (ai == null) return "素材库：AI 未挂载";
            ai.GenerateIntoLibrary(p[3], p[1], p[2], p[0]);
            return "素材库：正在生成「" + p[0] + "」（" + p[1] + "/" + p[2] + "），完成后自动进目录";
        }

        string PickStyle(string s)
        {
            int i;
            if (!int.TryParse(s, out i) || i < 0 || i >= Sp01AssetCatalog.Styles.Length) return "素材库：风格序号无效";
            m_Style = Sp01AssetCatalog.Styles[i];
            var g = Sp01AssetCatalog.GroupsOf(m_Style);
            m_Group = g.Length > 0 ? g[0] : "";
            m_Selected = -1;
            Rebuild();
            return "素材库：风格 " + m_Style + " / " + m_Group;
        }

        string PickGroup(string s)
        {
            int i;
            var g = Sp01AssetCatalog.GroupsOf(m_Style);
            if (!int.TryParse(s, out i) || i < 0 || i >= g.Length) return "素材库：类目序号无效";
            m_Group = g[i];
            m_Selected = -1;
            Rebuild();
            return "素材库：" + m_Style + " / " + m_Group;
        }

        string PickAsset(string s)
        {
            int i;
            var all = Sp01AssetCatalog.All;
            if (!int.TryParse(s, out i) || i < 0 || i >= all.Count) return "素材库：序号无效";
            m_Selected = i;
            Rebuild();
            return "素材库：已选 " + all[i].displayName + "（拖出或点「放入场景」）";
        }
    }
}
