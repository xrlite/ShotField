// 素材库面板的构建：风格列、搜索占位、二级类目行、缩略图网格、详情卡。
// 每次切风格 / 类目 / 选中都整块重建内容——面板很小，重建比维护增量简单，也不会串号。
//
// 版式按概念图改成三块玻璃板（风格 / 目录主体 / 详情），板间留缝、场景从缝里透出来；
// 整块面板上移，底边不再被展开的工具条压住（2026-12-12 实测「放入场景」被工具条盖住）。
// 颜色与字号全部取 SpatialUiKit 令牌：底板是深石墨云晶玻璃，文字是暖米白，
// 金色只给「放入场景」这一个主操作，选中态用 SelectedFill + 金字，不铺金。

using System.Collections.Generic;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    public sealed partial class Sp01AssetPanel
    {
        const float kPanelH = 0.42f;
        // 三块板：风格列 / 目录主体 / 详情卡。
        static readonly Vector3 kPlateA = new Vector3(-0.455f, 0f, 0f);
        static readonly Vector2 kSizeA = new Vector2(0.110f, kPanelH);
        static readonly Vector3 kPlateB = new Vector3(-0.075f, 0f, 0f);
        static readonly Vector2 kSizeB = new Vector2(0.630f, kPanelH);
        static readonly Vector3 kPlateC = new Vector3(0.385f, 0f, 0f);
        static readonly Vector2 kSizeC = new Vector2(0.250f, kPanelH);

        const float kStyleX = -0.455f, kStyleW = 0.094f, kStyleH = 0.056f, kStyleGap = 0.008f;
        const float kSearchX = -0.175f, kSearchY = 0.185f, kSearchW = 0.400f, kSearchH = 0.042f;
        const float kAiX = 0.135f, kAiW = 0.190f;
        const float kGroupY = 0.128f, kGroupH = 0.040f, kGroupW = 0.083f, kGroupGap = 0.005f;
        const float kGridX0 = -0.380f, kGridY0 = 0.055f, kCellW = 0.118f, kCellH = 0.096f, kCellGap = 0.006f;
        const int kCols = 5, kRows = 3;
        const float kDetailX = 0.385f;

        static readonly Color kSlot = new Color(0.16f, 0.17f, 0.19f, 1f);

        static readonly Dictionary<string, Texture> s_Thumbs = new Dictionary<string, Texture>();
        static readonly HashSet<string> s_Loading = new HashSet<string>();
        readonly List<Transform> m_PendingT = new List<Transform>();
        readonly List<string> m_PendingId = new List<string>();
        readonly List<Transform> m_WaitT = new List<Transform>();
        readonly List<string> m_WaitId = new List<string>();

        void Build()
        {
            m_Built = true;
            var go = new GameObject("Sp01AssetPanel");
            m_Root = go.transform;
            Plate(m_Root, "PlateStyle", kPlateA, kSizeA);
            Plate(m_Root, "PlateGrid", kPlateB, kSizeB);
            Plate(m_Root, "PlateDetail", kPlateC, kSizeC);
            var g = Sp01AssetCatalog.GroupsOf(m_Style);
            if (string.IsNullOrEmpty(m_Group) && g.Length > 0) m_Group = g[0];
            Rebuild();
        }

        static void Plate(Transform parent, string name, Vector3 pos, Vector2 size)
        {
            var t = Sp01RailGfx.Plate(name, parent, size, SpatialUiKit.Window, 0.004f, SpatialUiKit.CornerWindow);
            t.localPosition = new Vector3(pos.x, pos.y, 0.004f);
        }

        void Rebuild()
        {
            if (m_Content != null) Destroy(m_Content.gameObject);
            m_PendingT.Clear();
            m_PendingId.Clear();
            m_WaitT.Clear();
            m_WaitId.Clear();
            var go = new GameObject("Content");
            go.transform.SetParent(m_Root, false);
            m_Content = go.transform;
            BuildStyles(m_Content);
            BuildSearch(m_Content);
            BuildGroups(m_Content);
            BuildGrid(m_Content);
            BuildDetail(m_Content);
        }

        void BuildStyles(Transform parent)
        {
            var styles = Sp01AssetCatalog.Styles;
            float y = (styles.Length - 1) * (kStyleH + kStyleGap) * 0.5f;
            for (int i = 0; i < styles.Length; i++)
                Sp01RailGfx.Chip(parent, "Style_" + i, new Vector3(kStyleX, y - i * (kStyleH + kStyleGap), 0f),
                                 new Vector2(kStyleW, kStyleH), styles[i], "ACT_ASSETSTYLE_" + i,
                                 Sp01RailGfx.Role.Subtitle, Sp01RailGfx.Emphasis.Secondary, styles[i] == m_Style);
        }

        void BuildSearch(Transform parent)
        {
            // 搜索：布局先到位。设备端要系统输入法，桌面端无键盘输入通道，故先标建设中、不挂热区。
            var go = new GameObject("Search");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(kSearchX, kSearchY, 0f);
            Sp01RailGfx.Plate("Face", go.transform, new Vector2(kSearchW, kSearchH), SpatialUiKit.Card, 0f, SpatialUiKit.CornerControl);
            Sp01RailGfx.Label(go.transform, "搜索素材（建设中）", kSearchW - 0.02f, kSearchH, Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
            // AI 生成入口：设备端没有输入法，先给预设提示词让用户点。
            Sp01RailGfx.Chip(parent, "AiGen", new Vector3(kAiX, kSearchY, 0f), new Vector2(kAiW, kSearchH),
                             m_GenMode ? "返回目录" : "AI 生成", "ACT_ASSET_AIGEN",
                             Sp01RailGfx.Role.Subtitle, Sp01RailGfx.Emphasis.Secondary, m_GenMode);
        }

        /// <summary>AI 生成：预设提示词卡片，点一下就生成，完成后自动进对应风格与类目。</summary>
        void BuildGenerate(Transform parent)
        {
            for (int i = 0; i < k_GenPresets.Length; i++)
            {
                var p = k_GenPresets[i];
                int c = i % 2, r = i / 2;
                Sp01RailGfx.Chip(parent, "Gen_" + i,
                                 new Vector3(kGridX0 + 0.155f + c * 0.310f, 0.035f - r * 0.080f, 0f),
                                 new Vector2(0.300f, 0.070f), p[0] + " · " + p[1] + "/" + p[2], "ACT_AIGEN_" + i,
                                 Sp01RailGfx.Role.Subtitle);
            }
            var h = new GameObject("GenHint");
            h.transform.SetParent(parent, false);
            h.transform.localPosition = new Vector3(kGridX0 + 0.310f, -0.185f, 0f);
            Sp01RailGfx.Label(h.transform, "生成需要几十秒；完成后自动出现在对应风格与类目里", 0.58f, 0.030f,
                              Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
        }

        void BuildGroups(Transform parent)
        {
            var groups = Sp01AssetCatalog.GroupsOf(m_Style);
            float x = kGridX0 + kGroupW * 0.5f;
            for (int i = 0; i < groups.Length; i++)
            {
                Sp01RailGfx.Chip(parent, "Group_" + i, new Vector3(x, kGroupY, 0f), new Vector2(kGroupW, kGroupH),
                                 groups[i], "ACT_ASSETGROUP_" + i, Sp01RailGfx.Role.Caption,
                                 Sp01RailGfx.Emphasis.Secondary, groups[i] == m_Group);
                x += kGroupW + kGroupGap;
            }
        }

        void BuildGrid(Transform parent)
        {
            if (m_GenMode) { BuildGenerate(parent); return; }
            var list = Sp01AssetCatalog.Filter(m_Style, m_Group);
            int n = Mathf.Min(list.Count, kCols * kRows);
            for (int i = 0; i < n; i++)
            {
                var e = list[i];
                int idx = Sp01AssetCatalog.IndexOf(e);
                int c = i % kCols, r = i / kCols;
                var go = new GameObject("Cell_" + idx);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3(kGridX0 + kCellW * 0.5f + c * (kCellW + kCellGap),
                                                        kGridY0 - r * (kCellH + kCellGap), 0f);
                Sp01RailGfx.Plate("Face", go.transform, new Vector2(kCellW, kCellH),
                                  idx == m_Selected ? SpatialUiKit.SelectedFill : SpatialUiKit.Card, 0f, SpatialUiKit.CornerCard);
                var thumb = Sp01RailGfx.Quad("Thumb", go.transform, new Vector2(0.078f, 0.078f), Color.white, -0.001f);
                thumb.localPosition = new Vector3(0f, 0.014f, -0.001f);
                WantThumb(thumb, e.id);
                var holder = new GameObject("Txt");
                holder.transform.SetParent(go.transform, false);
                holder.transform.localPosition = new Vector3(0f, -0.034f, 0f);
                Sp01RailGfx.Label(holder.transform, Short(e.displayName), kCellW, 0.026f, Sp01RailGfx.Role.Caption,
                                  idx == m_Selected ? SpatialUiKit.SelectedAccent : SpatialUiKit.TextPrimary);
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(kCellW, kCellH, 0.012f);
                go.AddComponent<Sp01Piece>().pieceId = "ACT_ASSET_" + idx;
            }

            if (list.Count == 0)
            {
                var h = new GameObject("Empty");
                h.transform.SetParent(parent, false);
                h.transform.localPosition = new Vector3(kGridX0 + 0.310f, kGridY0 - 0.080f, 0f);
                Sp01RailGfx.Label(h.transform, "该类目暂无素材\n点右侧「上传 / 共建」补充", 0.58f, 0.090f,
                                  Sp01RailGfx.Role.Subtitle, SpatialUiKit.TextSecondary);
            }
            else if (list.Count > n)
            {
                var h = new GameObject("More");
                h.transform.SetParent(parent, false);
                h.transform.localPosition = new Vector3(kGridX0 + 0.310f, kGridY0 - kRows * (kCellH + kCellGap) + 0.012f, 0f);
                Sp01RailGfx.Label(h.transform, "仅显示前 " + n + " 条 / 共 " + list.Count + " 条", 0.58f, 0.026f,
                                  Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
            }
        }

        void BuildDetail(Transform parent)
        {
            var go = new GameObject("Detail");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(kDetailX, 0f, 0f);

            var all = Sp01AssetCatalog.All;
            if (m_Selected < 0 || m_Selected >= all.Count)
            {
                Text(go.transform, "Hint", new Vector3(0f, 0.02f, 0f), "点选素材\n查看详情", kSizeC.x, 0.10f,
                     Sp01RailGfx.Role.Subtitle, SpatialUiKit.TextSecondary);
                return;
            }
            var e = all[m_Selected];
            var thumb = Sp01RailGfx.Quad("Thumb", go.transform, new Vector2(0.19f, 0.19f), Color.white, -0.001f);
            thumb.localPosition = new Vector3(0f, 0.095f, -0.001f);
            WantThumb(thumb, e.id);
            Text(go.transform, "Name", new Vector3(0f, -0.030f, 0f), e.displayName, kSizeC.x, 0.036f,
                 Sp01RailGfx.Role.Section, SpatialUiKit.TextPrimary);
            Text(go.transform, "Info", new Vector3(0f, -0.072f, 0f), e.style + " / " + e.group + "\n" + e.note,
                 kSizeC.x, 0.050f, Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
            // 全面板唯一的金色主操作：把选中的素材放进场景。
            Sp01RailGfx.Chip(go.transform, "Place", new Vector3(0f, -0.125f, 0f), new Vector2(0.20f, 0.042f),
                             "放入场景", "ACT_ASSET_PLACE", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Primary);
            Sp01RailGfx.Chip(go.transform, "Upload", new Vector3(0f, -0.175f, 0f), new Vector2(0.20f, 0.036f),
                             "上传 / 共建", "ACT_ASSET_UPLOAD", Sp01RailGfx.Role.Caption);
        }

        static void Text(Transform parent, string name, Vector3 pos, string text, float w, float h,
                         Sp01RailGfx.Role role, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            Sp01RailGfx.Label(go.transform, text, w, h, role, color);
        }

        void WantThumb(Transform quad, string id)
        {
            if (s_Thumbs.TryGetValue(id, out var tex)) { ApplyThumb(quad, tex); return; }
            SetThumbColor(quad, kSlot);   // 没渲染出来之前是深色空槽，不是刺眼的白块
            if (s_Loading.Contains(id)) { m_WaitT.Add(quad); m_WaitId.Add(id); return; }
            m_PendingT.Add(quad); m_PendingId.Add(id);
        }

        /// <summary>每帧只处理一张，避免一次性渲染整屏缩略图造成卡顿；GLB 一次只导一张。</summary>
        void RenderNextThumb()
        {
            if (m_PendingT.Count == 0) return;
            var t = m_PendingT[0];
            string id = m_PendingId[0];
            var e = Sp01AssetCatalog.Find(id);
            bool glb = e != null && e.sourceKind == "glb";
            if (glb && s_Loading.Count > 0) return;   // 等在导的那张出完再排下一张
            m_PendingT.RemoveAt(0);
            m_PendingId.RemoveAt(0);
            if (t == null) return;
            if (s_Thumbs.TryGetValue(id, out var tex)) { ApplyThumb(t, tex); return; }
            if (glb) { StartGlbThumb(id, e.sourceKey, t); return; }
            tex = Sp01ThumbRenderer.Render(id);
            if (tex == null) return;
            s_Thumbs[id] = tex;
            ApplyThumb(t, tex);
        }

        /// <summary>GLB 缩略图：真导入一次再渲染（异步），期间同一 id 的格子排队等它。</summary>
        void StartGlbThumb(string id, string path, Transform first)
        {
            s_Loading.Add(id);
            m_WaitT.Add(first);
            m_WaitId.Add(id);
            Sp01ThumbRenderer.RenderGlb(path, tex =>
            {
                s_Loading.Remove(id);
                if (tex != null) s_Thumbs[id] = tex;
                for (int i = m_WaitT.Count - 1; i >= 0; i--)
                {
                    if (m_WaitId[i] != id) continue;
                    var q = m_WaitT[i];
                    m_WaitT.RemoveAt(i);
                    m_WaitId.RemoveAt(i);
                    if (q != null && tex != null) ApplyThumb(q, tex);
                }
            });
        }

        static void SetThumbColor(Transform t, Color c)
        {
            var mr = t != null ? t.GetComponent<MeshRenderer>() : null;
            var m = mr != null ? mr.sharedMaterial : null;
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        static void ApplyThumb(Transform t, Texture tex)
        {
            var mr = t.GetComponent<MeshRenderer>();
            if (mr == null || mr.sharedMaterial == null) return;
            var m = mr.sharedMaterial;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            SetThumbColor(t, Color.white);
        }

        static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            return s.Length <= 4 ? s : s.Substring(0, 4);
        }
    }
}
