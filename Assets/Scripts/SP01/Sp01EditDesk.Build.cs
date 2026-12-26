// 剪辑台三块界面的构建（partial）：主窗口（素材 / 监视器 / 时间轴）+ 右侧独立检查器 + 底部悬浮操作栏。
//
// 版式照 Vibe Lab 分享会的视频编辑界面参考图拆解后重做（借鉴布局与视觉逻辑，不复制其品牌与素材）：
//   · 中央优先呈现真实导演监视器；左侧管素材；右侧按选中对象显示参数；下方是绑定真实业务的时间轴；
//   · 底部一条悬浮胶囊集中高频操作；大面积留白、清楚层级、细腻圆角、真实缩略图、选中态不铺金。
//   · 中性浅色材质 + 暖米白品牌底，深石墨字，香槟金只给「播放」这一个主操作。
//
// 运行时（跟随相机 / 播放 / 抓帧 / 命令）在 Sp01EditDesk.cs。

using TMPro;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    public sealed partial class Sp01EditDesk
    {
        static readonly Color kSlot = new Color(0.16f, 0.17f, 0.19f, 1f);
        static readonly Color kLane = new Color(0.105f, 0.112f, 0.128f, 0.95f);

        /// <summary>空槽与轨道底色随主题走：亮色主题下不能用深色槽位。</summary>
        static Color SlotColor => SpatialUiKit.IsDark ? kSlot : new Color(0.86f, 0.87f, 0.88f, 1f);
        static Color LaneColor => SpatialUiKit.IsDark ? kLane : SpatialUiKit.Card;
        // 剪辑台主卡与检查器覆盖在 3D 片场高对比画面上方，按 SPEC §3.1 保留 0.935 保护可读性；底部悬浮栏则保持通透云晶玻璃。
        static Color DeskWindowColor => new Color(SpatialUiKit.Window.r, SpatialUiKit.Window.g, SpatialUiKit.Window.b, 0.935f);
        static Color HairlineColor => SpatialUiKit.IsDark
            ? new Color(1f, 1f, 1f, 0.14f)
            : new Color(0.18f, 0.20f, 0.24f, 0.14f);

        // 主窗口 / 检查器 / 底部操作栏（米，根节点本地坐标）。
        static readonly Vector3 kMain = new Vector3(-0.105f, 0.035f, 0f);
        static readonly Vector2 kMainSize = new Vector2(0.860f, 0.560f);
        static readonly Vector3 kInsp = new Vector3(0.545f, 0.035f, 0f);
        static readonly Vector2 kInspSize = new Vector2(0.320f, 0.560f);
        static readonly Vector3 kBar = new Vector3(-0.105f, -0.328f, 0f);
        static readonly Vector2 kBarSize = new Vector2(0.832f, 0.082f);

        const float kLaneX0 = -0.320f, kLaneW = 0.720f;
        static readonly float[] kRowY = { -0.128f, -0.160f, -0.192f, -0.224f, -0.256f };
        const float kFillX0 = -0.125f, kFillW = 0.340f, kFillY = 0.008f, kFillH = 0.006f;

        void Build()
        {
            m_Built = true;
            var go = new GameObject("Sp01EditDesk");
            m_Root = go.transform;
            // 设备端必须保持激活态建完整棵子树并补登记：SDK 只在父级 tracker 的 OnTransformChildrenChanged
            // 里登记新子物体，建在失活父级下的 ModelBlock 面板/垫片永远登记不上，设备上只剩原生文字条、
            // 按钮也收不到射线（2026-12-16 v95 模拟器实测「剪辑台错乱且点不动」）。
            var content = new GameObject("Content");
            content.transform.SetParent(m_Root, false);
            m_Content = content.transform;
            BuildMainWindow();
            BuildInspector();
            BuildToolbar();
            if (!Application.isMobilePlatform) SetLayer(m_Root, kUiLayer);
            if (Application.isMobilePlatform)
            {
                // Main + inspector bounds are centred at x≈0.075; shift the content group
                // left so the right inspector is not clipped by the SpatialCamera volume.
                m_Content.localPosition = new Vector3(-0.075f, 0.015f, 0f);
                m_Root.localScale = Vector3.one * 1.72f;
                Sp01DeviceRegister.Ensure(m_Root.gameObject);
            }
            m_Root.gameObject.SetActive(false);
        }

        void BuildMainWindow()
        {
            var w = Child(m_Content, "Main", kMain);
            Sp01RailGfx.Plate("Plate", w, kMainSize, DeskWindowColor, 0.004f, SpatialUiKit.CornerWindow);

            // 标题栏：返回 + 项目名 + 状态，右侧一枚收起。
            Sp01RailGfx.Chip(w, "Back", new Vector3(-0.395f, 0.245f, 0f), new Vector2(0.032f, 0.030f),
                             "<", "ACT_DESK_CLOSE", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Ghost, false, 10f);
            m_Title = Text(w, "Title", new Vector3(-0.225f, 0.246f, 0f), Sp01Session.Shot, 0.300f, 0.030f,
                           Sp01RailGfx.Role.Section, SpatialUiKit.TextPrimary, true);
            m_State = Text(w, "State", new Vector3(-0.225f, 0.208f, 0f), "已暂停", 0.300f, 0.026f,
                           Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary, true);

            // 左：素材库（页签 + 2×2 真实缩略图 + 一句提示）。
            var lib = Child(w, "Library", new Vector3(-0.290f, 0f, 0f));
            Text(lib, "Head", new Vector3(0f, 0.175f, 0f), "素材", 0.220f, 0.028f,
                 Sp01RailGfx.Role.Subtitle, SpatialUiKit.TextPrimary, true);
            string[] tabs = { "镜头", "场景", "资产", "序列" };
            for (int i = 0; i < tabs.Length; i++)
            {
                Sp01RailGfx.Chip(lib, "Tab" + i, new Vector3(-0.082f + i * 0.058f, 0.132f, 0f), new Vector2(0.054f, 0.028f),
                                 tabs[i], "ACT_DESK_TAB_" + i, Sp01RailGfx.Role.Caption,
                                 Sp01RailGfx.Emphasis.Secondary, i == m_Tab, 9f);
                m_TabChip[i] = lib.Find("Tab" + i);
            }
            m_TabBody[0] = Child(lib, "TabShots", Vector3.zero);
            for (int i = 0; i < 4; i++)
            {
                var q = Sp01RailGfx.Quad("Key" + i, m_TabBody[0], new Vector2(0.104f, 0.058f), SlotColor, -0.001f);
                q.localPosition = new Vector3(i % 2 == 0 ? -0.056f : 0.056f, i < 2 ? 0.060f : -0.002f, -0.001f);
                m_KeyQuad[i] = q;
                // 缩略图必须能点：点哪张就切到那台机位并跳到那一端。
                // 原先只是纯展示，剪辑台里没有任何换镜头的入口（2026-12-14 实测）。
                q.gameObject.AddComponent<Sp01Piece>().pieceId = "ACT_DESK_KEY_" + i;
                q.gameObject.AddComponent<BoxCollider>().size = new Vector3(1f, 1f, 0.02f);
            }
            m_TabBody[1] = Child(lib, "TabScene", Vector3.zero);
            m_SceneTxt = Text(m_TabBody[1], "SceneTxt", new Vector3(0f, 0.030f, 0f), SceneText(), 0.220f, 0.130f,
                              Sp01RailGfx.Role.Caption, SpatialUiKit.TextPrimary);
            m_TabBody[2] = Child(lib, "TabAsset", Vector3.zero);
            m_AssetTxt = Text(m_TabBody[2], "AssetTxt", new Vector3(0f, 0.030f, 0f), AssetText(), 0.220f, 0.130f,
                              Sp01RailGfx.Role.Caption, SpatialUiKit.TextPrimary);
            m_TabBody[3] = Child(lib, "TabSequence", Vector3.zero);
            // 顺序文本放最上面，十一枚键排五行：除了加段 / 出片 / 清空，还要能改排列、裁起点、换一条 Take
            // ——「只能删了重加」等于没有剪辑（2026-12-14 实测：此前只有 ＋A / ＋B / 删末段 / 裁末段 / 清空）。
            m_SeqTxt = Text(m_TabBody[3], "SeqTxt", new Vector3(0f, 0.100f, 0f), Sp01Sequence.Describe(), 0.220f, 0.030f,
                            Sp01RailGfx.Role.Caption, SpatialUiKit.TextPrimary);
            var chip = new Vector2(0.104f, 0.028f);
            var narrow = new Vector2(0.070f, 0.028f);
            Sp01RailGfx.Chip(m_TabBody[3], "AddA", new Vector3(-0.074f, 0.072f, -0.001f), narrow,
                             "＋A 机", "ACT_DESK_SEQ_ADD_A", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            Sp01RailGfx.Chip(m_TabBody[3], "AddB", new Vector3(0f, 0.072f, -0.001f), narrow,
                             "＋B 机", "ACT_DESK_SEQ_ADD_B", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            Sp01RailGfx.Chip(m_TabBody[3], "AddCam", new Vector3(0.074f, 0.072f, -0.001f), narrow,
                             "＋相机", "ACT_DESK_SEQ_ADD_CAM", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            Sp01RailGfx.Chip(m_TabBody[3], "SeqExport", new Vector3(-0.056f, 0.042f, -0.001f), chip,
                             "序列出片", "ACT_DESK_SEQ_EXPORT", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Primary);
            Sp01RailGfx.Chip(m_TabBody[3], "SeqClear", new Vector3(0.056f, 0.042f, -0.001f), chip,
                             "清空", "ACT_DESK_SEQ_CLEAR", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            Sp01RailGfx.Chip(m_TabBody[3], "SeqTrim", new Vector3(-0.056f, 0.012f, -0.001f), chip,
                             "裁末段 -2s", "ACT_DESK_SEQ_TRIM", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            Sp01RailGfx.Chip(m_TabBody[3], "SeqTrimHead", new Vector3(0.056f, 0.012f, -0.001f), chip,
                             "裁首段 +2s", "ACT_DESK_SEQ_TRIM_HEAD", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            Sp01RailGfx.Chip(m_TabBody[3], "SeqDel", new Vector3(-0.056f, -0.018f, -0.001f), chip,
                             "删末段", "ACT_DESK_SEQ_DEL", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            Sp01RailGfx.Chip(m_TabBody[3], "SeqUp", new Vector3(0.056f, -0.018f, -0.001f), chip,
                             "上移末段", "ACT_DESK_SEQ_UP", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            Sp01RailGfx.Chip(m_TabBody[3], "SeqDown", new Vector3(-0.056f, -0.048f, -0.001f), chip,
                             "下移首段", "ACT_DESK_SEQ_DOWN", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            Sp01RailGfx.Chip(m_TabBody[3], "SeqTake", new Vector3(0.056f, -0.048f, -0.001f), chip,
                             "换一条 Take", "ACT_DESK_SEQ_TAKE", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary);
            for (int k = 1; k < m_TabBody.Length; k++) m_TabBody[k].gameObject.SetActive(false);

            // 中：导演监视器（真实取景）+ 进度细线 + 时间码。
            m_Preview = Sp01RailGfx.Quad("Feed", w, new Vector2(kFillW, 0.191f), SlotColor, -0.001f);
            m_Preview.localPosition = new Vector3(0.045f, 0.115f, -0.001f);
            Sp01RailGfx.Quad("Track", w, new Vector2(kFillW, kFillH), LaneColor, 0f).localPosition = new Vector3(0.045f, kFillY, 0f);
            m_Fill = Sp01RailGfx.Quad("Fill", w, new Vector2(kFillW, kFillH), SpatialUiKit.Gold, -0.002f);
            m_Fill.localPosition = new Vector3(kFillX0, kFillY, -0.002f);
            m_Time = Text(w, "Time", new Vector3(0.045f, -0.018f, 0f), "0.0s / 3.0s", 0.340f, 0.026f,
                          Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);

            // 下：时间轴（刻度 + 五条真实业务轨道 + 播放头）。
            Text(w, "TlHead", new Vector3(-0.375f, -0.078f, 0f), "时间轴", 0.090f, 0.026f,
                 Sp01RailGfx.Role.Caption, SpatialUiKit.TextPrimary, true);
            float rulerY = Application.isMobilePlatform ? -0.074f : -0.100f;
            for (int i = 0; i < 5; i++)
                m_Ruler[i] = Text(w, "Ruler" + i, new Vector3(kLaneX0 + i * kLaneW / 4f, rulerY, 0f), "0.0s", 0.080f, 0.022f,
                                  Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
            string[] lanes = { "摄影机", "演员", "道具", "声音", "灯光" };
            int actors = 0, props = 0, lights = 0;
            var all = Sp01EntityRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].kind == Sp01EntityKind.Actor) actors++;
                else if (all[i].kind == Sp01EntityKind.Prop) props++;
            }
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude)) if (l != null && l.enabled) lights++;
            for (int i = 0; i < lanes.Length; i++)
            {
                // The desktop layout's fifth row is below the card's -0.28 m edge.
                // Keep all five device rows inside the window with a tighter pitch.
                float rowY = Application.isMobilePlatform ? -0.096f - i * 0.034f : kRowY[i];
                float rowH = Application.isMobilePlatform ? 0.024f : 0.026f;
                Text(w, "Lane" + i, new Vector3(-0.385f, rowY, 0f), lanes[i], 0.085f, rowH,
                     Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
                Sp01RailGfx.Quad("LaneBg" + i, w, new Vector2(kLaneW, rowH), LaneColor, 0f)
                    .localPosition = new Vector3(kLaneX0 + kLaneW * 0.5f, rowY, 0f);
                if (i == 3)
                {
                    Text(w, "NoAudio", new Vector3(kLaneX0 + kLaneW * 0.5f, rowY, 0f), "未接入音频", 0.300f, rowH,
                         Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
                    continue;
                }
                bool has = i == 0 || (i == 1 && actors > 0) || (i == 2 && props > 0) || (i == 4 && lights > 0);
                if (!has) continue;
                Sp01RailGfx.Quad("Clip" + i, w, new Vector2(kLaneW - 0.016f, 0.018f),
                                 i == 0 ? SpatialUiKit.Gold : SpatialUiKit.SelectedFill, -0.001f)
                    .localPosition = new Vector3(kLaneX0 + kLaneW * 0.5f, rowY, -0.001f);
            }
            m_Playhead = Sp01RailGfx.Quad("Playhead", w, new Vector2(0.004f, 0.165f), SpatialUiKit.Recording, -0.003f);
            m_Playhead.localPosition = new Vector3(kLaneX0, Application.isMobilePlatform ? -0.164f : -0.190f, -0.003f);
        }

        void BuildInspector()
        {
            var d = Child(m_Content, "Inspector", kInsp);
            Sp01RailGfx.Plate("Plate", d, kInspSize, DeskWindowColor, 0.004f, SpatialUiKit.CornerWindow);
            Text(d, "Head", new Vector3(-0.085f, 0.250f, 0f), "检查器", 0.120f, 0.028f,
                 Sp01RailGfx.Role.Subtitle, SpatialUiKit.TextPrimary, true);
            Sp01RailGfx.Chip(d, "Close", new Vector3(0.110f, 0.250f, 0f), new Vector2(0.068f, 0.030f),
                             "收起", "ACT_DESK_CLOSE", Sp01RailGfx.Role.Caption,
                             Sp01RailGfx.Emphasis.Secondary, false, 10f);
            m_ClipQuad = Sp01RailGfx.Quad("Clip", d, new Vector2(0.240f, 0.132f), SlotColor, -0.001f);
            m_ClipQuad.localPosition = new Vector3(0f, 0.155f, -0.001f);
            m_ClipName = Text(d, "ClipName", new Vector3(0f, 0.062f, 0f), Sp01Session.Shot, 0.276f, 0.032f,
                              Sp01RailGfx.Role.Body, SpatialUiKit.TextPrimary);
            m_Cam = Text(d, "Cam", new Vector3(0f, 0.026f, 0f), Sp01Session.Cam, 0.276f, 0.026f,
                         Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
            m_Fov = Row(d, 0, -0.035f, "视角", "ACT_DESK_FOV_DEC", "ACT_DESK_FOV_INC");
            m_Focal = Row(d, 1, -0.105f, "等效焦距 · 只读", null, null);
            m_Dur = Row(d, 2, -0.175f, "时长", "ACT_DESK_DUR_DEC", "ACT_DESK_DUR_INC");
            if (!Application.isMobilePlatform)
                Text(d, "Note", new Vector3(0f, -0.245f, 0f), "视角与时长可点 +/- 调节 · 光圈/ISO 见相机胶囊", 0.280f, 0.048f,
                     Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
            else
                Text(d, "Note", new Vector3(0f, -0.238f, 0f), "视角 / 时长可用 +/- 调节", 0.280f, 0.028f,
                     Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
        }

        void BuildToolbar()
        {
            var b = Child(m_Content, "Toolbar", kBar);
            Sp01RailGfx.Plate("Plate", b, kBarSize, SpatialUiKit.Window, 0.004f, kBarSize.y * 500f);
            // 「回放成片」原先只在 1:1 片场里有入口，剪辑台出完片在沙盘里没法就地回看。
            string[] ids = { "ACT_DESK_START", "ACT_DESK_PLAY", "ACT_DESK_END", "ACT_UNDO", "ACT_ONSITE", "ACT_FILM_REVIEW", "ACT_DESK_FRAME" };
            string[] labels = { "起点", "播放", "终点", "撤销", "片场", "回放成片", "裁幅出片" };
            float[] widths = { 0.088f, 0.094f, 0.088f, 0.088f, 0.088f, 0.118f, 0.130f };
            float gap = 0.014f;
            float totalW = gap * (ids.Length - 1);
            for (int i = 0; i < widths.Length; i++) totalW += widths[i];
            float cursor = -totalW * 0.5f;
            for (int i = 0; i < ids.Length; i++)
            {
                float cx = cursor + widths[i] * 0.5f;
                Sp01RailGfx.Chip(b, "Btn" + i, new Vector3(cx, 0f, 0f), new Vector2(widths[i], 0.060f),
                                 labels[i], ids[i], Sp01RailGfx.Role.Caption,
                                 i == 1 ? Sp01RailGfx.Emphasis.Primary : Sp01RailGfx.Emphasis.Secondary,
                                 false, 20f);
                cursor += widths[i] + gap;
            }
        }

        /// <summary>一行「标签 + 值」：可调行带 -/+ 按钮与细分割线；只读行弱化数值且不画假滑杆轨道，避免误导为可拖拽。</summary>
        TextMeshPro Row(Transform parent, int index, float y, string label, string decId, string incId)
        {
            bool editable = !string.IsNullOrEmpty(decId) && !string.IsNullOrEmpty(incId);
            Text(parent, "L" + index, new Vector3(editable ? -0.098f : -0.056f, y, 0f), label,
                 editable ? 0.084f : 0.168f, 0.028f,
                 Sp01RailGfx.Role.Caption, editable ? SpatialUiKit.TextSecondary : SpatialUiKit.MistSilver, true);
            var value = Text(parent, "V" + index, new Vector3(editable ? -0.018f : 0.090f, y, 0f), "—",
                             editable ? 0.078f : 0.096f, 0.028f,
                             editable ? Sp01RailGfx.Role.Body : Sp01RailGfx.Role.Subtitle,
                             editable ? SpatialUiKit.TextPrimary : SpatialUiKit.TextSecondary);
            Sp01RailGfx.Quad("Divider" + index, parent, new Vector2(0.268f, 0.0012f), HairlineColor, 0f)
                .localPosition = new Vector3(0f, y - 0.028f, 0f);
            if (!editable) return value;
            Sp01RailGfx.Chip(parent, "Dec" + index, new Vector3(0.062f, y, 0f), new Vector2(0.036f, 0.032f),
                             "-", decId, Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary, false, 10f);
            Sp01RailGfx.Chip(parent, "Inc" + index, new Vector3(0.106f, y, 0f), new Vector2(0.036f, 0.032f),
                             "+", incId, Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary, false, 10f);
            return value;
        }

        static string SceneText()
        {
            int actors = 0, props = 0;
            var all = Sp01EntityRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].kind == Sp01EntityKind.Actor) actors++;
                else if (all[i].kind == Sp01EntityKind.Prop) props++;
            }
            int lights = 0;
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude)) if (l != null && l.enabled) lights++;
            return "演员 " + actors + " · 道具 " + props + "\n灯光 " + lights + " 盏\n\n" +
                   (Sp01EntityRegistry.FindLeadActor() != null ? "主演在场" : "暂无主演");
        }

        static string AssetText()
        {
            int gen = 0;
            var all = Sp01AssetCatalog.All;
            for (int i = 0; i < all.Count; i++) if (all[i].sourceKind == "glb") gen++;
            return "目录 " + all.Count + " 条\n其中 AI 生成 " + gen + " 件\n\n素材库面板里可拖出";
        }

        static Transform Child(Transform parent, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            return go.transform;
        }

        static TextMeshPro Text(Transform parent, string name, Vector3 pos, string text, float w, float h,
                                Sp01RailGfx.Role role, Color color, bool left = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            Sp01RailGfx.Label(go.transform, text, w, h, role, color);
            var tmp = go.GetComponentInChildren<TextMeshPro>();
            if (left && tmp != null) tmp.alignment = TextAlignmentOptions.MidlineLeft;
            return tmp;
        }

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }
    }
}
