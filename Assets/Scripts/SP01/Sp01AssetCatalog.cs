// 统一资产目录：把旧 SC01 的 PropLibrary（18 条）与 SP01 建景的 7 种 source 并成一份。
//
// 为什么需要（2026-12-12 盘点）：
//   现在有两条互不相通的资产链路——旧库 PropBrowserUI + PropLibrary（绑 SC01 预制体）、
//   SP01 工具条 Sp01WorldTools + Sp01WorldItem.SourceRoot（只有 7 种 source）。要做「2D 素材库 →
//   拖出 → 摆进 3D 场景」，第一步必须是一份目录：库面板、拖出、落点、存档都只认它。
//
// 边界：纯数据，不加载资源、不碰场景、不写盘。真实尺寸与缩略图留空，由后续导入流程补。
//   沙盘目标高度只作展示参考——实际归一化仍以 Sp01WorldItem.Fit 的高度表为准，不在这里改它。

using System.Collections.Generic;
using ShotField.Core;

namespace ShotField.SP01
{
    public sealed class Sp01AssetEntry
    {
        public string id;
        public string displayName;
        public string category;      // 演员 / 道具 / 建筑 / 地面
        public string sourceKind;    // prefab（预制体路径）| stageSource（SP01 建景 source 键）| glb
        public string sourceKey;     // 预制体路径，或 Sp01WorldItem 的 source 键
        public SemanticMarker.Kind semanticKind;
        public bool rigged;          // 是否带骨骼（演员类）
        public float sandboxHeight;  // 沙盘目标高度（米），0 = 由包围盒决定
        public string note;
        public string style;         // 大类：写实 / 风格化 / 二次元 / 科幻 / 修仙
        public string group;         // 二级类目：建筑 / 家居 / 植被 / 道具 / 人物 / 灯具 / 玄幻武器…
    }

    public static class Sp01AssetCatalog
    {
        static readonly List<Sp01AssetEntry> s_All = Build();
        public static IReadOnlyList<Sp01AssetEntry> All => s_All;
        public static int Count => s_All.Count;

        public static Sp01AssetEntry Find(string id)
        {
            for (int i = 0; i < s_All.Count; i++) if (s_All[i].id == id) return s_All[i];
            return null;
        }

        /// <summary>按 sourceKey 找条目。GLB 的 sourceKey 是绝对路径，id 是 gen.xxx，按 id 查不到。</summary>
        public static Sp01AssetEntry FindBySource(string sourceKey)
        {
            if (string.IsNullOrEmpty(sourceKey)) return null;
            for (int i = 0; i < s_All.Count; i++) if (s_All[i].sourceKey == sourceKey) return s_All[i];
            return null;
        }

        public static List<Sp01AssetEntry> ByCategory(string category)
        {
            var list = new List<Sp01AssetEntry>();
            for (int i = 0; i < s_All.Count; i++) if (s_All[i].category == category) list.Add(s_All[i]);
            return list;
        }

        /// <summary>风格大类（面板左侧竖排）。类目先有、素材靠共建——空类目也要显示出来。</summary>
        public static readonly string[] Styles = { "写实", "风格化", "二次元", "科幻", "修仙" };

        /// <summary>每个风格下的二级类目。写实是现有 25 条的归属，其余风格先占位等共建。</summary>
        static readonly Dictionary<string, string[]> s_Groups = new Dictionary<string, string[]>
        {
            { "写实",   new[] { "建筑", "家居", "植被", "道具", "人物", "灯具", "摄影器材" } },
            { "风格化", new[] { "建筑", "家居", "植被", "道具", "人物", "户外" } },
            { "二次元", new[] { "场景", "人物", "道具" } },
            { "科幻",   new[] { "建筑", "载具", "道具", "人物" } },
            { "修仙",   new[] { "建筑", "人物", "玄幻武器", "植被" } },
        };

        public static string[] GroupsOf(string style)
        {
            return !string.IsNullOrEmpty(style) && s_Groups.TryGetValue(style, out var g) ? g : new string[0];
        }

