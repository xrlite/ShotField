// V5 离线普惠规则规划器：无 API Key / 离线时把一句话确定性地拆成 4 个统一工具提案
// （canvas.plan → subject.register × N → mesh.parametric → timeline.autocut）。
// 本文件同时承载 Step 1 离线冒烟自检套件 V5SmokeSuite（由 EditMode 测试反射调用，避免测试程序集直接引用 Assembly-CSharp）。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ShotField.SP01.Harness;
using UnityEngine;

namespace ShotField.SP01.V5
{
    internal sealed class V5IdeaSubject
    {
        public string displayName = "";
        public string kind = V5SubjectKinds.Prop;
        public string catalogId = "";
        public List<string> paletteHex = new List<string>();
    }

    internal sealed class V5IdeaAnalysis
    {
        public string instruction = "";
        public string title = "";
        public string script = "";
        public string rhythm = "Balanced";
        public float targetDurationSeconds = 12f;
        public List<V5IdeaSubject> subjects = new List<V5IdeaSubject>();
        public V5ParametricSpec meshSpec = new V5ParametricSpec();
        public List<V5ShotInput> shots = new List<V5ShotInput>();

        static readonly Regex DurationRegex = new Regex(@"(\d+(?:\.\d+)?)\s*(?:秒|s|S|sec)", RegexOptions.Compiled);
        static readonly Regex HexRegex = new Regex(@"#[0-9A-Fa-f]{6}", RegexOptions.Compiled);

        static readonly (string keyword, string catalogId)[] CatalogHints =
        {
            ("演员", "sp01.actor"), ("主角", "sp01.actor"), ("人物", "sp01.actor"), ("女孩", "sp01.actor"), ("男孩", "sp01.actor"),
            ("雨伞", "sp01.umbrella"), ("伞", "sp01.umbrella"),
            ("手机", "sp01.phone"), ("提袋", "sp01.bag"), ("外卖", "sp01.bag"),
            ("便利店", "sp01.shop"), ("店铺", "sp01.shop"), ("商店", "sp01.shop"),
            ("街道", "sp01.ground"), ("地面", "sp01.ground"),
            ("盆栽", ""), ("树", ""), ("花", ""), ("沙发", ""), ("椅", ""), ("桌", ""), ("灯", "")
        };

        public static V5IdeaAnalysis Analyze(string instruction)
        {
            string text = (instruction ?? "").Trim();
            if (text.Length == 0) text = "一个未命名的空间短片创意";
            var a = new V5IdeaAnalysis { instruction = text };
            a.title = MakeTitle(text);
            a.rhythm = V5AutoCutEngine.NormalizeRhythm(text);
            a.targetDurationSeconds = ParseDuration(text);
            AnalyzeSubjects(a, text);
            a.meshSpec = AnalyzeMesh(text);
            a.shots = BuildShots(a);
            var names = new List<string>();
            for (int i = 0; i < a.subjects.Count; i++) names.Add(a.subjects[i].displayName);
            a.script = "《" + a.title + "》\n意图：" + text + "\n节奏：" + a.rhythm
                       + " · 目标时长 " + a.targetDurationSeconds.ToString("0.#") + " 秒\n主体：" + string.Join("、", names.ToArray());
            return a;
        }

        static string MakeTitle(string text)
        {
            int cut = text.Length;
            char[] stops = { '，', ',', '。', '.', '；', ';', '！', '!', '？', '?', '\n', '\r' };
            for (int i = 0; i < text.Length; i++)
                if (Array.IndexOf(stops, text[i]) >= 0) { cut = i; break; }
            string t = text.Substring(0, cut).Trim();
            if (t.Length == 0) t = text.Substring(0, Mathf.Min(12, text.Length));
            return t.Length > 18 ? t.Substring(0, 18) : t;
        }

        static float ParseDuration(string text)
        {
            if (text.Contains("一分钟") || text.Contains("1分钟")) return 60f;
            var m = DurationRegex.Match(text);
            if (m.Success && float.TryParse(m.Groups[1].Value, out float sec))
                return Mathf.Clamp(sec, 3f, 120f);
            return 12f;
        }

