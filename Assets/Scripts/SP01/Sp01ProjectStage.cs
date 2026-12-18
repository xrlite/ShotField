using System.Collections;
using UnityEngine;

namespace ShotField.SP01
{
    // Living studio workbench for Home / Blank / Tutorial / Idea worlds.
    // Keeps studio floor active in 1:1 while keeping decorative boat out of 1:1 shots.
    [DefaultExecutionOrder(800)]
    public sealed class Sp01ProjectStage : MonoBehaviour
    {
        Transform[] scenery;
        Transform preview, miniDecor, boat, sail, beacon;
        static readonly string[] Colors = { "276F77", "F9E6BC", "E26E36", "173C43", "80B9AE" };
        Transform stage;
        bool m_CancelIdeaWait;

        public bool IsSeedingIdea { get; private set; }
        public void CancelIdeaWait() => m_CancelIdeaWait = true;

        void OnDestroy() => IsSeedingIdea = false;

        void Start()
        {
            stage = Sp01Root.Instance.Stage;
            scenery = new[]
            {
                stage.Find("Set_FiveMao"), stage.Find("EnvStore"),
                stage.Find("EnvStoreLighting"), stage.Find("SP01Cast"), stage.Find("SP01Static"),
                stage.Find("SP01Root/SP01Static"), stage.Find("SP01Root/Sp01World")
            };
            HideScenery();
            var perf0 = FindAnyObjectByType<Sp01Performance>();
            if (perf0 != null && perf0.lead != null && !perf0.lead.gameObject.activeInHierarchy) perf0.SetLead(null);
            var rig0 = FindAnyObjectByType<Sp01ShotRig>();
            if (rig0 != null && rig0.lookTarget != null && !rig0.lookTarget.gameObject.activeInHierarchy) rig0.lookTarget = null;

            bool busIdea = Sp01Projects.Idea && IsBusStory(Sp01Projects.ReadMeta(Sp01Projects.CurrentId));
            ConfigureStudioLight(busIdea);

            if (Sp01Projects.Atoll)
            {
                V5.V5AtollJellyCase.Build(stage);
                return;
            }
            if (Sp01Projects.Coastal)
            {
                V5.V5CoastalIslandCase.Build(stage);
                return;
            }

            preview = new GameObject("ProjectPreview").transform;
            preview.SetParent(stage, false);
            var deckColor = busIdea ? new Color(0.14f, 0.16f, 0.20f) : new Color(0.16f, 0.36f, 0.39f);
            BoxColor(preview, "Deck", new Vector3(0f, 0.003f, 0f), new Vector3(1.3f, 0.026f, 0.90f), deckColor, true);
            BoxColor(preview, "Plinth", new Vector3(0f, -0.045f, 0f), new Vector3(1.18f, 0.07f, 0.78f), new Color(0.08f, 0.11f, 0.14f));

            miniDecor = new GameObject("MiniDecor").transform;
            miniDecor.SetParent(preview, false);
            for (int i = -5; i <= 5; i++)
                Box(miniDecor, "Mark", new Vector3(i * 0.1f, 0.017f, -0.414f),
                    new Vector3(0.003f, 0.002f, i % 5 == 0 ? 0.048f : 0.022f), 1);
            beacon = Box(miniDecor, "Beacon", new Vector3(-0.56f, 0.028f, -0.36f), new Vector3(0.024f, 0.024f, 0.024f), 2);

            boat = new GameObject("Sailboat").transform;
            boat.SetParent(miniDecor, false);
            Box(boat, "Hull", Vector3.zero, new Vector3(0.105f, 0.021f, 0.046f), 2);
            Box(boat, "Mast", new Vector3(0f, 0.065f, 0f), new Vector3(0.004f, 0.126f, 0.004f), 3);
            sail = Box(boat, "Sail", new Vector3(0.024f, 0.078f, 0f), new Vector3(0.046f, 0.071f, 0.004f), 1);
            for (int i = 1; i <= 3; i++)
                Box(boat, "Wake", new Vector3(-0.055f - i * 0.024f, -0.009f, 0f), new Vector3(0.012f, 0.002f, 0.012f * i), 4);

            if (Sp01Projects.Idea)
            {
                BuildIdeaSet(Sp01Projects.ReadMeta(Sp01Projects.CurrentId));
                StartCoroutine(SeedIdeaWorld());
            }
        }