        /// <summary>按风格 + 二级类目过滤；group 为空 = 该风格全部。</summary>
        public static List<Sp01AssetEntry> Filter(string style, string group)
        {
            var list = new List<Sp01AssetEntry>();
            for (int i = 0; i < s_All.Count; i++)
            {
                var e = s_All[i];
                if (!string.IsNullOrEmpty(style) && e.style != style) continue;
                if (!string.IsNullOrEmpty(group) && e.group != group) continue;
                list.Add(e);
            }
            return list;
        }

        /// <summary>条目在总目录里的序号——面板热区 id 用它，过滤后位置变了也不串号。</summary>
        public static int IndexOf(Sp01AssetEntry e) { return e == null ? -1 : s_All.IndexOf(e); }

        /// <summary>按显示名与旧分类推二级类目：旧库没有类目字段，只能按名字归。</summary>
        static string GroupOfName(string name, string category)
        {
            if (category == "演员") return "人物";
            if (category == "摄影器材") return "摄影器材";
            if (category == "建筑" || category == "地面") return "建筑";
            if (string.IsNullOrEmpty(name)) return "道具";
            if (name.Contains("沙发") || name.Contains("椅") || name.Contains("茶几") ||
                name.Contains("鞋柜") || name.Contains("柜") || name.Contains("桌")) return "家居";
            if (name.Contains("盆栽") || name.Contains("树") || name.Contains("花") || name.Contains("草")) return "植被";
            return "道具";
        }

        /// <summary>运行时追加一条（AI 生成 / 外部导入的 GLB）。追加后 All / Filter 立即可见。</summary>
        public static Sp01AssetEntry AddRuntime(string displayName, string style, string group,
                                                 string glbPath, float sandboxHeight)
        {
            var e = new Sp01AssetEntry
            {
                id = "gen." + System.Guid.NewGuid().ToString("N").Substring(0, 8),
                displayName = displayName,
                category = group,
                sourceKind = "glb",
                sourceKey = glbPath,
                semanticKind = SemanticMarker.Kind.Prop,
                rigged = false,
                sandboxHeight = sandboxHeight,
                note = "AI 生成",
                style = style,
                group = group
            };
            s_All.Add(e);
            return e;
        }

        /// <summary>AI 生成模型的旁挂元数据：落盘在 GLB 同目录，重启后据此把模型收回素材库。</summary>
        [System.Serializable]
        public sealed class GenMeta
        {
            public string displayName;
            public string style;
            public string group;
            public float sandboxHeight = 0.18f;
            /// <summary>来源说明：AI 生成 / 程序化白模 / 外部导入。没有就按 AI 生成标注。</summary>
            public string note;
        }

        /// <summary>把 persistentDataPath/TripoModels 里已生成的模型收进目录——生成结果跨会话保留。</summary>
        static void ScanGenerated(List<Sp01AssetEntry> list)
        {
            try
            {
                string dir = System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "TripoModels");
                if (!System.IO.Directory.Exists(dir)) return;
                var files = System.IO.Directory.GetFiles(dir, "sp01_lib_*.glb");
                for (int i = 0; i < files.Length; i++)
                {
                    string meta = files[i] + ".json";
                    string name = System.IO.Path.GetFileNameWithoutExtension(files[i]);
                    string style = "写实", group = "道具", note = "AI 生成";
                    float h = 0.18f;
                    if (System.IO.File.Exists(meta))
                    {
                        var m = UnityEngine.JsonUtility.FromJson<GenMeta>(System.IO.File.ReadAllText(meta));
                        if (m != null)
                        {
                            if (!string.IsNullOrEmpty(m.displayName)) name = m.displayName;
                            if (!string.IsNullOrEmpty(m.style)) style = m.style;
                            if (!string.IsNullOrEmpty(m.group)) group = m.group;
                            if (!string.IsNullOrEmpty(m.note)) note = m.note;
                            if (m.sandboxHeight > 0f) h = m.sandboxHeight;
                        }
                    }
                    list.Add(new Sp01AssetEntry
                    {
                        id = "gen." + System.IO.Path.GetFileNameWithoutExtension(files[i]),
                        displayName = name,
                        category = group,
                        sourceKind = "glb",
                        sourceKey = files[i],
                        semanticKind = SemanticMarker.Kind.Prop,
                        rigged = false,
                        sandboxHeight = h,
                        note = note,
                        style = style,
                        group = group
                    });
                }
            }
            catch { /* 目录读不到就当没有，不影响内置目录 */ }
        }

