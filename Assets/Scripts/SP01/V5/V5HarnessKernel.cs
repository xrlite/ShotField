// V5 AI Harness 统一内核：聚合 Sp01HarnessExecutor.Shared 与 4 个 V5 内核（画布 / 主体 / 参数建模 / 粗剪），
// 保持既有 7 工具不变，新增 canvas.plan / subject.register / mesh.parametric / timeline.autocut 四个统一工具契约。
// 双轨普惠路由：有在线模型走 IHarnessModelAdapter；无 Key/离线自动降级到本地规则规划器，
// 保证普通用户零配置也能跑通「一句话 → 画布节点 → 主体资产 → 参数化建景 → AI 粗剪多轨草案」，
// 并支持锁定保护与一键撤销（撤销步骤压入 Sp01HarnessExecutor.Shared 的统一 State.Undo 栈）。

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ShotField.Core;
using ShotField.SP01.Harness;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5KernelOutcome
    {
        public bool ok;
        public string stoppedReason = "";
        public string adapterId = "offline-rule";
        public string projectId = "";
        public bool fallbackToOffline;
        public string fallbackReason = "";
        public RoughCutTimelineDto timeline;
        public readonly List<HarnessReceipt> receipts = new List<HarnessReceipt>();
    }

    public sealed class V5HarnessKernel
    {
        static V5HarnessKernel s_Shared;
        public static V5HarnessKernel Shared => s_Shared ?? (s_Shared = new V5HarnessKernel());

        public V5SubjectVault Vault { get; } = new V5SubjectVault();

        /// <summary>在线适配器提供器；返回 null 或抛错时透明降级到本地规则规划器并记录 fallbackReason。</summary>
        public Func<IHarnessModelAdapter> OnlineAdapterProvider { get; set; }

        /// <summary>0.2.3/0.3.0 安全护栏：为 true 时，在线模型发起的 L2/L3 变更必须有显式审批回调通过，不再默认放行。</summary>
        public bool RequireExplicitApprovalForOnline { get; set; }

        readonly Dictionary<string, V5CanvasGraph> m_Canvases = new Dictionary<string, V5CanvasGraph>(StringComparer.Ordinal);
        readonly Dictionary<string, RoughCutTimelineDto> m_Timelines = new Dictionary<string, RoughCutTimelineDto>(StringComparer.Ordinal);
        Sp01HarnessExecutor m_Executor;

        public V5HarnessKernel()
        {
            OnlineAdapterProvider = DefaultOnlineAdapter;
        }

        public string ActiveProjectId() => !string.IsNullOrEmpty(Sp01Projects.CurrentId) ? Sp01Projects.CurrentId : "legacy";
        public V5CanvasGraph Canvas => CanvasFor(ActiveProjectId());
        public Sp01HarnessExecutor Executor => EnsureExecutor();
        public HarnessState State => EnsureExecutor().State;
        public int UndoCount => EnsureExecutor().State.UndoCount;

        public V5CanvasGraph CanvasFor(string projectId)
        {
            string id = string.IsNullOrEmpty(projectId) ? ActiveProjectId() : projectId;
            if (m_Canvases.TryGetValue(id, out var graph) && graph != null) return graph;
            var loaded = V5CanvasGraph.LoadFromFile(CanvasPath(id));
            if (loaded == null) loaded = new V5CanvasGraph { projectId = id };
            if (string.IsNullOrEmpty(loaded.projectId)) loaded.projectId = id;
            m_Canvases[id] = loaded;
            return loaded;
        }

        public string CurrentVersion(string projectId = null)
        {
            string id = string.IsNullOrEmpty(projectId) ? ActiveProjectId() : projectId;
            return HarnessValidator.Sha256Hex(id + "|" + CanvasFor(id).ToJson(false) + "|" + Vault.Fingerprint(id));
        }

        public RoughCutTimelineDto GetTimeline(string projectId = null)
        {
            string id = string.IsNullOrEmpty(projectId) ? ActiveProjectId() : projectId;
            if (m_Timelines.TryGetValue(id, out var cached)) return cached;
            var loaded = LoadTimelineFile(id);
            m_Timelines[id] = loaded;
            return loaded;
        }

        public bool SetSubjectLocked(string projectId, string subjectId, bool locked)
        {
            string id = string.IsNullOrEmpty(projectId) ? ActiveProjectId() : projectId;
            if (!Vault.SetLocked(id, subjectId, locked)) return false;
            Vault.SaveProject(id);
            State.SetEntityLock(subjectId, locked);
            return true;
        }

        public bool SetNodeLocked(string projectId, string nodeId, bool locked)
        {
            string id = string.IsNullOrEmpty(projectId) ? ActiveProjectId() : projectId;
            var node = CanvasFor(id).FindNode(nodeId);
            if (node == null) return false;
            node.locked = locked;
            SaveCanvas(id);
            State.SetEntityLock(nodeId, locked);
            return true;
        }

        public HarnessReceipt Execute(HarnessRequest req)
        {
            if (req == null) return Fail(null, HarnessErrorCode.INVALID, false, "请求不能为空");
            if (!HarnessValidator.ValidateEnvelope(req, out var valCode, out var valMsg))
                return Fail(req, valCode, false, valMsg);
            if (req.intent != null && !HarnessToolNames.IsV5(req.intent.tool))
                return EnsureExecutor().Execute(req);

            var state = State;
            string activeProj = ActiveProjectId();
            if (!string.Equals(req.projectId, activeProj, StringComparison.Ordinal))
                return Fail(req, HarnessErrorCode.DENIED, false, $"跨项目访问被拒绝：当前={activeProj} 请求={req.projectId}");
            if (state.TryLookupJournal(req.projectId, req.requestId, req.intent, out var cached, out bool conflict))
                return conflict ? Fail(req, HarnessErrorCode.KEY_CONFLICT, false, "同 requestId 参数不一致") : cached;

            string liveVer = CurrentVersion(req.projectId);
            if (!string.Equals(req.baseVersion, liveVer, StringComparison.Ordinal))
                return Fail(req, HarnessErrorCode.STALE, true, "V5 数据版本已变化，请先刷新版本");

            var risk = HarnessToolNames.RiskOf(req.intent.tool);
            if (state.Mode == HarnessMode.Director && (risk == HarnessRisk.L2 || risk == HarnessRisk.L3))
                return Fail(req, HarnessErrorCode.DENIED, false, "专业导演模式下禁止 AI 写入");
            if ((risk == HarnessRisk.L2 || risk == HarnessRisk.L3)
                && !state.ConsumeApproval(req.projectId, req.baseVersion, req.intent))
                return Fail(req, HarnessErrorCode.APPROVAL_REQUIRED, true, "需要人类导演确认本次 V5 修改");

            var receipt = DispatchV5(req, null);
            if (receipt.ok || receipt.error == null || !receipt.error.retryable)
                state.RecordJournal(req.projectId, req.requestId, req.intent, receipt);
            return receipt;
        }

        /// <summary>由 Sp01HarnessExecutor 完成信封/版本/审批校验后转交 V5 内核执行（保持 11 工具统一入口）。</summary>
        public HarnessReceipt DispatchFromExecutor(HarnessRequest req, string observedVer)
        {
            if (req == null || req.intent == null) return Fail(req, HarnessErrorCode.INVALID, false, "请求不能为空");
            return DispatchV5(req, observedVer);
        }

        public async Task<V5KernelOutcome> RunOneSentenceAsync(
            string instruction, string projectId = null, string taskId = null,
            Func<ProposedStep, string, bool> approvalCallback = null, CancellationToken ct = default,
            IHarnessModelAdapter adapterOverride = null)
        {
            var outcome = new V5KernelOutcome();
            string proj = string.IsNullOrEmpty(projectId) ? ActiveProjectId() : projectId;
            outcome.projectId = proj;
            if (string.IsNullOrWhiteSpace(instruction)) { outcome.stoppedReason = "INVALID"; return outcome; }
            if (string.IsNullOrWhiteSpace(taskId))
                taskId = "v5task_" + Guid.NewGuid().ToString("N").Substring(0, 8);

            List<ProposedStep> steps = null;
            IHarnessModelAdapter adapter = adapterOverride;
            if (adapter == null && OnlineAdapterProvider != null)
            {
                try { adapter = OnlineAdapterProvider(); } catch { adapter = null; }
            }
            bool usedOnline = false;
            if (adapter != null)
            {
                try
                {
                    var sceneCtx = ReadSceneSnapshot(proj);
                    var proposed = await adapter.ProposeAsync(instruction, sceneCtx, ct);
                    if (HasKnownSteps(proposed))
                    {
                        steps = proposed;
                        outcome.adapterId = adapter.AdapterId;
                        usedOnline = true;
                    }
                    else
                    {
                        outcome.fallbackToOffline = true;
                        outcome.fallbackReason = "在线模型未返回受支持的工具步骤，已降级离线规则";
                    }
                }
                catch (OperationCanceledException)
                {
                    outcome.stoppedReason = "CANCELLED";
                    return outcome;
                }
                catch (Exception ex)
                {
                    outcome.fallbackToOffline = true;
                    outcome.fallbackReason = "在线模型异常(" + ex.GetType().Name + ")，已透明降级离线规则";
                }
            }
            if (steps == null || steps.Count == 0)
            {
                steps = V5OfflinePlanner.BuildSteps(instruction);
                outcome.adapterId = "offline-rule";
            }

            for (int i = 0; i < steps.Count; i++)
            {
                if (ct.IsCancellationRequested) { outcome.stoppedReason = "CANCELLED"; return outcome; }
                var step = steps[i];
                if (step?.intent == null) continue;
                // 0.2.3/0.3.0：开放全量 11 工具路由（既有 7 导演工具 + 4 V5 工具），不再过滤非 V5 工具。
                if (!HarnessToolNames.IsKnown(step.intent.tool)) continue;

                string ver = HarnessToolNames.IsV5(step.intent.tool)
                    ? CurrentVersion(proj)
                    : EnsureExecutor().CurrentVersion();
                var risk = HarnessToolNames.RiskOf(step.intent.tool);
                if (risk == HarnessRisk.L2 || risk == HarnessRisk.L3)
                {
                    bool approved = approvalCallback != null
                        ? approvalCallback(step, ver)
                        : !(usedOnline && RequireExplicitApprovalForOnline);
                    if (!approved) { outcome.stoppedReason = "APPROVAL_DECLINED"; return outcome; }
                    // 用户显式触发的一句话命令由宿主签发一次性许可（模型/离线规划器无权自批）。
                    State.IssueApproval(proj, ver, step.intent, 1);
                }
                var receipt = Execute(new HarnessRequest
                {
                    protocol = "sf.draft.1",
                    projectId = proj,
                    taskId = taskId,
                    requestId = taskId + "_s" + i,
                    baseVersion = ver,
                    intent = step.intent
                });
                outcome.receipts.Add(receipt);
                if (!receipt.ok) { outcome.stoppedReason = receipt.error != null ? receipt.error.code : "STEP_FAILED"; return outcome; }
                if (receipt.resultData is RoughCutTimelineDto timeline) outcome.timeline = timeline;
            }
            outcome.ok = outcome.receipts.Count > 0;
            if (!outcome.ok && string.IsNullOrEmpty(outcome.stoppedReason)) outcome.stoppedReason = "NO_V5_STEP";
            return outcome;
        }

        public bool UndoLastStep(out string detail) => EnsureExecutor().UndoLastAgentStep(out detail);

        HarnessReceipt DispatchV5(HarnessRequest req, string observedVer)
        {
            switch (req.intent.tool)
            {
                case HarnessToolNames.CanvasPlan: return RunCanvasPlan(req, observedVer);
                case HarnessToolNames.SubjectRegister: return RunSubjectRegister(req, observedVer);
                case HarnessToolNames.MeshParametric: return RunMeshParametric(req, observedVer);
                case HarnessToolNames.TimelineAutoCut: return RunTimelineAutoCut(req, observedVer);
                default: return Fail(req, HarnessErrorCode.INVALID, false, "未知工具");
            }
        }

        HarnessReceipt RunCanvasPlan(HarnessRequest req, string observedVer)
        {
            string proj = req.projectId;
            string instruction = !string.IsNullOrWhiteSpace(req.intent.instruction) ? req.intent.instruction : req.intent.title;
            var a = V5IdeaAnalysis.Analyze(instruction);
            if (!string.IsNullOrWhiteSpace(req.intent.title)) a.title = req.intent.title.Trim();
            var graph = CanvasFor(proj);

            // 锁定预检：只重入/修改已有节点，任何目标锁定即整体拒绝，避免半成品写入。
            if (IsNodeLocked(graph, V5NodeKinds.Idea, a.title) || IsNodeLocked(graph, V5NodeKinds.Script, "剧本纲要")
                || IsNodeLocked(graph, V5NodeKinds.Stage, "参数化场景") || IsNodeLocked(graph, V5NodeKinds.RoughCut, "AI 粗剪草案"))
                return Fail(req, HarnessErrorCode.LOCKED, false, "画布目标节点已锁定，拒绝 AI 改写");
            for (int i = 0; i < a.subjects.Count; i++)
                if (IsNodeLocked(graph, V5NodeKinds.Subject, a.subjects[i].displayName))
                    return Fail(req, HarnessErrorCode.LOCKED, false, "主体节点 " + a.subjects[i].displayName + " 已锁定");
            for (int i = 0; i < a.shots.Count; i++)
                if (IsNodeLocked(graph, V5NodeKinds.CameraShot, a.shots[i].title))
                    return Fail(req, HarnessErrorCode.LOCKED, false, "镜头节点 " + a.shots[i].title + " 已锁定");

            string before = graph.ToJson(false);
            var idea = graph.EnsureNode(V5NodeKinds.Idea, a.title, instruction);
            var script = graph.EnsureNode(V5NodeKinds.Script, "剧本纲要", a.script);
            graph.Connect(idea.id, script.id, "derives");
            for (int i = 0; i < a.subjects.Count; i++)
            {
                var s = a.subjects[i];
                var sn = graph.EnsureNode(V5NodeKinds.Subject, s.displayName, "");
                if (!string.IsNullOrEmpty(s.catalogId) && string.IsNullOrEmpty(sn.assetId)) sn.assetId = s.catalogId;
                graph.Connect(script.id, sn.id, "casts");
            }
            var stage = graph.EnsureNode(V5NodeKinds.Stage, "参数化场景", "");
            graph.Connect(script.id, stage.id, "derives");
            var shotIds = new List<string>();
            for (int i = 0; i < a.shots.Count; i++)
            {
                var shot = a.shots[i];
                var cs = graph.EnsureNode(V5NodeKinds.CameraShot, shot.title, "");
                cs.camera = shot.camera;
                cs.durationSeconds = shot.durationSeconds;
                graph.Connect(script.id, cs.id, "frames");
                graph.Connect(stage.id, cs.id, "stages");
                shotIds.Add(cs.id);
            }
            var rough = graph.EnsureNode(V5NodeKinds.RoughCut, "AI 粗剪草案", "");
            rough.body = a.rhythm + " · " + a.targetDurationSeconds.ToString("0.#") + "s";
            for (int i = 0; i < shotIds.Count; i++) graph.Connect(shotIds[i], rough.id, "cuts");

            SaveCanvas(proj);
            PushUndo(req, "v5:canvas:" + proj, () => RestoreCanvas(proj, before));
            return Ok(req, observedVer ?? CurrentVersion(proj), graph);
        }

        HarnessReceipt RunSubjectRegister(HarnessRequest req, string observedVer)
        {
            string proj = req.projectId;
            string name = (req.intent.title ?? "").Trim();
            string kind = V5SubjectKinds.Normalize(req.intent.subjectKind);
            string assetId = req.intent.assetId ?? "";
            Sp01AssetEntry asset = null;
            if (!string.IsNullOrEmpty(assetId))
            {
                asset = Sp01AssetCatalog.Find(assetId) ?? Sp01AssetCatalog.FindBySource(assetId);
                if (asset == null) return Fail(req, HarnessErrorCode.NOT_FOUND, false, "资产目录中找不到 " + assetId);
                if (string.IsNullOrWhiteSpace(req.intent.subjectKind)) kind = V5SubjectKinds.FromCatalog(asset);
            }
            if (name.Length == 0 && asset != null) name = asset.displayName;
            if (name.Length == 0) return Fail(req, HarnessErrorCode.INVALID, false, "主体名称为空");

            var existing = FindSubject(proj, req.intent.subjectId, kind, name);
            string lockTarget = existing != null ? existing.id : req.intent.subjectId;
            if (existing != null && existing.locked)
                return Fail(req, HarnessErrorCode.LOCKED, false, "主体 " + existing.id + " 已锁定");
            if (!string.IsNullOrEmpty(lockTarget) && State.IsEntityLocked(lockTarget))
                return Fail(req, HarnessErrorCode.LOCKED, false, "主体 " + lockTarget + " 已锁定");

            var graph = CanvasFor(proj);
            var subjectNode = graph.FindByKindAndTitle(V5NodeKinds.Subject, name);
            if (subjectNode != null && (subjectNode.locked || State.IsEntityLocked(subjectNode.id)))
                return Fail(req, HarnessErrorCode.LOCKED, false, "主体画布节点已锁定");

            string beforeVault = Vault.ExportProjectJson(proj);
            string beforeCanvas = graph.ToJson(false);
            var draft = new V5SubjectEntry
            {
                id = req.intent.subjectId ?? "",
                displayName = name,
                kind = kind,
                paletteHex = req.intent.paletteHex,
                catalogId = asset != null ? asset.id : "",
                sourceKind = asset != null ? asset.sourceKind : (kind == V5SubjectKinds.Palette ? "palette" : "generated"),
                sourceKey = asset != null ? asset.sourceKey : "",
                style = asset != null ? asset.style : (kind == V5SubjectKinds.Palette ? "色板" : "写实"),
                group = asset != null ? asset.group : (kind == V5SubjectKinds.Palette ? "配色" : "道具"),
                realHeightMeters = asset != null && asset.sandboxHeight > 0f ? asset.sandboxHeight : (kind == V5SubjectKinds.Palette ? 0f : 0.2f),
                sandboxHeight = asset != null && asset.sandboxHeight > 0f ? asset.sandboxHeight : (kind == V5SubjectKinds.Palette ? 0f : 0.1f),
                note = asset != null ? "桥接 Sp01AssetCatalog" : ""
            };
            if (!Vault.TryRegister(proj, draft, out var saved, out string deny))
                return deny.Contains("锁定") ? Fail(req, HarnessErrorCode.LOCKED, false, deny) : Fail(req, HarnessErrorCode.INVALID, false, deny);

            if (subjectNode == null)
            {
                var allSubjectNodes = graph.NodesOfKind(V5NodeKinds.Subject);
                for (int i = 0; i < allSubjectNodes.Count; i++)
                    if (allSubjectNodes[i].subjectId == saved.id) { subjectNode = allSubjectNodes[i]; break; }
            }
            if (subjectNode == null) subjectNode = graph.AddNode(V5NodeKinds.Subject, saved.displayName, "");
            subjectNode.subjectId = saved.id;
            if (!string.IsNullOrEmpty(saved.catalogId)) subjectNode.assetId = saved.catalogId;
            var script = graph.FindByKindAndTitle(V5NodeKinds.Script, "剧本纲要");
            if (script == null)
            {
                var scripts = graph.NodesOfKind(V5NodeKinds.Script);
                if (scripts.Count > 0) script = scripts[0];
            }
            if (script != null) graph.Connect(script.id, subjectNode.id, "casts");
            Vault.AddReference(proj, saved.id, "canvasNode", subjectNode.id, subjectNode.kind);

            Vault.SaveProject(proj);
            SaveCanvas(proj);
            PushUndo(req, "v5:subject:" + saved.id, () =>
            {
                Vault.RestoreProjectJson(proj, beforeVault);
                RestoreCanvas(proj, beforeCanvas);
            });
            return Ok(req, observedVer ?? CurrentVersion(proj), saved);
        }

        HarnessReceipt RunMeshParametric(HarnessRequest req, string observedVer)
        {
            string proj = req.projectId;
            V5ParametricSpec spec;
            try
            {
                spec = string.IsNullOrWhiteSpace(req.intent.payloadJson)
                    ? new V5ParametricSpec()
                    : JsonUtility.FromJson<V5ParametricSpec>(req.intent.payloadJson);
            }
            catch { return Fail(req, HarnessErrorCode.INVALID, false, "payloadJson 无法解析为参数化建模规格"); }
            var result = V5ParametricMeshCore.Build(spec);
            if (result == null || !result.finite || result.vertexCount <= 0 || result.triangleCount <= 0)
                return Fail(req, HarnessErrorCode.VERIFY_FAILED, false, "参数化网格生成校验未通过");

            var graph = CanvasFor(proj);
            var stage = !string.IsNullOrEmpty(req.intent.nodeId) ? graph.FindNode(req.intent.nodeId) : null;
            if (stage == null)
            {
                var stages = graph.NodesOfKind(V5NodeKinds.Stage);
                if (stages.Count > 0) stage = stages[0];
            }
            if (stage != null && (stage.locked || State.IsEntityLocked(stage.id)))
                return Fail(req, HarnessErrorCode.LOCKED, false, "舞台节点已锁定");

            string beforeCanvas = graph.ToJson(false);
            if (stage == null) stage = graph.EnsureNode(V5NodeKinds.Stage, "参数化场景", "");
            stage.resultRef = result.meshId;
            stage.assetId = result.primitive;
            stage.body = "v=" + result.vertexCount + " t=" + result.triangleCount + " bevel=" + spec.bevel.ToString("0.###");
            SaveCanvas(proj);
            PushUndo(req, "v5:mesh:" + result.meshId, () => RestoreCanvas(proj, beforeCanvas));
            return Ok(req, observedVer ?? CurrentVersion(proj), result);
        }

        /// <summary>0.2.2：当前项目是否已有真实拍下并落盘的 Take（SC01-S*/rev*.json，含表演关键帧）。</summary>
        public static bool HasProjectTakes() => CollectProjectTakes().Count > 0;

        /// <summary>0.2.4：只读收集当前项目真实 Take。
        /// 版本选择语义：优先按 Sp01Sequence 中用户明确选中的 Take（0=最新，1=上一条…）逐段解析；
        /// 没有序列时才回退到 A/B 各自最新一条。只读，不写盘、不删除也不覆盖任何历史 revision。</summary>
        static List<V5ShotInput> CollectProjectTakes()
        {
            var shots = new List<V5ShotInput>();
            string folder = Sp01Root.SaveDirOverride;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return shots;

            // 与 Sp01ShotRig.LoadShot 相同的排序口径：按写入时间倒序、同名按文件名倒序。
            var ordered = new List<ShotPassportDto>();
            var files = new DirectoryInfo(folder).EnumerateDirectories("SC01-S*")
                .Where(dir => System.Text.RegularExpressions.Regex.IsMatch(dir.Name, @"^SC01-S[0-9]+$"))
                .SelectMany(dir => dir.EnumerateFiles("rev*.json"))
                .Where(file => System.Text.RegularExpressions.Regex.IsMatch(file.Name, @"^rev[0-9]{3,}\.json$"))
                .OrderByDescending(file => file.LastWriteTimeUtc).ThenByDescending(file => file.Name);
            foreach (var file in files)
            {
                ShotPassportDto dto;
                try { dto = ShotPassportStore.Load(file.FullName); }
                catch { continue; }
                if (dto == null || dto.cameraTrajectory == null) continue;
                if (dto.cameraTrajectory.duration <= 0.05f) continue;
                bool hasActor = dto.actorTake != null && dto.actorTake.keyframes != null && dto.actorTake.keyframes.Count > 0;
                if (!hasActor) continue;
                ordered.Add(dto);
            }
            if (ordered.Count == 0) return shots;

            var byCam = new Dictionary<string, List<ShotPassportDto>>(StringComparer.Ordinal);
            for (int i = 0; i < ordered.Count; i++)
            {
                var dto = ordered[i];
                string cam = dto.cameraId == Sp01ShotRig.CameraIdB || dto.cameraId == "B" ? "B"
                    : (dto.cameraId == Sp01ShotRig.CameraIdA || string.IsNullOrEmpty(dto.cameraId) || dto.cameraId == "A" ? "A" : dto.cameraId);
                if (!byCam.TryGetValue(cam, out var list)) { list = new List<ShotPassportDto>(); byCam[cam] = list; }
                list.Add(dto);
            }

            var picks = new List<KeyValuePair<string, int>>();
            var seq = Sp01Sequence.Load();
            if (seq.segments != null && seq.segments.Count > 0)
            {
                for (int i = 0; i < seq.segments.Count; i++)
                {
                    var seg = seq.segments[i];
                    if (seg == null || string.IsNullOrEmpty(seg.cam)) continue;
                    picks.Add(new KeyValuePair<string, int>(seg.cam, Mathf.Max(0, seg.take)));
                }
            }
            if (picks.Count == 0)
            {
                picks.Add(new KeyValuePair<string, int>("A", 0));
                picks.Add(new KeyValuePair<string, int>("B", 0));
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < picks.Count; i++)
            {
                if (!byCam.TryGetValue(picks[i].Key, out var list) || list.Count == 0) continue;
                var dto = list[Mathf.Clamp(picks[i].Value, 0, list.Count - 1)];
                string cam = picks[i].Key == "B" || picks[i].Key == "A" ? picks[i].Key : dto.cameraId;
                string key = dto.shot_id + "|" + cam + "|r" + dto.revision;
                if (!seen.Add(key)) continue;
                string subject = dto.actors != null && dto.actors.Count > 0 && dto.actors[0] != null ? dto.actors[0].id : "";
                shots.Add(new V5ShotInput
                {
                    shotId = key,
                    title = dto.shot_id + " · " + cam + " 机 · r" + dto.revision,
                    camera = cam,
                    durationSeconds = dto.cameraTrajectory.duration,
                    sourceIn = 0f,
                    subjectId = subject ?? "",
                    subtitle = string.IsNullOrEmpty(dto.intent) ? "" : dto.intent
                });
            }
            return shots;
        }

        HarnessReceipt RunTimelineAutoCut(HarnessRequest req, string observedVer)
        {
            string proj = req.projectId;
            var graph = CanvasFor(proj);
            var roughNodes = graph.NodesOfKind(V5NodeKinds.RoughCut);
            var rough = roughNodes.Count > 0 ? roughNodes[0] : null;
            if (rough != null && (rough.locked || State.IsEntityLocked(rough.id)))
                return Fail(req, HarnessErrorCode.LOCKED, false, "粗剪节点已锁定");

            // 0.2.2：真实拍摄的 Take 优先；没有真实 Take 时才退回画布 CameraShot 节点（保留既有示例/测试）。
            var realTakes = CollectProjectTakes();
            var shots = new List<V5ShotInput>();
            if (realTakes.Count > 0)
            {
                shots.AddRange(realTakes);
            }
            else
            {
                var shotNodes = graph.NodesOfKind(V5NodeKinds.CameraShot);
                if (shotNodes.Count == 0)
                    return Fail(req, HarnessErrorCode.INVALID, false, "画布中没有 CameraShot 节点，无法自动粗剪");
                shotNodes.Sort((x, y) => x.order.CompareTo(y.order));
                for (int i = 0; i < shotNodes.Count; i++)
                {
                    var cs = shotNodes[i];
                    shots.Add(new V5ShotInput
                    {
                        shotId = cs.id,
                        title = cs.title,
                        camera = string.IsNullOrEmpty(cs.camera) ? "A" : cs.camera,
                        durationSeconds = cs.durationSeconds > 0.01f ? cs.durationSeconds : 4f,
                        sourceIn = 0f,
                        subjectId = cs.subjectId ?? "",
                        subtitle = cs.body ?? ""
                    });
                }
            }
            string rhythm = string.IsNullOrWhiteSpace(req.intent.rhythm) ? "Balanced" : req.intent.rhythm;
            float target = req.intent.targetDurationSeconds > 0f ? req.intent.targetDurationSeconds : 12f;
            if (realTakes.Count > 0)
            {
                float total = 0f;
                for (int i = 0; i < realTakes.Count; i++) total += realTakes[i].durationSeconds;
                target = Mathf.Max(target, total);
            }
            var timeline = V5AutoCutEngine.Build(proj, shots, rhythm, target);
            if (timeline == null || timeline.VideoTrack == null || timeline.VideoTrack.clips.Count == 0)
                return Fail(req, HarnessErrorCode.VERIFY_FAILED, false, "粗剪草案为空");

            string beforeCanvas = graph.ToJson(false);
            string prevTimelineJson = "";
            var prevTimeline = GetTimeline(proj);
            if (prevTimeline != null) prevTimelineJson = JsonUtility.ToJson(prevTimeline);
            if (rough == null) rough = graph.EnsureNode(V5NodeKinds.RoughCut, "AI 粗剪草案", "");
            rough.resultRef = timeline.timelineId;
            rough.body = timeline.rhythm + " · " + timeline.durationSeconds.ToString("0.##") + "s · clips="
                         + timeline.VideoTrack.clips.Count;
            SaveCanvas(proj);
            SaveTimeline(proj, timeline);
            PushUndo(req, "v5:timeline:" + proj, () =>
            {
                RestoreCanvas(proj, beforeCanvas);
                var restored = string.IsNullOrEmpty(prevTimelineJson)
                    ? null : JsonUtility.FromJson<RoughCutTimelineDto>(prevTimelineJson);
                SaveTimeline(proj, restored);
            });
            return Ok(req, observedVer ?? CurrentVersion(proj), timeline);
        }

        void PushUndo(HarnessRequest req, string targetId, Action undoAction)
        {
            EnsureExecutor().State.PushUndo(new HarnessUndoStep
            {
                requestId = req != null ? req.requestId : "",
                tool = req != null && req.intent != null ? req.intent.tool : "",
                targetId = targetId,
                expectedVersionAfterAgent = "",
                undoAction = undoAction
            });
        }

        Sp01HarnessExecutor EnsureExecutor()
        {
            bool sceneAlive = UnityEngine.Object.FindAnyObjectByType<Sp01Performance>() != null
                || UnityEngine.Object.FindAnyObjectByType<Sp01ShotRig>() != null
                || UnityEngine.Object.FindAnyObjectByType<Sp01TakeDirector>() != null;
            if (sceneAlive) { m_Executor = Sp01HarnessExecutor.Shared; return m_Executor; }
            // EditMode/空场景：缓存独占实例，避免 Sp01HarnessExecutor.Shared 因 Alive=false 每次重建丢状态。
            if (m_Executor == null) m_Executor = new Sp01HarnessExecutor();
            return m_Executor;
        }

        static IHarnessModelAdapter DefaultOnlineAdapter()
        {
            try
            {
                var cfg = DeepSeekConfig.Load();
                if (cfg == null || !cfg.IsConfigured) return null;
                return new OpenAiCompatibleToolAdapter(cfg.Endpoint, cfg.Model, () => cfg.ApiKey);
            }
            catch { return null; }
        }

        /// <summary>向在线模型提供真实片场上下文（不再传空 SceneReadDataDto）。</summary>
        public SceneReadDataDto ReadSceneSnapshot(string projectId)
        {
            var r = Execute(new HarnessRequest
            {
                protocol = "sf.draft.1",
                projectId = string.IsNullOrEmpty(projectId) ? ActiveProjectId() : projectId,
                taskId = "v5_ctx",
                requestId = "v5_ctx_" + Guid.NewGuid().ToString("N").Substring(0, 6),
                intent = new HarnessIntent { tool = HarnessToolNames.SceneRead }
            });
            return r != null && r.ok && r.resultData is SceneReadDataDto dto ? dto : new SceneReadDataDto();
        }

        static bool HasKnownSteps(List<ProposedStep> steps)
        {
            if (steps == null) return false;
            for (int i = 0; i < steps.Count; i++)
                if (steps[i]?.intent != null && HarnessToolNames.IsKnown(steps[i].intent.tool)) return true;
            return false;
        }

        V5SubjectEntry FindSubject(string projectId, string subjectId, string kind, string name)
        {
            if (!string.IsNullOrEmpty(subjectId))
            {
                var byId = Vault.Find(projectId, subjectId);
                if (byId != null) return byId;
            }
            var list = Vault.ListProject(projectId);
            for (int i = 0; i < list.Count; i++)
                if (list[i].kind == kind && string.Equals(list[i].displayName, name, StringComparison.OrdinalIgnoreCase))
                    return list[i];
            return null;
        }

        bool IsNodeLocked(V5CanvasGraph graph, string kind, string title)
        {
            var node = graph.FindByKindAndTitle(kind, title);
            return node != null && (node.locked || State.IsEntityLocked(node.id));
        }

        static string CanvasPath(string projectId) =>
            Path.Combine(V5SubjectVault.ProjectDirectory(projectId), "canvas_graph.json");

        static string TimelinePath(string projectId) =>
            Path.Combine(V5SubjectVault.ProjectDirectory(projectId), "roughcut_timeline.json");

        void SaveCanvas(string projectId)
        {
            CanvasFor(projectId).SaveToFile(CanvasPath(projectId));
        }

        void RestoreCanvas(string projectId, string json)
        {
            var graph = V5CanvasGraph.FromJson(json) ?? new V5CanvasGraph { projectId = projectId };
            if (string.IsNullOrEmpty(graph.projectId)) graph.projectId = projectId;
            m_Canvases[projectId] = graph;
            SaveCanvas(projectId);
        }

        void SaveTimeline(string projectId, RoughCutTimelineDto timeline)
        {
            m_Timelines[projectId] = timeline;
            string path = TimelinePath(projectId);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, timeline != null ? JsonUtility.ToJson(timeline, true) : "{}", Encoding.UTF8);
        }

        RoughCutTimelineDto LoadTimelineFile(string projectId)
        {
            try
            {
                string path = TimelinePath(projectId);
                if (!File.Exists(path)) return null;
                var dto = JsonUtility.FromJson<RoughCutTimelineDto>(File.ReadAllText(path, Encoding.UTF8));
                return dto != null && !string.IsNullOrEmpty(dto.timelineId) ? dto : null;
            }
            catch { return null; }
        }

        static HarnessReceipt Ok(HarnessRequest req, string observedVer, object data) => new HarnessReceipt
        {
            protocol = "sf.draft.1",
            projectId = req.projectId,
            taskId = req.taskId,
            requestId = req.requestId,
            baseVersion = req.baseVersion,
            ok = true,
            observedVersion = observedVer,
            resultData = data
        };

        static HarnessReceipt Fail(HarnessRequest req, HarnessErrorCode code, bool retryable, string msg) => new HarnessReceipt
        {
            protocol = "sf.draft.1",
            projectId = req?.projectId ?? "",
            taskId = req?.taskId ?? "",
            requestId = req?.requestId ?? "",
            baseVersion = req?.baseVersion ?? "",
            ok = false,
            error = new HarnessErrorDto
            {
                tool = req?.intent?.tool ?? "",
                code = code.ToString(),
                retryable = retryable,
                message = msg ?? ""
            }
        };
    }
}