        IEnumerator SeedIdeaWorld()
        {
            IsSeedingIdea = true;
            m_CancelIdeaWait = false;
            yield return null;
            if (FindObjectsByType<Sp01WorldItem>().Length > 0) { IsSeedingIdea = false; yield break; }
            string startProject = Sp01Projects.CurrentId;
            var meta = Sp01Projects.ReadMeta(startProject);
            var ai = FindAnyObjectByType<Sp01AiBridge>();
            var channel = FindAnyObjectByType<Sp01SpatialChannel>();
            ShotField.Core.ProposalContractDto contract = null;
            if (ai != null && meta != null && !string.IsNullOrEmpty(meta.story))
            {
                if (ai.Paused)
                {
                    if (channel != null) channel.FeedbackText = "AI 已暂停，先用基础建景（可随时恢复）";
                }
                else
                {
                    ai.RequestProposal(meta.story);
                    // 仅当在线异步请求确在途且尚未出结果/待确认时等待，避免离线或 ConfirmMode 死等 25 秒。
                    if (ai.lastProposal == null && !ai.HasPending && ai.IsProposalInFlight)
                    {
                        if (channel != null) channel.FeedbackText = "正在生成 AI 建景提案…（可点「跳过AI等待」）";
                        float deadline = Time.realtimeSinceStartup + 25f;
                        while (!m_CancelIdeaWait
                               && Sp01Projects.CurrentId == startProject
                               && FindObjectsByType<Sp01WorldItem>().Length == 0
                               && ai.lastProposal == null
                               && !ai.HasPending
                               && ai.IsProposalInFlight
                               && Time.realtimeSinceStartup < deadline)
                        {
                            yield return null;
                        }
                    }
                    if (m_CancelIdeaWait && channel != null)
                        channel.FeedbackText = "已跳过 AI 等待，使用基础建景";
                    else if (ai.HasPending && ai.lastProposal == null && channel != null)
                        channel.FeedbackText = "AI 提案待确认（点交付条「采纳」写入）· 已先建基础场景";
                    contract = ai.lastProposal;
                }
            }
            if (Sp01Projects.CurrentId != startProject || FindObjectsByType<Sp01WorldItem>().Length > 0)
            {
                IsSeedingIdea = false;
                yield break;
            }

            if (contract != null && contract.characters != null && contract.characters.Count > 0)
                SeedFromProposal(contract);
            else
                SeedFallback(meta);
            Sp01ProjectDocument.SaveFromScene();
            BindActor();
            IsSeedingIdea = false;
        }

        /// <summary>按提案落位：角色用提案里的名字，道具按关键词落到现有 source，匹配不到的用方块占位。</summary>
        void SeedFromProposal(ShotField.Core.ProposalContractDto c)
        {
            SpawnStarter("ground", "地面", new Vector3(0f, 0.018f, 0.02f));
            int actors = Mathf.Min(c.characters.Count, 4);
            for (int i = 0; i < actors; i++)
                SpawnStarter(i == 0 ? "actor" : "extra", Short(c.characters[i]?.name, "角色" + (i + 1)),
                    new Vector3(-0.16f + i * 0.16f, 0.018f, 0.02f));
            bool bus = IsBusStory(Sp01Projects.ReadMeta(Sp01Projects.CurrentId));
            if (bus && actors < 2)
                SpawnStarter("extra", "角色乙·撑伞人", new Vector3(0.18f, 0.018f, -0.04f));
            int props = Mathf.Min(c.props == null ? 0 : c.props.Count, 5);
            for (int i = 0; i < props; i++)
            {
                string name = Short(c.props[i]?.name, "道具" + (i + 1));
                SpawnStarter(SourceForProp(name), name, new Vector3(-0.20f + i * 0.12f, 0.018f, 0.12f));
            }
            if (bus && props == 0)
            {
                SpawnStarter("umbrella", "道具·雨伞", new Vector3(0.24f, 0.018f, 0.05f));
                SpawnStarter("bag", "道具·信封包", new Vector3(-0.04f, 0.018f, 0.08f));
            }
        }

        /// <summary>没有提案（无 Key / 断网 / 解析失败）时的兜底：保持原有最小可编辑场景。</summary>
        void SeedFallback(Sp01Projects.ProjectMeta meta)
        {
            SpawnStarter("ground", "地面·主街", new Vector3(0f, 0.018f, 0.02f));
            SpawnStarter("actor", "主演·角色甲", new Vector3(-0.14f, 0.018f, 0.02f));
            bool bus = (meta?.story ?? "").Contains("站") || (meta?.title ?? "").Contains("雨夜");
            if (bus)
            {
                SpawnStarter("extra", "角色乙·撑伞人", new Vector3(0.18f, 0.018f, -0.04f));
                SpawnStarter("umbrella", "道具·雨伞", new Vector3(0.24f, 0.018f, 0.05f));
                SpawnStarter("bag", "道具·信封包", new Vector3(-0.04f, 0.018f, 0.08f));
            }
            else
            {
                SpawnStarter("phone", "道具·手机", new Vector3(0.10f, 0.018f, 0.06f));
            }
        }

