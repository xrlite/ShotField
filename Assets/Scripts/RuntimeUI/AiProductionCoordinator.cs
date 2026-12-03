using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// AI 后台制片协调器：把 ProposalContractDto 真正落到活态沙盘、角色、语义灰盒道具、
    /// 五轨时间轴与镜头库，解决“拆解剧本只出一段文字、前台无变化”的断层。
    /// </summary>
    public static class AiProductionCoordinator
    {
        private const string GrayboxRootName = "AiProposalGrayboxProps";

        public static string ApplyProposal(ProposalContractDto proposal, string rawScript)
        {
            if (proposal == null) return "未收到有效剧本结构";

            var composer = Object.FindAnyObjectByType<TabletopSetComposer>(FindObjectsInactive.Include);
            var scope = ResolveScope(proposal, rawScript);
            if (composer != null)
            {
                int charCount = proposal.characters != null && proposal.characters.Count > 0
                    ? Mathf.Clamp(proposal.characters.Count, 1, 6)
                    : 2;
                composer.SetRequestedActorCount(charCount);
                SpawnSemanticProps(composer.transform, proposal.props);
            }
            WelcomeHubProjectState.SetScope(scope);

            SyncTimelineAndShots(proposal, scope);
            string title = string.IsNullOrEmpty(proposal.projectTitle) ? "未命名场次" : proposal.projectTitle;
            int shots = proposal.shots?.Count ?? 0;
            int chars = proposal.characters?.Count ?? 0;
            string rationale = string.IsNullOrEmpty(proposal.modeRationale)
                ? "导演A：按场次拆出建立、动作与特写三镜。\n导演B：人物与道具与原文一致。"
                : proposal.modeRationale;
            ScriptCompareSidePanel.SetReviewSummary($"《{title}》\n{rationale}");
            return $"《{title}》已拆解：{shots} 镜 · {chars} 名角色 · {ScopeLabel(scope)}";
        }

        private static TabletopScope ResolveScope(ProposalContractDto proposal, string rawScript)
        {
            string hint = $"{proposal.scope} {proposal.projectTitle} {rawScript}";
            if (proposal.scenes != null)
                for (int i = 0; i < proposal.scenes.Count; i++)
                    hint += $" {proposal.scenes[i]?.title} {proposal.scenes[i]?.description}";
            return TabletopScopeDetector.Detect(hint);
        }

        private static string ScopeLabel(TabletopScope scope) => scope switch
        {
            TabletopScope.Interior => "室内片场",
            TabletopScope.Street => "城市街道",
            TabletopScope.Space => "太空科幻",
            TabletopScope.Cloud => "云海仙侠",
            _ => "通用沙盘"
        };

        private static void SpawnSemanticProps(Transform composerTransform, List<ProposalPropDto> props)
        {
            var director = Object.FindAnyObjectByType<TabletopDirector>(FindObjectsInactive.Include);
            Transform root = director != null && director.tabletopProxyRoot != null
                ? director.tabletopProxyRoot
                : composerTransform;
            if (root == null) return;

            var old = root.Find(GrayboxRootName);
            if (old != null) Object.Destroy(old.gameObject);
            if (props == null || props.Count == 0) return;

            var group = new GameObject(GrayboxRootName);
            group.transform.SetParent(root, false);
            group.transform.localPosition = new Vector3(TabletopSetComposer.GridCenterX, 0.08f, TabletopSetComposer.GridCenterZ);

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            int count = Mathf.Min(props.Count, 6);
            for (int i = 0; i < count; i++)
            {
                var p = props[i];
                if (p == null || string.IsNullOrEmpty(p.name)) continue;
                float angle = i * (Mathf.PI * 2f / Mathf.Max(1, count));
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = $"Prop_{p.name}";
                box.transform.SetParent(group.transform, false);
                box.transform.localPosition = new Vector3(Mathf.Cos(angle) * 0.95f, 0.10f, Mathf.Sin(angle) * 0.95f);
                box.transform.localScale = new Vector3(0.22f, 0.20f, 0.22f);
                var col = box.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);
                var r = box.GetComponent<Renderer>();
                if (r != null && shader != null)
                {
                    var mat = new Material(shader);
                    Color c = p.reuse == ReuseStrategy.Tripo ? new Color32(201, 169, 97, 255) : new Color32(110, 115, 122, 255);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                    else mat.color = c;
                    r.sharedMaterial = mat;
                }
            }
        }

        private static void SyncTimelineAndShots(ProposalContractDto proposal, TabletopScope scope)
        {
            if (proposal.shots == null || proposal.shots.Count == 0) return;
            var chain = new TimelineChainModel();

            for (int i = 0; i < proposal.shots.Count; i++)
            {
                var s = proposal.shots[i];
                if (s == null) continue;
                string shotId = string.IsNullOrEmpty(s.shotId) ? $"SH_{i + 1:00}" : s.shotId;
                var camClip = new TimelineClipDto
                {
                    clipId = $"cam_{shotId}_{i}",
                    shotId = shotId,
                    // 机位建议来源改为 AI 提案（风格→预设），不再按镜头序号硬取 0/1/2。
                    cameraPresetId = AiShotFraming.PresetIdFor(AiShotFraming.SuggestionStyle(proposal, i)),
                    primaryLayer = TimelineTrackLayer.Camera,
                    durationSeconds = 5.0f,
                    intent = s.summary ?? ""
                };
                camClip.BindProbe(TimelineTrackLayer.Camera, shotId, Vector3.zero, true);
                chain.Add(camClip);
            }

            if (proposal.characters != null && proposal.characters.Count > 0)
            {
                var c0 = proposal.characters[0];
                chain.Add(new TimelineClipDto
                {
                    clipId = "actor_lead_0",
                    shotId = c0.name ?? "主角",
                    actorId = c0.name ?? "主角",
                    primaryLayer = TimelineTrackLayer.Actor,
                    durationSeconds = 6.0f,
                    intent = "角色调度"
                });
            }

            if (proposal.props != null && proposal.props.Count > 0)
            {
                chain.Add(new TimelineClipDto
                {
                    clipId = "prop_key_0",
                    shotId = proposal.props[0].name ?? "核心道具",
                    primaryLayer = TimelineTrackLayer.PropVehicle,
                    durationSeconds = 4.0f,
                    intent = "关键道具入画"
                });
            }

            chain.Add(new TimelineClipDto
            {
                clipId = "audio_amb_0",
                shotId = "环境氛围音",
                primaryLayer = TimelineTrackLayer.Audio,
                durationSeconds = 8.0f,
                intent = "场景音轨"
            });
            chain.Add(new TimelineClipDto
            {
                clipId = "light_mood_0",
                shotId = ScopeLabel(scope) + "主光",
                primaryLayer = TimelineTrackLayer.Light,
                durationSeconds = 8.0f,
                intent = "灯光氛围"
            });

            var controller = Object.FindAnyObjectByType<ChainTimelineController>(FindObjectsInactive.Include);
            var timeline = Object.FindAnyObjectByType<DirectorTimeline>(FindObjectsInactive.Include);
            if (controller != null)
            {
                controller.timeline = timeline;
                controller.Bind(chain);
            }
            var tlView = Object.FindAnyObjectByType<TimelineCardView>(FindObjectsInactive.Include);
            var card = tlView != null ? tlView.GetComponent<SpatialBlockCard>() : null;
            if (tlView != null && card != null) tlView.Bind(card, timeline, controller);

            var workbench = Object.FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include);
            if (workbench != null && workbench.library != null && workbench.library.Count == 0)
            {
                // 逐镜建库：拆解出几镜就落几镜（≤6），不能只建首镜导致"回执3镜、库里1镜"。
                int n = Mathf.Min(proposal.shots.Count, 6);
                for (int i = 0; i < n; i++)
                    workbench.library.CreateShot(SceneCaptureMode.Empty, proposal.shots[i].summary ?? $"镜{i + 1}");
            }
            // 让 AI 机位建议真正写进每镜 ShotCameraState，而不是只留在时间轴 clip 的整数里。
            if (workbench != null && workbench.library != null)
                AiShotFraming.Apply(proposal, workbench.library);
        }
    }
}