        static void AnalyzeSubjects(V5IdeaAnalysis a, string text)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < CatalogHints.Length && a.subjects.Count < 4; i++)
            {
                if (!text.Contains(CatalogHints[i].keyword)) continue;
                Sp01AssetEntry entry = null;
                if (!string.IsNullOrEmpty(CatalogHints[i].catalogId))
                    entry = Sp01AssetCatalog.Find(CatalogHints[i].catalogId);
                if (entry == null)
                {
                    for (int c = 0; c < Sp01AssetCatalog.All.Count; c++)
                    {
                        var e = Sp01AssetCatalog.All[c];
                        if (e != null && !string.IsNullOrEmpty(e.displayName) && e.displayName.Contains(CatalogHints[i].keyword))
                        { entry = e; break; }
                    }
                }
                if (entry == null || !seen.Add(entry.id)) continue;
                a.subjects.Add(new V5IdeaSubject
                {
                    displayName = entry.displayName,
                    kind = V5SubjectKinds.FromCatalog(entry),
                    catalogId = entry.id
                });
            }
            if (a.subjects.Count == 0)
            {
                var fallback = Sp01AssetCatalog.Find("sp01.actor");
                if (fallback != null)
                {
                    a.subjects.Add(new V5IdeaSubject
                    {
                        displayName = "主角",
                        kind = V5SubjectKinds.Character,
                        catalogId = fallback.id
                    });
                }
            }
            var palette = ExtractPalette(text);
            if (palette.Count > 0)
            {
                a.subjects.Add(new V5IdeaSubject
                {
                    displayName = "情绪色板",
                    kind = V5SubjectKinds.Palette,
                    catalogId = "",
                    paletteHex = palette
                });
            }
        }

        static List<string> ExtractPalette(string text)
        {
            var list = new List<string>();
            var matches = HexRegex.Matches(text);
            for (int i = 0; i < matches.Count && list.Count < 8; i++)
            {
                string hex = V5SubjectVault.NormalizeHex(matches[i].Value);
                if (!string.IsNullOrEmpty(hex) && !list.Contains(hex)) list.Add(hex);
            }
            if (list.Count > 0) return list;
            if (text.Contains("雨夜") || text.Contains("雨")) { list.Add("#1B2A3A"); list.Add("#3E5C76"); list.Add("#D8C7A0"); }
            else if (text.Contains("清晨") || text.Contains("晨") || text.Contains("雾")) { list.Add("#DDE6E4"); list.Add("#9FB8AD"); list.Add("#5C6B73"); }
            else if (text.Contains("黄昏") || text.Contains("夕阳") || text.Contains("傍晚") || text.Contains("暖")) { list.Add("#F2B880"); list.Add("#C97B4A"); list.Add("#3A2E2A"); }
            else if (text.Contains("霓虹") || text.Contains("赛博") || text.Contains("夜")) { list.Add("#FF2E88"); list.Add("#00E5FF"); list.Add("#12121A"); }
            else if (text.Contains("修仙") || text.Contains("云") || text.Contains("仙")) { list.Add("#E8F1F2"); list.Add("#A9D6E5"); list.Add("#1F4E5F"); }
            return list;
        }

        static V5ParametricSpec AnalyzeMesh(string text)
        {
            var spec = new V5ParametricSpec
            {
                primitive = V5MeshPrimitives.Box,
                sizeX = 1.2f,
                sizeY = 0.8f,
                sizeZ = 0.6f,
                segments = 16,
                bevel = 0.03f,
                extrude = 0.1f,
                extrudeScale = 0.75f,
                arrayCount = 1,
                arraySpacing = 0.8f,
                arrayAxis = "X",
                mirror = false,
                mirrorAxis = "X",
                mirrorOffset = 0f
            };
            if (text.Contains("拱") || text.Contains("门") || text.Contains("店"))
            {
                spec.primitive = V5MeshPrimitives.Arch;
                spec.sizeX = 1.4f; spec.sizeY = 1.6f; spec.sizeZ = 0.4f; spec.segments = 20;
            }
            else if (text.Contains("墙") || text.Contains("壁"))
            {
                spec.primitive = V5MeshPrimitives.Wall;
                spec.sizeX = 2.0f; spec.sizeY = 1.2f; spec.sizeZ = 0.15f;
            }
            else if (text.Contains("柱") || text.Contains("圆柱"))
            {
                spec.primitive = V5MeshPrimitives.Cylinder;
                spec.radius = 0.3f; spec.sizeY = 1.0f; spec.segments = 24;
            }
            if (text.Contains("一排") || text.Contains("阵列") || text.Contains("重复")) spec.arrayCount = 3;
            if (text.Contains("镜像") || text.Contains("对称")) spec.mirror = true;
            if (text.Contains("挤出") || text.Contains("台阶") || text.Contains("高台")) spec.extrude = 0.3f;
            return spec;
        }

        static List<V5ShotInput> BuildShots(V5IdeaAnalysis a)
        {
            float avg = a.rhythm == "Punchy" ? 2.0f : (a.rhythm == "Calm" ? 4.5f : 4.0f);
            int count = Mathf.Clamp(Mathf.RoundToInt(a.targetDurationSeconds / avg), 2, 6);
            string[] names = { "建立镜头", "人物中景", "动作跟拍", "细节特写", "关系双人", "收束远景" };
            string lead = a.subjects.Count > 0 ? a.subjects[0].displayName : "主体";
            float per = Mathf.Max(1.2f, a.targetDurationSeconds / count * 1.15f);
            var shots = new List<V5ShotInput>();
            for (int i = 0; i < count; i++)
            {
                shots.Add(new V5ShotInput
                {
                    shotId = "shot_" + (i + 1).ToString("D2"),
                    title = names[i % names.Length] + " · " + lead,
                    camera = i % 2 == 0 ? "A" : "B",
                    durationSeconds = per,
                    sourceIn = 0f,
                    subtitle = ""
                });
            }
            return shots;
        }
    }

    internal static class V5OfflinePlanner
    {
        public static List<ProposedStep> BuildSteps(string instruction)
        {
            var a = V5IdeaAnalysis.Analyze(instruction);
            var steps = new List<ProposedStep>();
            steps.Add(new ProposedStep
            {
                rationale = "一句话拆解为空间画布节点与血缘",
                intent = new HarnessIntent { tool = HarnessToolNames.CanvasPlan, instruction = a.instruction, title = a.title }
            });
            for (int i = 0; i < a.subjects.Count; i++)
            {
                var s = a.subjects[i];
                steps.Add(new ProposedStep
                {
                    rationale = "登记" + s.kind + "主体：" + s.displayName,
                    intent = new HarnessIntent
                    {
                        tool = HarnessToolNames.SubjectRegister,
                        title = s.displayName,
                        subjectKind = s.kind,
                        assetId = s.catalogId ?? "",
                        paletteHex = s.paletteHex
                    }
                });
            }
            steps.Add(new ProposedStep
            {
                rationale = "按意图参数化建景（倒角/挤出/阵列/镜像）",
                intent = new HarnessIntent
                {
                    tool = HarnessToolNames.MeshParametric,
                    title = a.title,
                    payloadJson = JsonUtility.ToJson(a.meshSpec)
                }
            });
            steps.Add(new ProposedStep
            {
                rationale = "按节奏与目标时长生成可编辑多轨粗剪草案",
                intent = new HarnessIntent
                {
                    tool = HarnessToolNames.TimelineAutoCut,
                    rhythm = a.rhythm,
                    targetDurationSeconds = a.targetDurationSeconds
                }
            });
            return steps;
        }
    }

    /// <summary>Step 1 离线冒烟自检：每条检查输出 [PASS]/[FAIL]，供 EditMode 测试与命令行巡检读取。</summary>
    public static class V5SmokeSuite
    {
        public static string RunReport(string storageRoot)
        {
            var lines = new List<string>();
            int pass = 0, fail = 0;
            void Check(string name, bool ok, string detail = "")
            {
                if (ok) { pass++; lines.Add("[PASS] " + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail)); }
                else { fail++; lines.Add("[FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail)); }
            }
            string prevRoot = V5SubjectVault.StorageRootOverride;
            const string instruction = "雨夜便利店门口，主角撑伞走来，镜头缓慢推近，10秒";
            string proj = "legacy";
            try
            {
                V5SubjectVault.StorageRootOverride = storageRoot;
                var kernel = new V5HarnessKernel();
                kernel.OnlineAdapterProvider = () => null; // 强制离线普惠路由
                proj = kernel.ActiveProjectId();

                // 1) 一句话 → 画布节点与血缘
                var outcome = kernel.RunOneSentenceAsync(instruction, proj, "v5smoke_task").GetAwaiter().GetResult();
                Check("一句话离线规划完成", outcome.ok && outcome.adapterId == "offline-rule",
                    "ok=" + outcome.ok + " adapter=" + outcome.adapterId + " reason=" + outcome.stoppedReason);
                bool allReceiptsOk = outcome.receipts.Count >= 4;
                for (int i = 0; i < outcome.receipts.Count; i++)
                    if (!outcome.receipts[i].ok) allReceiptsOk = false;
                Check("四工具链路回执全部成功", allReceiptsOk, "receipts=" + outcome.receipts.Count);
                var graph = kernel.Canvas;
                bool allKinds = graph.NodesOfKind(V5NodeKinds.Idea).Count > 0
                    && graph.NodesOfKind(V5NodeKinds.Script).Count > 0
                    && graph.NodesOfKind(V5NodeKinds.Subject).Count > 0
                    && graph.NodesOfKind(V5NodeKinds.Stage).Count > 0
                    && graph.NodesOfKind(V5NodeKinds.CameraShot).Count > 0
                    && graph.NodesOfKind(V5NodeKinds.RoughCut).Count > 0;
                Check("画布覆盖 Idea/Script/Subject/Stage/CameraShot/RoughCut 六类节点", allKinds,
                    "nodes=" + graph.nodes.Count + " edges=" + graph.edges.Count);
                var ideaNode = graph.NodesOfKind(V5NodeKinds.Idea)[0];
                var roughNode = graph.NodesOfKind(V5NodeKinds.RoughCut)[0];
                var shotNode = graph.NodesOfKind(V5NodeKinds.CameraShot)[0];
                var stageNode = graph.NodesOfKind(V5NodeKinds.Stage)[0];
                var upstream = graph.GetUpstreamLineage(roughNode.id);
                Check("RoughCut 上游血缘回溯完整", upstream.Contains(ideaNode.id) && upstream.Contains(shotNode.id)
                    && upstream.Contains(stageNode.id) && upstream.Contains(roughNode.id) == false,
                    "upstream=" + string.Join(",", upstream.ToArray()));
                var downstream = graph.GetDownstreamImpact(ideaNode.id);
                Check("改稿影响范围查询覆盖 RoughCut", downstream.Contains(roughNode.id) && downstream.Contains(shotNode.id),
                    "downstream=" + string.Join(",", downstream.ToArray()));
                string canvasPath = Path.Combine(V5SubjectVault.ProjectDirectory(proj), "canvas_graph.json");
                var reloadedGraph = V5CanvasGraph.LoadFromFile(canvasPath);
                Check("画布 JSON 落盘可重载", reloadedGraph != null && reloadedGraph.nodes.Count == graph.nodes.Count
                    && reloadedGraph.edges.Count == graph.edges.Count, canvasPath);
                Check("空间锚点带 2.5D 弧面信息", Mathf.Abs(ideaNode.anchor.radiusMeters) > 0.2f && ideaNode.anchor.arcDeg != 0f,
                    "arc=" + ideaNode.anchor.arcDeg.ToString("F1") + " r=" + ideaNode.anchor.radiusMeters.ToString("F2"));

                // 2) 主体注册、JSON 持久化、引用血缘与锁定保护
                var subjects = kernel.Vault.ListProject(proj);
                bool hasChar = false, hasProp = false, hasScene = false, hasPalette = false;
                for (int i = 0; i < subjects.Count; i++)
                {
                    switch (subjects[i].kind)
                    {
                        case V5SubjectKinds.Character: hasChar = true; break;
                        case V5SubjectKinds.Prop: hasProp = true; break;
                        case V5SubjectKinds.Scene: hasScene = true; break;
                        case V5SubjectKinds.Palette: hasPalette = true; break;
                    }
                }
                Check("主体库覆盖角色/道具/场景/色板四类", hasChar && hasProp && hasScene && hasPalette,
                    "count=" + subjects.Count + " kinds=" + string.Join(",", KindsOf(subjects)));
                V5SubjectEntry mainSubject = null;
                for (int i = 0; i < subjects.Count; i++)
                    if (subjects[i].kind != V5SubjectKinds.Palette) { mainSubject = subjects[i]; break; }
                if (mainSubject == null && subjects.Count > 0) mainSubject = subjects[0];
                Check("主体桥接 Sp01AssetCatalog", mainSubject != null && !string.IsNullOrEmpty(mainSubject.catalogId)
                    && Sp01AssetCatalog.Find(mainSubject.catalogId) != null, mainSubject != null ? mainSubject.catalogId : "null");
                string subjPath = V5SubjectVault.ProjectSubjectsPath(proj);
                Check("主体 JSON 落盘存在", File.Exists(subjPath) && new FileInfo(subjPath).Length > 32);
                var vault2 = new V5SubjectVault();
                vault2.LoadProject(proj, true);
                var restored = vault2.Find(proj, mainSubject.id);
                Check("新主体库实例重载一致", restored != null && restored.displayName == mainSubject.displayName
                    && restored.kind == mainSubject.kind, mainSubject.id);
                var lineage = kernel.Vault.GetLineage(proj, mainSubject.id);
                Check("主体引用血缘可查询", lineage != null && lineage.referencedBy.Count > 0,
                    "referencedBy=" + (lineage != null ? lineage.referencedBy.Count : -1));
                kernel.SetSubjectLocked(proj, mainSubject.id, true);
                string lockVer = kernel.CurrentVersion(proj);
                var lockIntent = new HarnessIntent
                {
                    tool = HarnessToolNames.SubjectRegister,
                    title = mainSubject.displayName,
                    subjectKind = mainSubject.kind,
                    assetId = mainSubject.catalogId ?? ""
                };
                kernel.State.IssueApproval(proj, lockVer, lockIntent, 1);
                var lockRec = kernel.Execute(new HarnessRequest
                {
                    protocol = "sf.draft.1", projectId = proj, taskId = "v5smoke_lock", requestId = "v5smoke_lock_r1",
                    baseVersion = lockVer, intent = lockIntent
                });
                Check("锁定主体拒绝 AI 覆盖", !lockRec.ok && lockRec.error != null && lockRec.error.code == "LOCKED",
                    lockRec.error != null ? lockRec.error.code + " " + lockRec.error.message : "unexpected-ok");
                kernel.SetSubjectLocked(proj, mainSubject.id, false);

                // 3) 参数化网格（倒角/挤出/阵列/镜像）与三级磁吸
                var spec = new V5ParametricSpec
                {
                    primitive = V5MeshPrimitives.Box, sizeX = 1.0f, sizeY = 0.8f, sizeZ = 0.6f,
                    bevel = 0.04f, extrude = 0.2f, extrudeScale = 0.7f,
                    arrayCount = 2, arraySpacing = 0.8f, arrayAxis = "X",
                    mirror = true, mirrorAxis = "Z", mirrorOffset = 0.6f
                };
                var meshRes = V5ParametricMeshCore.Build(spec);
                Check("带倒角参数化 Mesh 生成（顶点/面 > 0）", meshRes.vertexCount > 0 && meshRes.triangleCount > 0
                    && meshRes.normalCount == meshRes.vertexCount && meshRes.uvCount == meshRes.vertexCount,
                    "v=" + meshRes.vertexCount + " t=" + meshRes.triangleCount);
                Check("网格无 NaN/Inf 且包围盒有效", meshRes.finite && meshRes.boundsSize.sqrMagnitude > 0f,
                    "bounds=" + meshRes.boundsSize.ToString("F2"));
                var plain = V5ParametricMeshCore.Build(new V5ParametricSpec { primitive = V5MeshPrimitives.Box, bevel = 0f });
                Check("Bevel/Extrude/Array/Mirror 真实改变几何", meshRes.vertexCount > plain.vertexCount
                    && meshRes.triangleCount > plain.triangleCount, "plainV=" + plain.vertexCount + " richV=" + meshRes.vertexCount);
                bool allPrims = true;
                string primDetail = "";
                foreach (var prim in V5MeshPrimitives.All)
                {
                    var r = V5ParametricMeshCore.Build(new V5ParametricSpec { primitive = prim, bevel = 0.03f, extrude = 0.1f });
                    allPrims &= r.finite && r.vertexCount > 0 && r.triangleCount > 0;
                    primDetail += prim + ":" + r.vertexCount + " ";
                }
                Check("Box/Cylinder/Arch/Wall 四体块均有效", allPrims, primDetail.Trim());
                var gridSnapped = V5SnapCore.SnapToGrid(new Vector3(0.31f, 0.12f, 0.44f), 0.25f, Vector3.zero);
                Check("Grid 磁吸对齐", Mathf.Abs(gridSnapped.x - 0.25f) < 1e-4f && Mathf.Abs(gridSnapped.z - 0.5f) < 1e-4f,
                    gridSnapped.ToString("F2"));
                var groundSnapped = V5SnapCore.Resolve(V5SnapLevel.Ground, new Vector3(0.3f, 0.7f, 0.2f),
                    new V5SnapSettings { groundY = 0.02f });
                Check("Ground 贴地磁吸", Mathf.Abs(groundSnapped.y - 0.02f) < 1e-4f, groundSnapped.ToString("F2"));
                var surfaceSnapped = V5SnapCore.Resolve(V5SnapLevel.Surface, new Vector3(0.3f, 2f, 0.2f),
                    new V5SnapSettings { surfaceOffset = 0.05f }, new Vector3(0f, 1f, 0f), Vector3.up);
                Check("Surface 空间表面磁吸", Mathf.Abs(surfaceSnapped.y - 1.05f) < 1e-4f, surfaceSnapped.ToString("F2"));

                // 4) AI 粗剪多轨草案与一键撤销
                var timeline = kernel.GetTimeline(proj);
                bool hasTracks = timeline != null && timeline.VideoTrack != null && timeline.SubtitleTrack != null
                    && timeline.AudioTrack != null && timeline.VideoTrack.clips.Count >= 2
                    && timeline.SubtitleTrack.subtitles.Count == timeline.VideoTrack.clips.Count
                    && timeline.AudioTrack.beats.Count > 0;
                Check("AI 自动粗剪生成可编辑多轨草案", hasTracks,
                    timeline != null ? "clips=" + timeline.VideoTrack.clips.Count + " subs=" + (timeline.SubtitleTrack != null ? timeline.SubtitleTrack.subtitles.Count : 0) + " beats=" + (timeline.AudioTrack != null ? timeline.AudioTrack.beats.Count : 0) : "null");
                bool sourceOk = false, editableOk = false, transitionsOk = false;
                float clipSum = 0f;
                if (timeline != null && timeline.VideoTrack != null)
                {
                    sourceOk = true; editableOk = true; transitionsOk = true;
                    for (int i = 0; i < timeline.VideoTrack.clips.Count; i++)
                    {
                        var c = timeline.VideoTrack.clips[i];
                        if (string.IsNullOrEmpty(c.sourceShotId)) sourceOk = false;
                        if (!c.editable || c.locked) editableOk = false;
                        if (string.IsNullOrEmpty(c.transitionIn)) transitionsOk = false;
                        if (i > 0 && c.timelineStart < timeline.VideoTrack.clips[i - 1].timelineStart) transitionsOk = false;
                        clipSum += c.duration;
                    }
                }
                Check("Clip 保留 SourceShotId / 可编辑标记 / 转场", sourceOk && editableOk && transitionsOk);
                Check("粗剪时长贴合目标 10 秒", timeline != null && Mathf.Abs(timeline.durationSeconds - 10f) < 0.15f
                    && Mathf.Abs(clipSum - timeline.durationSeconds) < 0.05f,
                    timeline != null ? "duration=" + timeline.durationSeconds.ToString("F2") : "null");
                Check("字幕与 BGM 节拍为可编辑占位", timeline != null && timeline.SubtitleTrack != null
                    && timeline.SubtitleTrack.subtitles.Exists(s => s.placeholder && s.editable)
                    && timeline.AudioTrack.beats.Exists(b => b.downbeat),
                    timeline != null && timeline.bpm > 0f ? "bpm=" + timeline.bpm.ToString("F0") : "");
                int undoBefore = kernel.UndoCount;
                bool undone = kernel.UndoLastStep(out string undoDetail);
                Check("一键撤销最后一步（粗剪）生效", undone && kernel.GetTimeline(proj) == null && kernel.UndoCount == undoBefore - 1,
                    undoDetail);
                int guard = 0;
                while (kernel.UndoCount > 0 && guard++ < 32) kernel.UndoLastStep(out _);
                Check("连续撤销回滚画布与主体库", kernel.Canvas.nodes.Count == 0 && kernel.Vault.ListProject(proj).Count == 0,
                    "nodes=" + kernel.Canvas.nodes.Count + " subjects=" + kernel.Vault.ListProject(proj).Count);
            }
            catch (Exception e)
            {
                Check("冒烟执行异常", false, e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                V5SubjectVault.StorageRootOverride = prevRoot;
            }
            return "V5_FOUNDATION_SMOKE pass=" + pass + " fail=" + fail + "\n" + string.Join("\n", lines.ToArray());
        }

        static string[] KindsOf(IReadOnlyList<V5SubjectEntry> list)
        {
            var kinds = new List<string>();
            for (int i = 0; i < list.Count; i++)
                if (!kinds.Contains(list[i].kind)) kinds.Add(list[i].kind);
            return kinds.ToArray();
        }
    }
}
