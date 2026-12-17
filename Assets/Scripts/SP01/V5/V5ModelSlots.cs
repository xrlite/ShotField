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
        public string track = "llm"; // llm（导演 AI）| 3d（3D 建模）| image（生图视觉）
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
        public string activeLlmId = "offline";
        public string active3DId = "builtin3d";
        public string activeImageId = "custom_image";
        public List<V5ModelSlot> slots = new List<V5ModelSlot>();
    }

    public static class V5ModelSlots
    {
        public static string StorageRootOverride;
        static V5ModelSlotsFile s_File;
        static bool s_Loaded;

        static readonly Dictionary<string, string[]> EndpointPresets = new Dictionary<string, string[]>
        {
            { "custom_llm", new[] { "https://api.deepseek.com/v1/chat/completions|deepseek-chat", "https://openrouter.ai/api/v1/chat/completions|custom-model", "http://127.0.0.1:11434/v1/chat/completions|qwen2.5" } },
            { "custom_3d", new[] { "https://your-3d-api.example/v1/mesh|custom-3d-v1", "http://127.0.0.1:8188/api/3d|local-3d" } },
            { "custom_image", new[] { "http://127.0.0.1:7860/sdapi/v1/txt2img|flux-or-sdxl", "https://your-image-api.example/v1/images/generations|custom-img" } },
            { "sd", new[] { "http://127.0.0.1:7860/sdapi/v1/txt2img|sdxl-local", "https://api.stability.ai/v1/generation|sd3-compatible" } },
            { "hunyuan3d", new[] { "https://api.hunyuan.cloud.tencent.com/v1/3d|hunyuan3d-2" } },
            { "tripo", new[] { "https://openapi.tripo3d.ai/v3|tripo-v3.1", "https://openapi.tripo3d.com/v3|tripo-v3.1-cn" } },
            { "jimeng", new[] { "https://ark.cn-beijing.volces.com/api/v3/chat/completions|doubao-seed", "https://visual.volcengineapi.com/v1/chat/completions|jimeng-3.0" } },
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
        public static V5ModelSlot ActiveLlmSlot => Find(Data.activeLlmId) ?? Find("offline");
        public static V5ModelSlot Active3DSlot => Find(Data.active3DId) ?? Find("builtin3d");
        public static V5ModelSlot ActiveImageSlot => Find(Data.activeImageId) ?? Find("custom_image");

        public static List<V5ModelSlot> SlotsOfTrack(string track)
        {
            var list = new List<V5ModelSlot>();
            var all = Data.slots;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && string.Equals(all[i].track, track, StringComparison.OrdinalIgnoreCase))
                    list.Add(all[i]);
            return list;
        }

        public static V5ModelSlot ActiveOfTrack(string track)
        {
            if (track == "3d") return Active3DSlot;
            if (track == "image") return ActiveImageSlot;
            return ActiveLlmSlot;
        }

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
                var existing = FindIn(file.slots, def.id);
                if (existing != null)
                {
                    existing.track = def.track;
                    existing.displayName = def.displayName;
                    existing.shortName = def.shortName;
                    existing.tier = def.tier;
                    existing.capabilityNote = def.capabilityNote;
                    continue;
                }
                file.slots.Add(def);
            }
            if (FindIn(file.slots, file.activeId) == null) file.activeId = "offline";
            if (FindIn(file.slots, file.activeLlmId) == null) file.activeLlmId = "offline";
            if (FindIn(file.slots, file.active3DId) == null) file.active3DId = "builtin3d";
            if (FindIn(file.slots, file.activeImageId) == null) file.activeImageId = "custom_image";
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
                // ── 导演 AI 轨（剧本 / 建景 / 剪辑编排，支持任意 OpenAI 兼容模型）──
                new V5ModelSlot
                {
                    id = "offline", displayName = "本地离线规划（免费）", shortName = "本地免费", tier = "免 Key",
                    track = "llm", kind = "offline", endpoint = "", model = "offline-rule", supportsToolCall = true,
                    capabilityNote = "无需联网与 Key，完整跑通建景、拍摄与 AI 粗剪"
                },
                new V5ModelSlot
                {
                    id = "custom_llm", displayName = "自定义开放接口（OpenAI 兼容）", shortName = "自定义 AI", tier = "开放接入",
                    track = "llm", kind = "openai-compatible", endpoint = "https://api.deepseek.com/v1/chat/completions",
                    model = "deepseek-chat", keyEnv = "SHOTFIELD_LLM_KEY", supportsToolCall = true, supportsMultimodal = true,
                    capabilityNote = "支持任意厂商与本地 Ollama：剪贴板粘贴 地址|模型|Key"
                },
                new V5ModelSlot
                {
                    id = "jimeng", displayName = "即梦 / 豆包（兼容预设）", shortName = "即梦 / 豆包", tier = "预设参考",
                    track = "llm", kind = "openai-compatible", endpoint = "https://ark.cn-beijing.volces.com/api/v3/chat/completions",
                    model = "doubao-seed", keyEnv = "SHOTFIELD_LLM_KEY", supportsToolCall = true,
                    supportsMultimodal = true, supportsImage = true,
                    capabilityNote = "中文剧本拆解、分镜规划与工具调用"
                },
                new V5ModelSlot
                {
                    id = "gpt", displayName = "GPT（兼容预设）", shortName = "GPT 预设", tier = "预设参考",
                    track = "llm", kind = "openai-compatible", endpoint = "https://api.openai.com/v1/chat/completions", model = "gpt-4.1",
                    keyEnv = "SHOTFIELD_OPENAI_KEY", supportsToolCall = true, supportsMultimodal = true,
                    capabilityNote = "复杂剧本拆解、多步自动建景与重拍提案"
                },
                new V5ModelSlot
                {
                    id = "claude", displayName = "Claude（兼容预设）", shortName = "Claude 预设", tier = "预设参考",
                    track = "llm", kind = "openai-compatible", endpoint = "https://api.anthropic.com/v1/chat/completions",
                    model = "claude-sonnet-4-20250514", keyEnv = "SHOTFIELD_CLAUDE_KEY", supportsToolCall = true,
                    supportsMultimodal = true,
                    capabilityNote = "长剧本理解与导演意图推理"
                },
                // ── 3D 建模轨（与对话 AI 独立 Key，不互相覆盖）──
                new V5ModelSlot
                {
                    id = "builtin3d", displayName = "内置参数建模（免费）", shortName = "内置建模", tier = "免 Key",
                    track = "3d", kind = "offline", endpoint = "", model = "parametric-v5", supports3D = true,
                    capabilityNote = "倒角 / 挤出 / 阵列 / 镜像 + 现有资产库，零成本搭景"
                },
                new V5ModelSlot
                {
                    id = "custom_3d", displayName = "自定义 3D 模型接口", shortName = "自定义 3D", tier = "开放接入",
                    track = "3d", kind = "mesh-api", endpoint = "https://your-3d-api.example/v1/mesh", model = "custom-3d-v1",
                    keyEnv = "SHOTFIELD_3D_KEY", supports3D = true,
                    capabilityNote = "自由接入任意 3D 生成服务，独立 Key，不与对话 AI 冲突"
                },
                new V5ModelSlot
                {
                    id = "hunyuan3d", displayName = "混元 3D（预设）", shortName = "混元 3D", tier = "预设参考",
                    track = "3d", kind = "mesh-api", endpoint = "https://api.hunyuan.cloud.tencent.com/v1/3d", model = "hunyuan3d-2",
                    keyEnv = "SHOTFIELD_HUNYUAN_KEY", supports3D = true,
                    capabilityNote = "独立 3D Key；生成角色/道具 GLB 回流资产库"
                },
                new V5ModelSlot
                {
                    id = "tripo", displayName = "Tripo 3D（预设）", shortName = "Tripo 3D", tier = "预设参考",
                    track = "3d", kind = "mesh-api", endpoint = "https://openapi.tripo3d.ai/v3", model = "tripo-v3.1",
                    keyEnv = "SHOTFIELD_TRIPO_KEY", supports3D = true,
                    capabilityNote = "独立 3D Key；图生 3D 与角色资产"
                },
                // ── 生图与视觉轨（与对话 AI / 3D 独立 Key）──
                new V5ModelSlot
                {
                    id = "custom_image", displayName = "自定义生图 / 视频接口", shortName = "自定义生图", tier = "开放接入",
                    track = "image", kind = "image-api", endpoint = "http://127.0.0.1:7860/sdapi/v1/txt2img", model = "flux-or-sdxl",
                    keyEnv = "SHOTFIELD_IMG_KEY", supportsImage = true,
                    capabilityNote = "自由接入本地 SD / ComfyUI / 即梦 3.0 等任意视觉接口"
                },
                new V5ModelSlot
                {
                    id = "sd", displayName = "Stable Diffusion（本地/API）", shortName = "SD 生图", tier = "预设参考",
                    track = "image", kind = "image-api", endpoint = "http://127.0.0.1:7860/sdapi/v1/txt2img", model = "sdxl-local",
                    keyEnv = "SHOTFIELD_SD_KEY", supportsImage = true,
                    capabilityNote = "配合镜场多视角参考图锁风格与构图一致性"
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
            if (slot == null) return "模型：未知项";
            Data.activeId = slot.id;
            if (slot.track == "3d") Data.active3DId = slot.id;
            else if (slot.track == "image") Data.activeImageId = slot.id;
            else Data.activeLlmId = slot.id;
            Save();
            return "已切换：" + slot.shortName
                   + (IsConfigured(slot) ? "（已就绪）" : "（未贴 Key，暂走本地免费）");
        }

        /// <summary>开放接入：支持剪贴板粘贴纯 Key，或粘贴「接口地址|模型名|Key」自定义任意未来模型。</summary>
        public static string PasteFromClipboardOrSync(string slotId)
        {
            var slot = Find(slotId);
            if (slot == null) return "未找到当前模型项";
            if (slot.kind == "offline") return slot.shortName + " 无需配置 Key，直接使用即可";
            string raw = (GUIUtility.systemCopyBuffer ?? "").Trim();
            if (!string.IsNullOrEmpty(raw) && !raw.Contains("\n"))
            {
                if (raw.Contains("|"))
                {
                    var parts = raw.Split('|');
                    if (parts.Length >= 3)
                    {
                        ConfigureSlot(slot.id, parts[0], parts[1], parts[2]);
                        return "已绑定自定义接口与 Key（" + slot.model + "）";
                    }
                }
                if (raw.Length >= 12 && !raw.Contains(" "))
                {
                    ConfigureSlot(slot.id, null, null, raw);
                    return "已将剪贴板 Key 存入本机（仅存本地，不上传）";
                }
            }
            return SyncLegacyCredential(slot.id);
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

        /// <summary>清空指定能力轨（llm / 3d / image）在本机保存的 Key，不影响其它轨。</summary>
        public static int ClearTrackKeys(string track)
        {
            int cleared = 0;
            var slots = Data.slots;
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                if (s == null || string.IsNullOrEmpty(s.apiKey)) continue;
                if (!string.Equals(s.track ?? "llm", track ?? "llm", StringComparison.OrdinalIgnoreCase)) continue;
                s.apiKey = "";
                cleared++;
            }
            if (cleared > 0) Save();
            return cleared;
        }

        /// <summary>本地连接检查：只校验 Key/地址/模型是否齐全，绝不发起任何付费或网络调用。</summary>
        public static string TestSlot(string slotId)
        {
            var slot = Find(slotId);
            if (slot == null) return "连接检查：未知模型项";
            if (slot.id == "offline" || slot.kind == "offline") return "连接检查：" + slot.shortName + " 本地运行，无需 Key";
            if (!HasKey(slot)) return "连接检查：还缺 Key，先点「粘贴 Key」";
            if (string.IsNullOrWhiteSpace(slot.endpoint) || !slot.endpoint.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return "连接检查：接口地址需以 http(s):// 开头";
            if (string.IsNullOrWhiteSpace(slot.model)) return "连接检查：还缺模型名（粘贴 地址|模型|Key）";
            return "连接检查：配置完整可用（仅本地校验，未发起付费调用）";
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

        /// <summary>按导演 AI 轨构造标准适配器（与 3D/生图轨独立）；未配置时回退离线规则。</summary>
        public static IHarnessModelAdapter BuildAdapter()
        {
            var s = ActiveLlmSlot;
            if (s == null || s.kind == "offline" || !IsConfigured(s) || !s.supportsToolCall || s.kind != "openai-compatible")
                return null;
            return new OpenAiCompatibleToolAdapter(s.endpoint, s.model, () => ResolveKey(s));
        }

        public static string StatusSummary()
        {
            var llm = ActiveLlmSlot;
            var m3d = Active3DSlot;
            return "AI：" + (llm != null ? llm.shortName : "本地免费")
                   + " · 3D：" + (m3d != null ? m3d.shortName : "内置建模");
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
