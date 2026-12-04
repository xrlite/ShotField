using System;
using System.IO;
using System.Threading.Tasks;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 导出与字节火山方舟 Seedance 2.5 对接控制器：
    /// 1) 导出本地 1080p 渲染参考包与成片清单；
    /// 2) 预留字节方舟 API Key / Model 配置与一键提交/轮询入口（Key 仅存本地安全路径）。
    /// </summary>
    public sealed class ExportAndSeedancePanel : MonoBehaviour
    {
        public string ModelId { get; set; } = "doubao-seedance-2-5-260628";
        public string LastStatus { get; private set; } = "就绪，可导出本地参考包或连接生成服务";
        public string LastTaskId { get; private set; } = "";

        private readonly SeedanceBridge _bridge = new SeedanceBridge();

        public void SaveArkKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) { LastStatus = "请填写生成服务密钥"; return; }
            string path = Path.Combine(Application.persistentDataPath, "ark_seedance.local.txt");
            try
            {
                File.WriteAllText(path, key.Trim());
                LastStatus = "密钥已保存在本机";
            }
            catch (IOException) { LastStatus = "密钥保存失败，请稍后重试"; }
            catch (UnauthorizedAccessException) { LastStatus = "密钥保存失败，请检查存储权限"; }
        }

        public string LoadArkKey()
        {
            string path = Path.Combine(Application.persistentDataPath, "ark_seedance.local.txt");
            return File.Exists(path) ? File.ReadAllText(path).Trim() : "";
        }

        public string ExportLocalReferencePackage()
        {
            Debug.Log("[UI-CLICK] ExportLocalBtn");
            var workbench = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include);
            var shot = workbench != null ? (workbench.SelectedShot ?? workbench.library?.Latest) : null;
            if (shot == null)
                return ReportExportError("先保存一个镜头，再导出参考包");
            if (workbench.monitor == null || workbench.monitor.sourceCamera == null || shot.camera == null)
                return ReportExportError("导出失败：找不到监看相机，无法生成参考帧");

            string outDir = Path.Combine(Application.persistentDataPath, "Exports");
            string path = Path.Combine(outDir,
                $"ShotField_{shot.shotId}_{DateTime.Now:yyyyMMdd_HHmm_ssfff}.zip");
            var tabletop = FindAnyObjectByType<TabletopDirector>();
            bool wasMiniature = tabletop != null && tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            try
            {
                if (wasMiniature) tabletop.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
                Directory.CreateDirectory(outDir);
                string message = SpatialStudioLayout.ExportDynamicOrStatic(workbench, shot, workbench.monitor, path);
                if (!ShotPackageExporter.VerifyZipPackage(path, out var entries) ||
                    !entries.Exists(entry => entry.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
                    return ReportExportError("导出失败：参考包校验未通过（缺少护照、清单或参考帧）");
                // 2026-11-29 视觉轮 C：绝对路径属开发细节，只写日志不上屏。
                Debug.Log($"[Export] 参考包已写入 {path}（{entries.Count} 项）｜{message}");
                ShotField.Core.AudioDirector.PlaySfx(ShotField.Core.SfxId.ExportComplete, transform.position);
                return LastStatus = "参考包已保存 · 在本机文件的 ShotField 文件夹";
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZIP] failed path={path} reason={ex.GetType().Name}: {ex.Message}");
                return ReportExportError("参考包未能保存，请检查存储空间后重试");
            }
            finally
            {
                if (wasMiniature) tabletop.SwitchMode(TabletopDirector.ScaleMode.TabletopMini);
            }
        }

        private string ReportExportError(string message)
        {
            Debug.Log($"[ZIP] {message}");
            ShotField.Core.AudioDirector.PlaySfx(ShotField.Core.SfxId.Error, transform.position);
            return LastStatus = message;
        }

        public async Task<string> SubmitOrPreviewSeedanceAsync(string prompt)
        {
            string key;
            try { key = LoadArkKey(); }
            catch (IOException) { return LastStatus = "读取密钥失败，请重新保存密钥"; }
            catch (UnauthorizedAccessException) { return LastStatus = "无法读取密钥，请检查存储权限"; }
            _bridge.ApiKey = key;
            _bridge.IsOfflineMock = string.IsNullOrEmpty(key);
            var req = new SeedanceTaskRequest
            {
                prompt = string.IsNullOrWhiteSpace(prompt) ? "电影感室内双人对话推镜，暖调台灯光影，16:9" : prompt,
                modelId = ModelId,
                resolution = "1080p",
                aspectRatio = "16:9",
                durationSeconds = 5f
            };
            var res = await _bridge.SubmitGenerationAsync(req);
            LastTaskId = res.taskId ?? "";
            return LastStatus = _bridge.IsOfflineMock
                ? "生成服务还没配置，可以先导出本地参考包"
                : res.status switch
                {
                    SeedanceTaskStatus.Queued => "已提交，等待生成",
                    SeedanceTaskStatus.Running => "已提交生成请求",
                    SeedanceTaskStatus.Completed => "生成完成",
                    _ => "提交失败，请检查生成服务设置后重试"
                };
        }
    }
}
