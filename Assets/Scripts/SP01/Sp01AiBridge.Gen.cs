// Sp01AiBridge 的生成出口（partial）：Seedance 视频 + Tripo 3D。
//
// 口径说明（与 AGENTS 第 7 条、本段任务书一致）：
//   Tripo   —— 配置走 LocalAiConfig.LoadTripo()（环境变量 SHOTFIELD_TRIPO_KEY 或
//              persistentDataPath/ai_credentials.json 的 tripo 段）。Key 不落 Assets、不进日志。
//   Seedance —— Core 的 LocalAiConfig 没有 seedance 段，既有实现（RuntimeUI 的 ExportAndSeedancePanel）
//              自己持有一个 key 文件。为了不新增第二套凭据口径，SP01 默认只走离线沙盒；
//              要在线必须由调用方显式注入（PreviewSeedanceOnline），本文件不读也不写任何 key 文件。
//
// 离线沙盒不产生视频产物，也不伪造成片：SeedanceBridge 的既有语义就是 Queued + 无 URL。

using System;
using System.IO;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01AiBridge
    {
        [Header("生成入口")]
        [Tooltip("五幕管线取哪一幕的提示词模板")]
        public ProductionAct act = ProductionAct.Act2_Shooting;
        [Tooltip("SP01 现有表演是 3 秒；Core 在线通道会把时长夹到 4~30 秒")]
        [Range(1f, 30f)] public float clipSeconds = 3f;

        [NonSerialized] public SeedanceTaskResult lastSeedance;
        [NonSerialized] public TripoModelResult lastTripo;
        [NonSerialized] public string lastSeedanceNote = "未运行";
        [NonSerialized] public string lastTripoNote = "未运行";
        [NonSerialized] public string lastClayRefPath = "";
        public bool seedanceBusy;
        public bool tripoBusy;

        /// <summary>Seedance 预览入口（离线沙盒）：不读 Key、不发网络请求、不产生视频。</summary>
        public void PreviewSeedance()
        {
            LastReport.Clear();
            BindOwners();
            SnapshotConfig();
            if (Paused)
            {
                lastSeedanceNote = "已暂停：未发起 Seedance 请求";
                Cite("[SP01AI] Seedance 预览｜" + lastSeedanceNote);
                return;
            }
            PreviewSeedanceAsync(null);
        }

        /// <summary>Seedance 在线入口：key 由调用方运行时注入，本组件不持久化、不落 Assets。</summary>
        public void PreviewSeedanceOnline(string apiKey)
        {
            LastReport.Clear();
            BindOwners();
            SnapshotConfig();
            if (Paused)
            {
                lastSeedanceNote = "已暂停：未发起 Seedance 请求";
                Cite("[SP01AI] Seedance 在线入口｜" + lastSeedanceNote);
                return;
            }
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                lastSeedanceNote = "未注入 Key，未发起请求";
                Cite("[SP01AI] Seedance 在线入口｜" + lastSeedanceNote);
                return;
            }
            PreviewSeedanceAsync(apiKey);
        }

        async void PreviewSeedanceAsync(string apiKey)
        {
            seedanceBusy = true;
            string expectedProjectId = Sp01Projects.CurrentId;
            try
            {
                bool online = !forceOffline && !string.IsNullOrWhiteSpace(apiKey);
                lastClayRefPath = PersistClayRef();

                // 五幕管线复用 Core：解析器强制离线，只借它的提示词模板与机位语汇。
                var pipeline = new FiveActsProductionPipeline(
                    DeepSeekConfig.CreateParser(true), new SeedanceBridge { IsOfflineMock = true });
                var shot = director != null ? director.Snapshot("A") : null;
                var req = shot != null
                    ? pipeline.GenerateSeedanceRequest(act, shot, lastClayRefPath)
                    : pipeline.GenerateSeedanceRequest(act, lastClayRefPath);
                req.durationSeconds = Mathf.Clamp(clipSeconds, 1f, 30f);

                Cite("[SP01AI] Seedance 请求｜act=" + act + " shot=" + req.shotId
                     + " 时长=" + req.durationSeconds + "s 比例=" + req.aspectRatio
                     + " 模式=" + (online ? "在线" : "离线沙盒"));
                Cite("[SP01AI] 提示词｜" + req.prompt);
                if (!string.IsNullOrEmpty(lastClayRefPath))
                    Cite("[SP01AI] 白模参考图 path=" + lastClayRefPath
                         + " bytes=" + new FileInfo(lastClayRefPath).Length
                         + "（在线通道只接受 http URL，本地图未上行）");

                var bridge = new SeedanceBridge { IsOfflineMock = !online, ApiKey = apiKey ?? "" };
                var res = await bridge.SubmitGenerationAsync(req);
                if (this == null || Paused || !string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                {
                    Cite("[SP01AI] STALE Seedance 异步回执已隔离，不覆盖当前作品。");
                    return;
                }
                lastSeedance = res;
                lastSeedanceNote = "status=" + res.status + " taskId=" + res.taskId
                                   + " video=" + (string.IsNullOrEmpty(res.videoUrl) ? "无" : res.videoUrl);
                Cite("[SP01AI] Seedance 回执｜" + lastSeedanceNote + "｜" + res.message);
                if (res.status == SeedanceTaskStatus.Queued && string.IsNullOrEmpty(res.videoUrl))
                    Cite("[SP01AI] 离线沙盒：无视频产物（参考包仍由 Sp01ExportBridge 出）");
            }
            catch (Exception ex)
            {
                if (this != null && !Paused && string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                {
                    lastSeedanceNote = "异常 " + ex.GetType().Name;
                    Cite("[SP01AI] Seedance 失败｜" + lastSeedanceNote + " " + ex.Message);
                }
            }
            finally { seedanceBusy = false; }
        }

        /// <summary>Tripo 预览入口：未配置 Key 时明确回执并不发请求（GenerateModelAsync 会抛 NotConfigured）。</summary>
        public void PreviewTripo(string prompt = null)
        {
            LastReport.Clear();
            BindOwners();
            SnapshotConfig();
            string text = string.IsNullOrWhiteSpace(prompt)
                ? "一盏手持纸灯笼，暖琥珀光，低面数，一米高"
                : prompt;

            if (Paused)
            {
                lastTripoNote = "已暂停：未发起 Tripo 请求";
                Cite("[SP01AI] Tripo 预览｜" + lastTripoNote);
                return;
            }
            if (forceOffline)
            {
                lastTripoNote = "强制离线：未发起 Tripo 请求（本地无离线模型库）";
                Cite("[SP01AI] Tripo 预览｜" + lastTripoNote);
                return;
            }
            if (!tripoConfigured)
            {
                lastTripoNote = "未配置 Tripo Key（LocalAiConfig），未发起请求";
                Cite("[SP01AI] Tripo 预览｜" + lastTripoNote);
                Cite("[SP01AI] 配置口径：环境变量 SHOTFIELD_TRIPO_KEY，或 persistentDataPath/ai_credentials.json 的 tripo 段");
                return;
            }
            PreviewTripoAsync(text);
        }

        async void PreviewTripoAsync(string prompt)
        {
            tripoBusy = true;
            string expectedProjectId = Sp01Projects.CurrentId;
            try
            {
                var adapter = new TripoModelAdapter();
                Cite("[SP01AI] Tripo 提交｜provider=" + adapter.ProviderId + " prompt=" + prompt);
                var res = await adapter.GenerateModelAsync(prompt, "sp01_ai_preview.glb");
                if (this == null || Paused || !string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                {
                    Cite("[SP01AI] STALE Tripo 异步回执已隔离，不覆盖当前作品。");
                    return;
                }
                lastTripo = res;
                lastTripoNote = "status=" + res.status + " taskId=" + res.taskId
                                + " path=" + (string.IsNullOrEmpty(res.localModelPath) ? "无" : res.localModelPath)
                                + " bytes=" + SizeOf(res.localModelPath);
                Cite("[SP01AI] Tripo 回执｜" + lastTripoNote + "｜" + res.message);
            }
            catch (TripoException ex)
            {
                if (this != null && !Paused && string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                {
                    lastTripoNote = "Tripo 失败 " + ex.ErrorCode;
                    Cite("[SP01AI] Tripo 失败｜" + lastTripoNote + "｜" + ex.Message);
                }
            }
            catch (Exception ex)
            {
                if (this != null && !Paused && string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                {
                    lastTripoNote = "Tripo 异常 " + ex.GetType().Name;
                    Cite("[SP01AI] Tripo 异常｜" + lastTripoNote + " " + ex.Message);
                }
            }
            finally { tripoBusy = false; }
        }

        /// <summary>把当前影视机位的一帧白模存成独立 PNG，作为生成请求的参考图凭据。</summary>
        string PersistClayRef()
        {
            try
            {
                if (exportBridge == null) return "";
                var png = exportBridge.GrabClayFrame();
                if (png == null || png.Length == 0) return "";
                Directory.CreateDirectory(AiRoot);
                string path = Path.Combine(AiRoot, "SP01_clay_ref.png");
                File.WriteAllBytes(path, png);
                return path;
            }
            catch (Exception ex)
            {
                Cite("[SP01AI] 白模参考帧落盘失败：" + ex.GetType().Name);
                return "";
            }
        }

        static string SizeOf(string path)
        {
            try { return string.IsNullOrEmpty(path) || !File.Exists(path) ? "0" : new FileInfo(path).Length.ToString(); }
            catch { return "0"; }
        }
    }
}