        /// <summary>提案里的长名字（常带括号说明）压到可读长度。</summary>
        static string Short(string text, string fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            text = text.Trim();
            int cut = text.IndexOf('（');
            if (cut > 0) text = text.Substring(0, cut).Trim();
            if (text.Length > 10) text = text.Substring(0, 10) + "…";
            return text.Length == 0 ? fallback : text;
        }

        static string SourceForProp(string name)
        {
            if (string.IsNullOrEmpty(name)) return "block";
            // 素材库里已有同名资产就直接用它：AI 提案的道具应当落到真实资产上，
            // 而不是不管库里有没有都塞一个方块（2026-12-14 实测「窗」提案被塞成了方块）。
            // 取最长匹配，避免「雨棚柱」被「雨棚」抢走；单字资产名（窗/门/树）也要能命中。
            var all = Sp01AssetCatalog.All;
            string best = null;
            int bestLen = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (e == null || e.sourceKind != "glb" || string.IsNullOrEmpty(e.displayName)) continue;
                if (e.displayName == name) return e.sourceKey;
                // 包含匹配只在「提案名比资产名多不了几个字」时才算数：
                // 「站台环境」命中「站台」是合理的，「窗边坐处」命中「窗」只会摆错东西。
                if (e.displayName.Length < 2 || name.Length > e.displayName.Length + 2) continue;
                if (name.Contains(e.displayName) && e.displayName.Length > bestLen)
                {
                    best = e.sourceKey;
                    bestLen = e.displayName.Length;
                }
            }
            if (best != null) return best;
            if (name.Contains("伞")) return "umbrella";
            if (name.Contains("手机")) return "phone";
            if (name.Contains("袋") || name.Contains("包")) return "bag";
            if (name.Contains("店") || name.Contains("铺") || name.Contains("房")) return "shop";
            return "block";
        }

