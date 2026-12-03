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

        public async void AnalyzeScript(string rawScript) => await AnalyzeScriptAsync(rawScript);

        /// <summary>串联「剧本拆解 → 场景道具落场」一键后台流，避免客户分步手动触发。</summary>
        public async Task<string> AnalyzeAndAssembleAsync(string rawScript, System.Threading.CancellationToken ct = default)
        {
            string analysisStatus = await AnalyzeScriptAsync(rawScript);
            if (ct.IsCancellationRequested) return LastStatus = "已取消生成";
            if (string.IsNullOrWhiteSpace(rawScript) || analysisStatus.StartsWith("拆解未完成"))
                return analysisStatus;
            string propStatus = await GenerateOrSpawnScenePropAsync(ScenePrompt);
            if (ct.IsCancellationRequested) return LastStatus = "已取消生成";
            return LastStatus = $"{analysisStatus} · {propStatus}";
        }

        public async Task<string> AnalyzeScriptAsync(string rawScript)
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
                var cfg = DeepSeekConfig.Load();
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

        public async Task<string> GenerateOrSpawnScenePropAsync(string propPrompt)
        {
            string query = string.IsNullOrWhiteSpace(propPrompt) ? ScenePrompt : propPrompt.Trim();
            var tripo = LocalAiConfig.LoadTripo();
            if (tripo == null || !tripo.IsConfigured)
            {
                LastStatus = SpawnFallbackProp(query)
                    ? "已从本地道具库加入道具" : "没有可用道具，请检查建景服务设置";
                return LastStatus;
            }

            try
            {
                LastStatus = "正在生成 3D 道具…";
                string fileName = $"ShotFieldTripo_{DateTime.Now:yyyyMMdd_HHmmssfff}.glb";
                string localDirectory = Path.Combine(Application.persistentDataPath, "TripoModels");
                var adapter = new TripoModelAdapter(tripo);
                var result = await adapter.GenerateModelAsync(query, fileName, localDirectory);
                if (!result.HasAsset) throw new InvalidDataException("生成结果没有本地 GLB");

                LastStatus = "3D 道具已生成，正在导入片场…";
                var model = ImportGeneratedModel(result.localModelPath);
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
        }

        private static GameObject ImportGeneratedModel(string glbPath)
        {
            Transform table = null;
            var transforms = UnityEngine.Object.FindObjectsByType<Transform>(UnityEngine.FindObjectsInactive.Include);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] == null || transforms[i].name != "CoffeeTable") continue;
                table = transforms[i];
                break;
            }
            var parent = table != null ? table : GameObject.Find("TabletopAnchor")?.transform;
            float top = table != null
                ? table.GetComponentInChildren<Renderer>()?.bounds.max.y ?? table.transform.position.y + 0.5f
                : 0.9f;
            var position = table != null
                ? new Vector3(table.transform.position.x, top + 0.01f, table.transform.position.z)
                : new Vector3(0f, top, 1.2f);
            return RuntimeGltfImporter.Import(glbPath, parent, position, 0.35f, "tripo_generated");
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
