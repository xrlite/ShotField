using System;
using System.IO;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Threading.Tasks;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 剧本结构化拆解（时间 / 地点 / 人物 / 道具提示词）与 AI 3D 建景落场桥接器。
    /// 有 Tripo 3D 密钥时走真实在线生成与 GLTF 运行时导入；无密钥时回退本地预设道具落场。
    /// </summary>
    public sealed class AiSceneAssemblerBridge : MonoBehaviour
    {
        public string TimeSlot { get; private set; } = "日 / 室内";
        public string Location { get; private set; } = "工作室";
        public string CharactersSummary { get; private set; } = "主角、对手戏演员";
        public string ScenePrompt { get; private set; } = "minimalist film studio interior with warm key light and table props";
        public string LastStatus { get; private set; } = "等待拆解剧本";
        public bool IsAnalyzing { get; private set; }
        private int _analysisVersion;
        private string _propPrompt = "";
        private bool _generatingProp;

        public async void AnalyzeScript(string rawScript) => await AnalyzeScriptAsync(rawScript);

        /// <summary>串联「剧本拆解 → 场景道具落场」一键后台流，避免客户分步手动触发。</summary>
        public async Task<string> AnalyzeAndAssembleAsync(string rawScript, System.Threading.CancellationToken ct = default)
        {
            string analysisStatus = await AnalyzeScriptAsync(rawScript);
            if (ct.IsCancellationRequested) return LastStatus = "已取消生成";
            if (string.IsNullOrWhiteSpace(rawScript) || analysisStatus.StartsWith("拆解未完成"))
                return analysisStatus;
            string propStatus = await GenerateOrSpawnScenePropAsync(null);
            if (ct.IsCancellationRequested) return LastStatus = "已取消生成";
            return LastStatus = $"{analysisStatus} · {propStatus}";
        }

        public async Task<string> AnalyzeScriptAsync(string rawScript, bool localOnly = false)
        {
            if (string.IsNullOrWhiteSpace(rawScript))
            {
                LastStatus = "剧本文本为空";
                return LastStatus;
            }
            int version = ++_analysisVersion;
            IsAnalyzing = true;
            LastStatus = "正在拆解剧本…";
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var cfg = localOnly ? null : DeepSeekConfig.Load();
                bool useLocal = cfg == null || !cfg.IsConfigured;
                var parser = new AiScriptParser { IsOfflineMock = useLocal };
                var res = await parser.BuildProposalAsync(rawScript);
                if (version != _analysisVersion) return "已使用最新剧本重新拆解";
                TimeSlot = res.scope == SpaceScope.GrandScene ? "宏大外景" : "室内戏";
                Location = res.scenes != null && res.scenes.Count > 0 && !string.IsNullOrEmpty(res.scenes[0].title)
                    ? res.scenes[0].title
                    : (string.IsNullOrEmpty(res.projectTitle) ? "创意片场" : res.projectTitle);
                CharactersSummary = FormatCharacters(res);
                ScenePrompt = $"{Location}, {TimeSlot}, {CharactersSummary}";
                _propPrompt = res.props?.Find(prop => prop != null && !string.IsNullOrWhiteSpace(prop.name))?.name ?? "";
                LastStatus = (useLocal ? "本地拆解 · " : "") + AiProductionCoordinator.ApplyProposal(res, rawScript);
                WelcomeHubProjectState.SaveProjectMetadata(rawScript, WelcomeHubProjectState.IsNonInteriorScope);
                int shotCount = res?.shots != null ? res.shots.Count : 0;
                int characterCount = res?.characters != null ? res.characters.Count : 0;
                int propCount = res?.props != null ? res.props.Count : 0;
                stopwatch.Stop();
                Debug.Log($"[AiSceneAssembler] analysis stats shots={shotCount} characters={characterCount} props={propCount} elapsedMs={stopwatch.ElapsedMilliseconds}");
                Debug.Log($"[AiSceneAssembler] {LastStatus}");
                return LastStatus;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AiSceneAssembler] Analysis failed: {ex.GetType().Name}");
                LastStatus = version == _analysisVersion ? "拆解未完成，请检查剧本或连接后重试" : "已使用最新剧本重新拆解";
                return LastStatus;
            }
            finally
            {
                if (version == _analysisVersion) IsAnalyzing = false;
            }
        }

        private static string FormatCharacters(ProposalContractDto res)
        {
            if (res?.characters == null || res.characters.Count == 0) return "未指定角色";
            int count = Mathf.Min(res.characters.Count, 3);
            var names = new string[count];
            for (int i = 0; i < count; i++) names[i] = res.characters[i]?.name ?? $"角色{i + 1}";
            return string.Join("、", names);
        }

        public async Task<string> GenerateOrSpawnScenePropAsync(string propPrompt, bool localOnly = false)
        {
            if (_generatingProp) return "正在准备上一件道具";
            string query = string.IsNullOrWhiteSpace(propPrompt) ? _propPrompt : propPrompt.Trim();
            if (string.IsNullOrWhiteSpace(query))
                return _analysisVersion > 0 && !LastStatus.StartsWith("拆解未完成")
                    ? "提案尚未指定道具，请在片场手动摆放"
                    : "先拆解剧本，确认要准备哪件道具";
            var tripo = localOnly ? null : LocalAiConfig.LoadTripo();
            if (tripo == null || !tripo.IsConfigured)
            {
                LastStatus = SpawnFallbackProp(query)
                    ? "已从本地道具库加入道具" : "没有可用道具，请检查建景服务设置";
                return LastStatus;
            }

            try
            {
                _generatingProp = true;
                LastStatus = "正在生成 3D 道具…";
                string fileName = $"ShotFieldTripo_{DateTime.Now:yyyyMMdd_HHmmssfff}.glb";
                string localDirectory = Path.Combine(Application.persistentDataPath, "TripoModels");
                var adapter = new TripoModelAdapter(tripo);
                var result = await adapter.GenerateModelAsync(
                    $"Single prop: {query}. Isolated object, level base, no surrounding scene.", fileName, localDirectory);
                if (!result.HasAsset) throw new InvalidDataException("生成结果没有本地 GLB");

                LastStatus = "3D 道具已生成，正在导入片场…";
                var model = ImportGeneratedModel(result.localModelPath, query);
                LastStatus = "已将生成的道具放入片场";
                Debug.Log("[AiSceneAssembler] " + LastStatus + " object=" + model.name);
                return LastStatus;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AiSceneAssembler] Prop generation failed: {ex.GetType().Name}");
                LastStatus = "道具生成失败，请检查建景服务后重试";
                return LastStatus;
            }
            finally { _generatingProp = false; }
        }

        public static GameObject ImportGeneratedModel(string glbPath, string propName)
        {
            Transform table = null;
            var director = FindAnyObjectByType<TabletopDirector>();
            var stage = director != null ? director.sceneRoot1to1 : null;
            var transforms = stage != null ? stage.GetComponentsInChildren<Transform>(!stage.gameObject.activeInHierarchy) :
                FindObjectsByType<Transform>();
            foreach (var item in transforms)
            {
                if (item.name != "CoffeeTable" || !item.gameObject.activeSelf) continue;
                table = item;
                break;
            }
            var renderer = table != null ? table.GetComponentInChildren<Renderer>(true) : null;
            var position = renderer != null
                ? new Vector3(renderer.bounds.center.x, renderer.bounds.max.y + 0.001f, renderer.bounds.center.z)
                : new Vector3(0f, 0.9f, 1.2f);
            bool cup = !string.IsNullOrEmpty(propName) &&
                (propName.Contains("杯") || propName.IndexOf("cup", StringComparison.OrdinalIgnoreCase) >= 0);
            return RuntimeGltfImporter.Import(glbPath, table != null ? table : stage, position,
                cup ? 0.075f : 0.35f, "tripo_generated");
        }

        private static bool SpawnFallbackProp(string query)
        {
            var browser = FindAnyObjectByType<PropBrowserUI>();
            if (browser == null || browser.bindings == null || browser.bindings.Count == 0) return false;
            string chosenId = browser.bindings[0].propId;
            string displayLabel = "核心道具";
            foreach (var b in browser.bindings)
            {
                if (b == null || string.IsNullOrEmpty(b.propId)) continue;
                if (!string.IsNullOrEmpty(query) && (query.Contains(b.displayName) || query.IndexOf(b.propId, StringComparison.OrdinalIgnoreCase) >= 0))
                { chosenId = b.propId; displayLabel = b.displayName; break; }
            }
            if (!string.IsNullOrEmpty(query) && query.Contains("钥匙")) displayLabel = "钥匙（关键道具）";
            var spawned = browser.SpawnProp(chosenId);
            var marker = spawned != null ? spawned.GetComponentInChildren<SemanticMarker>(true) : null;
            if (marker != null && !string.IsNullOrEmpty(displayLabel)) marker.displayName = displayLabel;
            return spawned != null;
        }
    }
}