        void BuildIdeaSet(Sp01Projects.ProjectMeta meta)
        {
            if (preview == null || preview.Find("IdeaSet") != null) return;
            var root = new GameObject("IdeaSet").transform;
            root.SetParent(preview, false);
            string setKey = Sp01Projects.ResolveSetKey(meta);
            if (setKey == "temple")
            {
                for (int i = 0; i < 4; i++)
                    Box(root, "Step" + i, new Vector3(0f, 0.024f + i * 0.018f, -0.04f + i * 0.06f), new Vector3(0.42f, 0.018f, 0.06f), 3);
                Box(root, "GateL", new Vector3(-0.16f, 0.14f, 0.18f), new Vector3(0.024f, 0.16f, 0.024f), 2);
                Box(root, "GateR", new Vector3(0.16f, 0.14f, 0.18f), new Vector3(0.024f, 0.16f, 0.024f), 2);
                Box(root, "Beam", new Vector3(0f, 0.22f, 0.18f), new Vector3(0.42f, 0.024f, 0.032f), 2);
                Box(root, "Lantern", new Vector3(-0.09f, 0.11f, -0.02f), new Vector3(0.036f, 0.046f, 0.036f), 1);
            }
            else if (setKey == "bridge")
            {
                Box(root, "Water", new Vector3(0f, 0.018f, 0.04f), new Vector3(0.95f, 0.005f, 0.26f), 4);
                Box(root, "BridgeDeck", new Vector3(0f, 0.056f, 0.04f), new Vector3(0.56f, 0.018f, 0.14f), 3);
                Box(root, "Roof", new Vector3(0f, 0.165f, 0.04f), new Vector3(0.52f, 0.018f, 0.16f), 2);
                Box(root, "Lantern", new Vector3(0.08f, 0.105f, 0.02f), new Vector3(0.032f, 0.040f, 0.032f), 1);
            }
            else
            {
                // 黄昏雨夜公交站：湿润柏油路 + 标线 + 站台路沿 + 候车亭 + 暖木长椅 + 站牌 + 暖色路灯。
                BoxColor(root, "Road", new Vector3(0f, 0.017f, -0.05f), new Vector3(1.06f, 0.004f, 0.30f), new Color(0.11f, 0.12f, 0.15f));
                for (int i = -3; i <= 3; i++)
                    BoxColor(root, "Lane" + i, new Vector3(i * 0.14f, 0.020f, -0.05f), new Vector3(0.065f, 0.002f, 0.014f), new Color(0.76f, 0.73f, 0.65f));
                BoxColor(root, "Platform", new Vector3(0.02f, 0.022f, 0.17f), new Vector3(0.84f, 0.012f, 0.22f), new Color(0.22f, 0.25f, 0.29f));
                BoxColor(root, "Curb", new Vector3(0.02f, 0.023f, 0.062f), new Vector3(0.84f, 0.014f, 0.014f), new Color(0.36f, 0.38f, 0.41f));
                BoxColor(root, "BenchSeat", new Vector3(0.04f, 0.046f, 0.15f), new Vector3(0.24f, 0.012f, 0.052f), new Color(0.68f, 0.38f, 0.20f));
                BoxColor(root, "BenchBack", new Vector3(0.04f, 0.066f, 0.174f), new Vector3(0.24f, 0.028f, 0.010f), new Color(0.60f, 0.33f, 0.17f));
                BoxColor(root, "BenchLegL", new Vector3(-0.06f, 0.034f, 0.15f), new Vector3(0.014f, 0.020f, 0.042f), new Color(0.14f, 0.16f, 0.19f));
                BoxColor(root, "BenchLegR", new Vector3(0.14f, 0.034f, 0.15f), new Vector3(0.014f, 0.020f, 0.042f), new Color(0.14f, 0.16f, 0.19f));
                BoxColor(root, "PostL", new Vector3(-0.15f, 0.115f, 0.19f), new Vector3(0.016f, 0.17f, 0.016f), new Color(0.14f, 0.17f, 0.20f));
                BoxColor(root, "PostR", new Vector3(0.21f, 0.115f, 0.19f), new Vector3(0.016f, 0.17f, 0.016f), new Color(0.14f, 0.17f, 0.20f));
                BoxColor(root, "GlassBack", new Vector3(0.03f, 0.112f, 0.192f), new Vector3(0.34f, 0.13f, 0.008f), new Color(0.34f, 0.50f, 0.55f));
                BoxColor(root, "Canopy", new Vector3(0.03f, 0.202f, 0.145f), new Vector3(0.44f, 0.016f, 0.14f), new Color(0.16f, 0.37f, 0.40f));
                BoxColor(root, "SignPole", new Vector3(-0.24f, 0.105f, 0.09f), new Vector3(0.012f, 0.16f, 0.012f), new Color(0.18f, 0.21f, 0.24f));
                BoxColor(root, "SignBoard", new Vector3(-0.24f, 0.165f, 0.09f), new Vector3(0.042f, 0.056f, 0.014f), new Color(0.86f, 0.76f, 0.54f));
                BoxColor(root, "LampPost", new Vector3(-0.34f, 0.135f, -0.02f), new Vector3(0.016f, 0.23f, 0.016f), new Color(0.14f, 0.16f, 0.19f));
                BoxColor(root, "LampArm", new Vector3(-0.30f, 0.244f, -0.02f), new Vector3(0.07f, 0.012f, 0.014f), new Color(0.14f, 0.16f, 0.19f));
                BoxColor(root, "LampGlow", new Vector3(-0.27f, 0.232f, -0.02f), new Vector3(0.042f, 0.018f, 0.032f), new Color(0.96f, 0.78f, 0.44f));
                var warmGo = new GameObject("BusStopLamp");
                warmGo.transform.SetParent(root, false);
                warmGo.transform.localPosition = new Vector3(-0.20f, 0.21f, 0.04f);
                var warm = warmGo.AddComponent<Light>();
                warm.type = LightType.Point;
                warm.color = new Color(1f, 0.72f, 0.40f);
                warm.intensity = 0.55f;
                warm.range = 0.85f;
                warm.shadows = LightShadows.None;
            }
        }

        static bool IsBusStory(Sp01Projects.ProjectMeta meta)
            => Sp01Projects.ResolveSetKey(meta) == "bus";