        static List<Sp01AssetEntry> Build()
        {
            var list = new List<Sp01AssetEntry>();

            // ① 旧 SC01 资产库：目录与预制体原样搬过来（交互不搬，见手册 §12.1）。
            var legacy = PropLibrary.All;
            for (int i = 0; i < legacy.Count; i++)
            {
                var e = legacy[i];
                string cat = e.category == PropCategory.Actor ? "演员" : "道具";
                list.Add(new Sp01AssetEntry
                {
                    id = "sc01." + e.id,
                    displayName = e.displayName,
                    category = cat,
                    sourceKind = string.IsNullOrEmpty(e.prefabPath) ? "glb" : "prefab",
                    sourceKey = e.prefabPath,
                    semanticKind = e.semanticKind,
                    rigged = e.category == PropCategory.Actor,
                    // 旧库条目没有实测尺寸，先按类别给沙盘目标高度（演员 0.178 / 道具 0.085），
                    // 与 SP01 自带 source 的口径一致；真实尺寸等导入流程补。
                    sandboxHeight = e.category == PropCategory.Actor ? 0.178f : 0.085f,
                    note = string.IsNullOrEmpty(e.note) ? "旧库迁入" : e.note,
                    style = "写实",
                    group = GroupOfName(e.displayName, cat)
                });
            }

            // ② SP01 建景 source：道具全部来自 Resources/DirectorCases/ConvenienceStore 的具名子物体。
            //    高度数字与 Sp01WorldItem.Fit 的表一致，仅作展示参考。
            AddStage(list, "ground", "地面", "地面", SemanticMarker.Kind.Environment, false, 0.012f, "Pavement");
            AddStage(list, "shop", "店铺", "建筑", SemanticMarker.Kind.Environment, false, 0.38f, "A_Store_And_B_Window");
            AddStage(list, "bag", "提袋", "道具", SemanticMarker.Kind.KeyProp, false, 0.085f, "RainFoodBag");
            AddStage(list, "phone", "手机", "道具", SemanticMarker.Kind.KeyProp, false, 0.07f, "CrackedPhone");
            AddStage(list, "umbrella", "雨伞", "道具", SemanticMarker.Kind.Prop, false, 0.19f, "CrookedUmbrella");
            AddStage(list, "actor", "演员", "演员", SemanticMarker.Kind.ActorPrimary, true, 0.178f, "FindLeadActor");
            AddStage(list, "extra", "群演", "演员", SemanticMarker.Kind.ActorSecondary, true, 0.17f, "FindLeadActor");
            AddStage(list, "camera", "相机", "摄影器材", SemanticMarker.Kind.Prop, false, 0.06f, "Sp01CameraItem");

            // ③ 已生成的模型：重启后从盘上收回，生成结果不随会话丢失。
            foreach (var part in V5.V5OutdoorKit.Parts)
            {
                list.Add(new Sp01AssetEntry
                {
                    id = "sp01." + part.id, displayName = part.name, category = part.category,
                    sourceKind = "stageSource", sourceKey = part.id, sandboxHeight = part.size.y,
                    semanticKind = part.category == "建筑" ? SemanticMarker.Kind.Environment : SemanticMarker.Kind.Prop,
                    style = "风格化", group = "户外", note = "可调尺寸、倒角与阵列"
                });
            }
            ScanGenerated(list);

            return list;
        }

        static void AddStage(List<Sp01AssetEntry> list, string source, string name, string category,
            SemanticMarker.Kind kind, bool rigged, float height, string origin)
        {
            list.Add(new Sp01AssetEntry
            {
                id = "sp01." + source,
                displayName = name,
                category = category,
                sourceKind = "stageSource",
                sourceKey = source,
                semanticKind = kind,
                rigged = rigged,
                sandboxHeight = height,
                note = "来源 " + origin,
                style = "写实",
                group = GroupOfName(name, category)
            });
        }
    }
}
