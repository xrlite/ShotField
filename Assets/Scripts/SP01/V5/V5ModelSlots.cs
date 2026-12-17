// V5 可插拔多模型适配槽：零成本保底（离线规则）→ 平价普惠（SD / 混元 3D / Tripo / 即梦豆包）→ 顶级全能（GPT / Claude）。
// 只做标准适配器接口、本地安全配置与多视角参考导出；不硬编码任何 Key、不发起任何真实付费调用、日志不回显密钥。
// 配置落 persistentDataPath/ShotField/v5/ai_providers.json（测试可用 StorageRootOverride 重定向）。

using System;
using System.Collections.Generic;
using System.IO;
using ShotField.Core;
using ShotField.SP01.Harness;
using UnityEngine;

namespace ShotField.SP01.V5
{
    [Serializable]
    public sealed class V5ModelSlot
    {
        public string id = "";
        public string displayName = "";
        public string shortName = "";
        public string tier = "";
        public string kind = "offline"; // offline | openai-compatible | image-api | mesh-api
        public string endpoint = "";
        public string model = "";
        public string keyEnv = "";
        public string apiKey = ""; // 仅本地持久化，永不写日志/回执
        public bool supportsToolCall;
        public bool supportsMultimodal;
        public bool supportsImage;
        public bool supports3D;
        public string capabilityNote = "";
    }

    [Serializable]
    public sealed class V5ReferenceView
    {
        public string id = "";
        public string label = "";
        public string path = "";
        public int width;
        public int height;
    }

    [Serializable]
    public sealed class V5ReferenceManifest
    {
        public string projectId = "";
        public string provider = "";
        public string generatedBy = "V5ModelSlots";
        public string note = "镜场 3D 视点图 / 多视角参考：供外部模型锁角色与场景一致性";
        public string manifestPath = "";
        public List<V5ReferenceView> views = new List<V5ReferenceView>();
        public List<string> subjects = new List<string>();
        public List<string> shotIds = new List<string>();
    }

    [Serializable]
    sealed class V5ModelSlotsFile
    {
        public string activeId = "offline";
        public List<V5ModelSlot> slots = new List<V5ModelSlot>();
    }

    public static class V5ModelSlots
    {
        public static string StorageRootOverride;
        static V5ModelSlotsFile s_File;
        static bool s_Loaded;

        static readonly Dictionary<string, string[]> EndpointPresets = new Dictionary<string, string[]>
        {
            { "sd", new[] { "http://127.0.0.1:7860/sdapi/v1/txt2img|sdxl-local", "https://api.stability.ai/v1/generation|sd3-compatible" } },
            { "hunyuan3d", new[] { "https://api.hunyuan.cloud.tencent.com/v1/3d|hunyuan3d-2" } },
            { "tripo", new[] { "https://openapi.tripo3d.ai/v3|tripo-v3.1", "https://openapi.tripo3d.com/v3|tripo-v3.1-cn" } },
            { "jimeng", new[] { "https://ark.cn-beijing.volces.com/api/v3/chat/completions|doubao-seed", "https://visual.volcengineapi.com/v1/chat/completions|jimeng-compatible" } },
            { "gpt", new[] { "https://api.openai.com/v1/chat/completions|gpt-4.1", "https://api.openai.com/v1/chat/completions|gpt-4o-mini" } },
            { "claude", new[] { "https://api.anthropic.com/v1/chat/completions|claude-sonnet-4-20250514", "https://api.anthropic.com/v1/chat/completions|claude-haiku-4-5" } }
        };
        static readonly Dictionary<string, int> PresetIndex = new Dictionary<string, int>();

        public static string ConfigPath => Path.Combine(
            string.IsNullOrEmpty(StorageRootOverride) ? V5SubjectVault.Root : StorageRootOverride, "ai_providers.json");

        public static void ResetCache() { s_File = null; s_Loaded = false; }

        static V5ModelSlotsFile Data
        {
            get
            {
                EnsureLoaded();
                return s_File;
            }
        }

        public static IReadOnlyList<V5ModelSlot> Slots => Data.slots;
        public static string ActiveId => Data.activeId;
        public static V5ModelSlot ActiveSlot => Find(Data.activeId) ?? Find("offline");

