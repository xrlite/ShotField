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

            var sun = new GameObject("StudioDaylight").AddComponent<Light>();
            sun.transform.SetParent(transform, false);
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            sun.color = new Color(1f, 0.96f, 0.90f);
            sun.intensity = 2.0f;

            preview = new GameObject("ProjectPreview").transform;
            preview.SetParent(stage, false);
            var deck = Box(preview, "Deck", new Vector3(0f, 0.003f, 0f), new Vector3(1.3f, 0.026f, 0.90f), 0, true);
            Box(preview, "Plinth", new Vector3(0f, -0.045f, 0f), new Vector3(1.18f, 0.07f, 0.78f), 3);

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
            yield return null;
            if (FindObjectsByType<Sp01WorldItem>().Length > 0) yield break;
            var meta = Sp01Projects.ReadMeta(Sp01Projects.CurrentId);
            var ai = FindAnyObjectByType<Sp01AiBridge>();
            if (ai != null && meta != null && !string.IsNullOrEmpty(meta.story))
                ai.RequestProposal(meta.story);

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
            Sp01ProjectDocument.SaveFromScene();
            BindActor();
        }

        void BuildIdeaSet(Sp01Projects.ProjectMeta meta)
        {
            if (preview == null || preview.Find("IdeaSet") != null) return;
            var root = new GameObject("IdeaSet").transform;
            root.SetParent(preview, false);
            string title = meta?.title ?? "";
            if (title.Contains("山寺"))
            {
                for (int i = 0; i < 4; i++)
                    Box(root, "Step" + i, new Vector3(0f, 0.024f + i * 0.018f, -0.04f + i * 0.06f), new Vector3(0.42f, 0.018f, 0.06f), 3);
                Box(root, "GateL", new Vector3(-0.16f, 0.14f, 0.18f), new Vector3(0.024f, 0.16f, 0.024f), 2);
                Box(root, "GateR", new Vector3(0.16f, 0.14f, 0.18f), new Vector3(0.024f, 0.16f, 0.024f), 2);
                Box(root, "Beam", new Vector3(0f, 0.22f, 0.18f), new Vector3(0.42f, 0.024f, 0.032f), 2);
                Box(root, "Lantern", new Vector3(-0.09f, 0.11f, -0.02f), new Vector3(0.036f, 0.046f, 0.036f), 1);
            }
            else if (title.Contains("廊桥"))
            {
                Box(root, "Water", new Vector3(0f, 0.018f, 0.04f), new Vector3(0.95f, 0.005f, 0.26f), 4);
                Box(root, "BridgeDeck", new Vector3(0f, 0.056f, 0.04f), new Vector3(0.56f, 0.018f, 0.14f), 3);
                Box(root, "Roof", new Vector3(0f, 0.165f, 0.04f), new Vector3(0.52f, 0.018f, 0.16f), 2);
                Box(root, "Lantern", new Vector3(0.08f, 0.105f, 0.02f), new Vector3(0.032f, 0.040f, 0.032f), 1);
            }
            else
            {
                Box(root, "Road", new Vector3(0f, 0.018f, 0.03f), new Vector3(0.96f, 0.005f, 0.22f), 3);
                Box(root, "Bench", new Vector3(0.04f, 0.034f, 0.11f), new Vector3(0.24f, 0.022f, 0.055f), 1);
                Box(root, "PostL", new Vector3(-0.14f, 0.11f, 0.14f), new Vector3(0.016f, 0.17f, 0.016f), 3);
                Box(root, "PostR", new Vector3(0.20f, 0.11f, 0.14f), new Vector3(0.016f, 0.17f, 0.016f), 3);
                Box(root, "Canopy", new Vector3(0.03f, 0.195f, 0.12f), new Vector3(0.42f, 0.016f, 0.13f), 0);
                Box(root, "LampPost", new Vector3(-0.28f, 0.13f, -0.06f), new Vector3(0.016f, 0.22f, 0.016f), 3);
                Box(root, "LampGlow", new Vector3(-0.26f, 0.235f, -0.06f), new Vector3(0.042f, 0.022f, 0.042f), 1);
            }
            Box(root, "CastA", new Vector3(-0.14f, 0.088f, 0.02f), new Vector3(0.042f, 0.135f, 0.042f), 2);
            Box(root, "HeadA", new Vector3(-0.14f, 0.172f, 0.02f), new Vector3(0.034f, 0.034f, 0.034f), 1);
            Box(root, "CastB", new Vector3(0.16f, 0.088f, -0.02f), new Vector3(0.042f, 0.135f, 0.042f), 4);
            Box(root, "HeadB", new Vector3(0.16f, 0.172f, -0.02f), new Vector3(0.034f, 0.034f, 0.034f), 1);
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
            if (col != null) col.enabled = colliderOn;
            var t = go.transform;
            t.localPosition = pos;
            t.localScale = size;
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
            foreach (var item in FindObjectsByType<Sp01WorldItem>())
            {
                if (!item.Actor) continue;
                lead = item;
                var perf = FindAnyObjectByType<Sp01Performance>();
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
            bool showDeck = !Sp01ExportBridge.FilmBusy;
            if (preview.gameObject.activeSelf != showDeck) preview.gameObject.SetActive(showDeck);
            bool showMini = showDeck && !Sp01Root.Instance.IsOneToOne && !Sp01ToolRail.Recording;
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
