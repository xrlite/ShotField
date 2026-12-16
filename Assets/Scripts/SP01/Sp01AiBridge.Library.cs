// Sp01AiBridge 的素材库出口（partial）：AI 生成 → 落盘 GLB → 直接进统一目录。
//
// 为什么：用户要的是「生出来的模型直接放进素材库」，而不是生成完还要人去导一次。
// 链路：Tripo 文生 3D → GLB 落 persistentDataPath/TripoModels → Sp01AssetCatalog.AddRuntime
//       → 素材库面板下一帧自动出现（面板按目录条数变化重建）。
// Key 口径不变：只走环境变量或 persistentDataPath 凭据文件，不落 Assets、不进日志。

using System;
using System.IO;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01AiBridge
    {
        static string s_LastGenKey = "";
        static System.DateTime s_LastGenAt;

        /// <summary>生成一个模型并直接进素材库。离线或未配置 Key 时明确回执、不发请求。</summary>
        public void GenerateIntoLibrary(string prompt, string style, string group, string displayName,
                                        float sandboxHeight = 0.18f)
        {
            // 单飞 + 同预设冷却：2026-12-12 实测一次点击触发了 5 次提交（白烧 120 额度），
            // 根因未完全定位，先在出口堵住重复提交，避免再烧额度。
            if (Paused) { Cite("[SP01AI] 素材库生成｜AI 已暂停，未发起请求"); return; }
            if (tripoBusy) { Cite("[SP01AI] 素材库生成｜已有生成在进行，忽略本次请求"); return; }
            string key = style + "/" + group + "/" + displayName;
            if (key == s_LastGenKey && (System.DateTime.UtcNow - s_LastGenAt).TotalSeconds < 60)
            {
                Cite("[SP01AI] 素材库生成｜同一预设 60 秒内不重复提交");
                return;
            }
            s_LastGenKey = key;
            s_LastGenAt = System.DateTime.UtcNow;

            SnapshotConfig();
            if (forceOffline) { Cite("[SP01AI] 素材库生成｜强制离线，未发起请求"); return; }
            if (!tripoConfigured)
            {
                Cite("[SP01AI] 素材库生成｜未配置 Tripo Key，未发起请求");
                Cite("[SP01AI] 配置口径：环境变量 SHOTFIELD_TRIPO_KEY，或 persistentDataPath/ai_credentials.json 的 tripo 段");
                return;
            }
            GenerateIntoLibraryAsync(prompt, style, group, displayName, sandboxHeight);
        }

        async void GenerateIntoLibraryAsync(string prompt, string style, string group, string displayName,
                                             float sandboxHeight)
        {
            tripoBusy = true;
            string expectedProjectId = Sp01Projects.CurrentId;
            try
            {
                var adapter = new TripoModelAdapter();
                Cite("[SP01AI] 素材库生成｜提交 " + style + "/" + group + "｜" + prompt);
                var res = await adapter.GenerateModelAsync(prompt, "sp01_lib_" + DateTime.Now.ToString("HHmmss") + ".glb");
                if (this == null || Paused || !string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                {
                    Cite("[SP01AI] STALE 素材库生成结果已隔离，不写入当前作品。");
                    return;
                }
                lastTripo = res;
                if (string.IsNullOrEmpty(res.localModelPath) || !File.Exists(res.localModelPath))
                {
                    Cite("[SP01AI] 素材库生成｜未拿到模型文件 status=" + res.status + "｜" + res.message);
                    return;
                }
                var e = Sp01AssetCatalog.AddRuntime(displayName, style, group, res.localModelPath, sandboxHeight);
                // 旁挂元数据：重启后靠它把模型收回素材库，生成结果不随会话丢失。
                File.WriteAllText(res.localModelPath + ".json", JsonUtility.ToJson(new Sp01AssetCatalog.GenMeta
                {
                    displayName = displayName, style = style, group = group, sandboxHeight = sandboxHeight
                }));
                Cite("[SP01AI] 素材库生成｜已进目录 " + e.id + "「" + displayName + "」 bytes=" + SizeOf(res.localModelPath));
            }
            catch (TripoException ex)
            {
                if (this != null && !Paused && string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                    Cite("[SP01AI] 素材库生成失败｜" + ex.ErrorCode + "｜" + ex.Message);
            }
            catch (Exception ex)
            {
                if (this != null && !Paused && string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                    Cite("[SP01AI] 素材库生成异常｜" + ex.GetType().Name + " " + ex.Message);
            }
            finally { tripoBusy = false; }
        }
    }
}