        void ConfigureStudioLight(bool busIdea)
        {
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (l != null && l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                sun = new GameObject("StudioDaylight").AddComponent<Light>();
                sun.transform.SetParent(transform, false);
                sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(busIdea ? 38f : 48f, -32f, 0f);
            sun.color = busIdea ? new Color(0.62f, 0.74f, 0.94f) : new Color(1f, 0.96f, 0.90f);
            sun.intensity = busIdea ? 0.48f : 0.70f;
        }

        static void SpawnStarter(string src, string title, Vector3 localPos)
        {
            string kind = (src == "actor" || src == "extra") ? "actor" : "prop";
            var item = Sp01WorldItem.Spawn(src, "user." + kind + "." + System.Guid.NewGuid().ToString("N"), title);
            if (!item) return;
            item.transform.localPosition = localPos;
            Sp01WorldPlacement.Land(item, FindObjectsByType<Sp01WorldItem>());
        }

        static Transform Box(Transform parent, string label, Vector3 pos, Vector3 size, int index, bool colliderOn = false)
        {
            var prefab = Resources.Load<GameObject>("UI/ModelBlock" + Colors[index]);
            var go = Instantiate(prefab, parent, false);
            go.name = label;
            if (!colliderOn) go.layer = 2;
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (colliderOn) col.enabled = true;
                else Destroy(col);
            }
            var t = go.transform;
            t.localPosition = pos;
            t.localScale = size;
            return t;
        }

        static Transform BoxColor(Transform parent, string label, Vector3 pos, Vector3 size, Color color, bool colliderOn = false)
        {
            if (Application.isMobilePlatform)
            {
                // 设备端运行时材质改色不可靠：直接实例化最近预设色的预导出彩色块，保住台面与雨夜站台配色。
                var preset = Sp01RailGfx.SpawnPresetBlock(label, parent, color);
                if (preset != null)
                {
                    if (colliderOn)
                    {
                        preset.layer = 0;
                        var box = preset.AddComponent<BoxCollider>();
                        box.center = Vector3.zero;
                        box.size = Vector3.one;
                    }
                    preset.transform.localPosition = pos;
                    preset.transform.localScale = size;
                    return preset.transform;
                }
            }
            var t = Box(parent, label, pos, size, 3, colliderOn);
            var mr = t.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = Sp01RailGfx.BlockMaterial(color);
            return t;
        }

        void HideScenery()
        {
            foreach (var t in scenery)
                if (t && t.gameObject.activeSelf) t.gameObject.SetActive(false);
        }

        Sp01WorldItem lead;
        float nextScan;
        void BindActor()
        {
            if (Sp01Projects.Home || (lead && lead.isActiveAndEnabled && lead.Actor) || Time.time < nextScan) return;
            nextScan = Time.time + 0.4f;
            var items = FindObjectsByType<Sp01WorldItem>();
            System.Array.Sort(items, (a,b) => (a.Source == "actor" ? 0 : 1).CompareTo(b.Source == "actor" ? 0 : 1));
            foreach (var item in items)
            {
                if (!item.Actor) continue;
                lead = item;
                var perf = FindAnyObjectByType<Sp01Performance>();
                // 存档里已经排过走位：谁是主演、相机锁谁由 cast_routes.json 决定，
                // 不能再按「第一个演员」覆盖（2026-12-14 实测：重开后相机锁定的主体从朋友变成年轻人）。
                if (perf && (perf.leadRouteSet || perf.routes.Count > 0)) break;
                if (perf) perf.SetLead(item.transform);
                var rig = FindAnyObjectByType<Sp01ShotRig>();
                if (rig) rig.lookTarget = item.transform;
                break;
            }
        }

        void LateUpdate()
        {
            if (!stage || !Sp01Root.Instance) return;
            HideScenery();
            BindActor();
            if (!preview) return;
            bool showDeck = Sp01Projects.Idea || !Sp01ExportBridge.FilmBusy;
            if (preview.gameObject.activeSelf != showDeck) preview.gameObject.SetActive(showDeck);
            bool showMini = !Sp01ExportBridge.FilmBusy && !Sp01Projects.Idea && !lead && !Sp01Session.Replaying && Sp01Session.Layout != Sp01WorkspaceHost.Mode.Review && !Sp01Root.Instance.IsOneToOne && !Sp01ToolRail.Recording;
            if (miniDecor != null && miniDecor.gameObject.activeSelf != showMini) miniDecor.gameObject.SetActive(showMini);
            if (!showMini) return;
            float t = Time.time;
            boat.localScale = Vector3.one * 1.35f;
            boat.localPosition = new Vector3(0.32f * Mathf.Sin(0.45f * t), 0.030f, -0.06f + 0.06f * Mathf.Cos(0.45f * t));
            boat.localRotation = Quaternion.Euler(0f, Mathf.Atan2(-0.06f * Mathf.Sin(0.45f * t), 0.32f * Mathf.Cos(0.45f * t)) * Mathf.Rad2Deg, 3f * Mathf.Sin(t * 2f));
            sail.localRotation = Quaternion.Euler(0f, 18f + 8f * Mathf.Sin(t), 0f);
            if (beacon != null) beacon.localScale = Vector3.one * (0.022f + 0.005f * Mathf.Sin(t * 2.6f));
        }
    }
}