        static void EnsureLoaded()
        {
            if (s_Loaded && s_File != null) return;
            s_Loaded = true;
            V5ModelSlotsFile file = null;
            try
            {
                if (File.Exists(ConfigPath)) file = JsonUtility.FromJson<V5ModelSlotsFile>(File.ReadAllText(ConfigPath));
            }
            catch { file = null; }
            if (file == null || file.slots == null) file = new V5ModelSlotsFile();
            foreach (var def in DefaultSlots())
            {
                if (FindIn(file.slots, def.id) != null) continue;
                file.slots.Add(def);
            }
            if (FindIn(file.slots, file.activeId) == null) file.activeId = "offline";
            s_File = file;
        }

        static V5ModelSlot FindIn(List<V5ModelSlot> list, string id)
        {
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && string.Equals(list[i].id, id, StringComparison.OrdinalIgnoreCase)) return list[i];
            return null;
        }

        public static V5ModelSlot Find(string id) => FindIn(Data.slots, id);

        static List<V5ModelSlot> DefaultSlots()
        {
            return new List<V5ModelSlot>
            {
                new V5ModelSlot
                {
                    id = "offline", displayName = "本地离线规则 + 资产库", shortName = "离线保底", tier = "零成本保底",
                    kind = "offline", endpoint = "", model = "offline-rule", supportsToolCall = true,
                    capabilityNote = "无 Key 完整搭景 / 拍摄 / AI 粗剪 / 定点重拍"
                },
                new V5ModelSlot
                {
                    id = "sd", displayName = "Stable Diffusion（本地 / 兼容 API）", shortName = "SD 绘图", tier = "平价普惠",
                    kind = "image-api", endpoint = "http://127.0.0.1:7860/sdapi/v1/txt2img", model = "sdxl-local",
                    keyEnv = "SHOTFIELD_SD_KEY", supportsImage = true,
                    capabilityNote = "分镜 / 风格参考图；配合镜场多视角参考锁一致性"
                },
                new V5ModelSlot
                {
                    id = "hunyuan3d", displayName = "腾讯混元 3D", shortName = "混元3D", tier = "平价普惠",
                    kind = "mesh-api", endpoint = "https://api.hunyuan.cloud.tencent.com/v1/3d", model = "hunyuan3d-2",
                    keyEnv = "SHOTFIELD_HUNYUAN_KEY", supports3D = true,
                    capabilityNote = "主体 / 道具 3D 资产生成（GLB 回流资产库）"
                },
                new V5ModelSlot
                {
                    id = "tripo", displayName = "Tripo 3D", shortName = "Tripo", tier = "平价普惠",
                    kind = "mesh-api", endpoint = "https://openapi.tripo3d.ai/v3", model = "tripo-v3.1",
                    keyEnv = "SHOTFIELD_TRIPO_KEY", supports3D = true,
                    capabilityNote = "图生 3D / 角色与场景资产；沿用本机 Tripo 凭据"
                },
                new V5ModelSlot
                {
                    id = "jimeng", displayName = "即梦 / 豆包（OpenAI 兼容）", shortName = "即梦/豆包", tier = "平价普惠",
                    kind = "openai-compatible", endpoint = "https://ark.cn-beijing.volces.com/api/v3/chat/completions",
                    model = "doubao-seed", keyEnv = "SHOTFIELD_LLM_KEY", supportsToolCall = true,
                    supportsMultimodal = true, supportsImage = true,
                    capabilityNote = "中文剧本拆解 / 多步工具提案 / 参考图理解"
                },
                new V5ModelSlot
                {
                    id = "gpt", displayName = "GPT（OpenAI）", shortName = "GPT", tier = "顶级全能",
                    kind = "openai-compatible", endpoint = "https://api.openai.com/v1/chat/completions", model = "gpt-4.1",
                    keyEnv = "SHOTFIELD_OPENAI_KEY", supportsToolCall = true, supportsMultimodal = true,
                    capabilityNote = "复杂剧本拆解 / 多步自动建景 / 精细重拍提案"
                },
                new V5ModelSlot
                {
                    id = "claude", displayName = "Claude（Anthropic 兼容端点）", shortName = "Claude", tier = "顶级全能",
                    kind = "openai-compatible", endpoint = "https://api.anthropic.com/v1/chat/completions",
                    model = "claude-sonnet-4-20250514", keyEnv = "SHOTFIELD_CLAUDE_KEY", supportsToolCall = true,
                    supportsMultimodal = true,
                    capabilityNote = "长上下文剧本 / 导演意图推理 / 复杂工具编排"
                }
            };
        }

        static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
                File.WriteAllText(ConfigPath, JsonUtility.ToJson(Data, true));
            }
            catch (Exception e) { Debug.LogWarning("[V5MODEL] 配置保存失败 " + e.GetType().Name); }
        }

        public static bool HasKey(V5ModelSlot slot)
        {
            if (slot == null) return false;
            if (!string.IsNullOrWhiteSpace(slot.apiKey)) return true;
            if (!string.IsNullOrWhiteSpace(slot.keyEnv)
                && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(slot.keyEnv))) return true;
            return false;
        }

        public static bool IsConfigured(V5ModelSlot slot)
        {
            if (slot == null) return false;
            if (slot.id == "offline" || slot.kind == "offline") return true;
            return HasKey(slot) && !string.IsNullOrWhiteSpace(slot.endpoint) && !string.IsNullOrWhiteSpace(slot.model);
        }

        public static string KeyStatus(V5ModelSlot slot)
        {
            if (slot == null) return "未配置";
            if (slot.id == "offline" || slot.kind == "offline") return "免密钥";
            if (!string.IsNullOrWhiteSpace(slot.apiKey)) return "本地已配置";
            if (!string.IsNullOrWhiteSpace(slot.keyEnv)
                && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(slot.keyEnv))) return "环境变量已配置";
            return "未配置密钥";
        }

        static string ResolveKey(V5ModelSlot slot)
        {
            if (slot == null) return "";
            if (!string.IsNullOrWhiteSpace(slot.apiKey)) return slot.apiKey;
            if (!string.IsNullOrWhiteSpace(slot.keyEnv))
            {
                var env = Environment.GetEnvironmentVariable(slot.keyEnv);
                if (!string.IsNullOrWhiteSpace(env)) return env;
            }
            return "";
        }

        public static string SetActiveSlot(string id)
        {
            var slot = Find(id);
            if (slot == null) return "模型：未知槽位";
            Data.activeId = slot.id;
            Save();
            return "模型：当前 " + slot.shortName + " · " + slot.tier
                   + (IsConfigured(slot) ? "（已就绪）" : "（未配置密钥，将回退离线规则）");
        }

        public static V5ModelSlot CycleActiveSlot(int dir)
        {
            var slots = Data.slots;
            if (slots.Count == 0) return null;
            int idx = 0;
            for (int i = 0; i < slots.Count; i++) if (slots[i].id == Data.activeId) idx = i;
            idx = (idx + dir + slots.Count) % slots.Count;
            SetActiveSlot(slots[idx].id);
            return slots[idx];
        }

        public static void ConfigureSlot(string id, string endpoint = null, string model = null, string apiKey = null)
        {
            var slot = Find(id);
            if (slot == null) return;
            if (endpoint != null) slot.endpoint = endpoint.Trim();
            if (model != null) slot.model = model.Trim();
            if (apiKey != null) slot.apiKey = apiKey.Trim();
            Save();
        }

        public static int ClearAllKeys()
        {
            int cleared = 0;
            var slots = Data.slots;
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] == null || string.IsNullOrEmpty(slots[i].apiKey)) continue;
                slots[i].apiKey = "";
                cleared++;
            }
            Save();
            return cleared;
        }

        public static string SyncLegacyCredential(string slotId)
        {
            var slot = Find(slotId);
            if (slot == null) return "模型：未知槽位";
            if (slot.id == "offline") return "模型：离线保底无需密钥";
            if (slot.id == "tripo")
            {
                var t = LocalAiConfig.LoadTripo();
                if (t == null || string.IsNullOrWhiteSpace(t.ApiKey)) return "模型：未发现本机 Tripo 凭据";
                slot.apiKey = t.ApiKey;
                if (!string.IsNullOrWhiteSpace(t.Endpoint)) slot.endpoint = t.Endpoint;
                Save();
                return "模型：已同步本机 Tripo 凭据（不回显密钥）";
            }
            if (slot.supportsToolCall)
            {
                var c = LocalAiConfig.LoadDeepSeek();
                if (c == null || string.IsNullOrWhiteSpace(c.ApiKey)) return "模型：未发现本机大模型凭据";
                slot.apiKey = c.ApiKey;
                if (!string.IsNullOrWhiteSpace(c.Endpoint)) slot.endpoint = c.Endpoint;
                if (!string.IsNullOrWhiteSpace(c.Model)) slot.model = c.Model;
                Save();
                return "模型：已同步本机大模型凭据（不回显密钥）";
            }
            return "模型：该槽位请使用对应外置凭据";
        }

        public static string CycleEndpointPreset(string slotId)
        {
            var slot = Find(slotId);
            if (slot == null) return "模型：未知槽位";
            if (!EndpointPresets.TryGetValue(slot.id, out var list) || list == null || list.Length == 0)
                return "模型：" + slot.shortName + " 使用固定示例端点";
            PresetIndex.TryGetValue(slot.id, out int idx);
            idx = (idx + 1) % list.Length;
            PresetIndex[slot.id] = idx;
            var parts = list[idx].Split('|');
            slot.endpoint = parts[0];
            if (parts.Length > 1) slot.model = parts[1];
            Save();
            return "模型：" + slot.shortName + " 端点模板已切换（" + slot.model + "）";
        }

        /// <summary>按当前槽位构造标准适配器；未配置 / 非工具槽返回 null，上层自动回退离线规则规划器。</summary>
        public static IHarnessModelAdapter BuildAdapter()
        {
            var s = ActiveSlot;
            if (s == null || s.kind == "offline" || !IsConfigured(s) || !s.supportsToolCall || s.kind != "openai-compatible")
                return null;
            return new OpenAiCompatibleToolAdapter(s.endpoint, s.model, () => ResolveKey(s));
        }

        public static string StatusSummary()
        {
            var s = ActiveSlot;
            if (s == null) return "模型：离线保底";
            return "模型：" + s.shortName + " · " + s.tier + (IsConfigured(s) ? " · 已就绪" : " · 未配置（回退离线）");
        }

        /// <summary>导出 3D 视点图 / 多视角参考给外部模型锁一致性；Editor 下真实抓帧，设备端只写清单避免 RT 限制。</summary>
        public static V5ReferenceManifest ExportViewpointReferences(string projectId = null)
        {
            var kernel = V5HarnessKernel.Shared;
            string proj = string.IsNullOrEmpty(projectId) ? kernel.ActiveProjectId() : projectId;
            string dir = Path.Combine(V5SubjectVault.ProjectDirectory(proj), "v5_reference");
            Directory.CreateDirectory(dir);
            var manifest = new V5ReferenceManifest
            {
                projectId = proj,
                provider = ActiveSlot != null ? ActiveSlot.id : "offline"
            };
            var canvas = kernel.CanvasFor(proj);
            var shots = canvas.NodesOfKind(V5NodeKinds.CameraShot);
            for (int i = 0; i < shots.Count; i++) manifest.shotIds.Add(shots[i].id);
            var subs = kernel.Vault.ListProject(proj);
            for (int i = 0; i < subs.Count; i++) if (subs[i] != null) manifest.subjects.Add(subs[i].displayName);

            if (!Application.isMobilePlatform && Camera.main != null)
            {
                var main = Camera.main;
                AddView(manifest, dir, main, "main", "主视点", "view_main.png");
                var rig = UnityEngine.Object.FindAnyObjectByType<Sp01ShotRig>();
                if (rig != null && rig.filmCamera != null)
                {
                    Vector3 pos = main.transform.position;
                    Quaternion rot = main.transform.rotation;
                    float fov = main.fieldOfView;
                    string prevCam = rig.ActiveCamera;
                    float prevTime = rig.TimeOf(prevCam);
                    try
                    {
                        rig.Cut("A", 0f);
                        main.transform.SetPositionAndRotation(rig.filmCamera.transform.position, rig.filmCamera.transform.rotation);
                        main.fieldOfView = rig.filmCamera.fieldOfView;
                        AddView(manifest, dir, main, "cam_a", "A 机位", "view_A.png");
                        rig.Cut("B", rig.bDuration);
                        main.transform.SetPositionAndRotation(rig.filmCamera.transform.position, rig.filmCamera.transform.rotation);
                        main.fieldOfView = rig.filmCamera.fieldOfView;
                        AddView(manifest, dir, main, "cam_b", "B 机位", "view_B.png");
                    }
                    finally
                    {
                        main.transform.SetPositionAndRotation(pos, rot);
                        main.fieldOfView = fov;
                        rig.Cut(prevCam, prevTime);
                    }
                }
            }
            manifest.manifestPath = Path.Combine(dir, "reference_manifest.json");
            File.WriteAllText(manifest.manifestPath, JsonUtility.ToJson(manifest, true));
            return manifest;
        }

        static void AddView(V5ReferenceManifest manifest, string dir, Camera cam, string id, string label, string fileName)
        {
            const int w = 960, h = 540;
            string path = Path.Combine(dir, fileName);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.Destroy(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.Destroy(rt);
            }
            manifest.views.Add(new V5ReferenceView { id = id, label = label, path = path, width = w, height = h });
        }
    }
}
