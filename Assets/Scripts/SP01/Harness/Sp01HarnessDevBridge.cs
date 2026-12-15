// 开发侧 MCP 通道（仅 Editor，绝不进设备包）：
// 与 Tools/Harness/shotfield_mcp_server.mjs 通过 Temp/harness/*.request.json 交换请求/回执。
// 安全边界：固定目录、固定 7 个受控工具、无 shell/任意文件/C# 执行；默认不轮询（需 enabled 文件）；
// L2/L3 写入仍必须由人类在 Unity 菜单「批准最近一次 AI 修改请求」签发一次性审批，外部 Agent 不能自批。
#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    [InitializeOnLoad]
    public static class Sp01HarnessDevBridge
    {
        const string kEnabledFile = "enabled";
        static double s_NextTick;
        static string s_Dir;
        static PendingApproval s_Pending;

        sealed class PendingApproval
        {
            public string projectId, version;
            public HarnessIntent intent;
            public string summary;
        }

        [Serializable]
        sealed class BridgeResponse
        {
            public bool ok;
            public string error = "";
            public string receiptJson = "";
            public string resultJson = "";
            public string projectId = "", version = "", undoCount = "0", playing = "0";
        }

        static Sp01HarnessDevBridge()
        {
            EditorApplication.update += OnUpdate;
        }

        static string Dir
        {
            get
            {
                if (string.IsNullOrEmpty(s_Dir))
                    s_Dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Temp", "harness");
                return s_Dir;
            }
        }

        static void OnUpdate()
        {
            if (EditorApplication.timeSinceStartup < s_NextTick) return;
            s_NextTick = EditorApplication.timeSinceStartup + 0.25;
            try
            {
                if (!File.Exists(Path.Combine(Dir, kEnabledFile))) return;
                var files = Directory.GetFiles(Dir, "*.request.json");
                int budget = 4;
                foreach (var f in files)
                {
                    if (budget-- <= 0) break;
                    Process(f);
                }
            }
            catch (Exception e) { Debug.LogWarning("[HarnessDev] tick: " + e.GetType().Name + " " + e.Message); }
        }

        static void Process(string file)
        {
            string id = Path.GetFileName(file).Replace(".request.json", "");
            string body;
            try { body = File.ReadAllText(file); File.Delete(file); }
            catch { return; } // 另一个进程正在写：下一轮再试（删除失败则保留）
            var resp = new BridgeResponse();
            try
            {
                var probe = JsonUtility.FromJson<BridgeProbe>(body);
                if (probe != null && probe.op == "status") FillStatus(resp);
                else Execute(body, resp);
            }
            catch (Exception e) { resp.ok = false; resp.error = e.GetType().Name + ": " + e.Message; }
            WriteResponse(id, resp);
        }

        [Serializable] sealed class BridgeProbe { public string op = ""; }

        static void FillStatus(BridgeResponse resp)
        {
            resp.ok = true;
            resp.playing = EditorApplication.isPlaying ? "1" : "0";
            if (!EditorApplication.isPlaying) { resp.error = "NOT_PLAYING"; return; }
            var exec = Sp01HarnessExecutor.Shared;
            resp.projectId = exec.ActiveProjectId();
            resp.version = exec.CurrentVersion();
            resp.undoCount = exec.State.UndoCount.ToString();
        }

        static void Execute(string body, BridgeResponse resp)
        {
            if (!EditorApplication.isPlaying) { resp.ok = false; resp.error = "NOT_PLAYING"; return; }
            HarnessRequest req;
            try { req = JsonUtility.FromJson<HarnessRequest>(body); }
            catch (Exception e) { resp.ok = false; resp.error = "BAD_JSON " + e.Message; return; }
            if (req == null || req.intent == null) { resp.ok = false; resp.error = "BAD_REQUEST"; return; }

            var exec = Sp01HarnessExecutor.Shared;
            var receipt = exec.Execute(req);
            resp.ok = true; // 传输成功；业务成败看 receipt.ok
            resp.receiptJson = JsonUtility.ToJson(ReceiptLite.From(receipt));
            resp.resultJson = receipt.resultData != null ? JsonUtility.ToJson(receipt.resultData) : "";
            resp.projectId = exec.ActiveProjectId();
            resp.version = exec.CurrentVersion();
            resp.undoCount = exec.State.UndoCount.ToString();

            if (!receipt.ok && receipt.error != null && receipt.error.code == nameof(HarnessErrorCode.APPROVAL_REQUIRED))
            {
                s_Pending = new PendingApproval
                {
                    projectId = req.projectId,
                    version = req.baseVersion,
                    intent = req.intent,
                    summary = $"{req.intent.tool} {req.intent.entityId}{req.intent.actorId}{req.intent.camera}"
                };
                Debug.Log($"[HarnessDev] 待人类批准：{s_Pending.summary}（Unity 菜单 Tools/ShotField/Harness/批准最近一次 AI 修改请求）");
            }
        }

        static void WriteResponse(string id, BridgeResponse resp)
        {
            try
            {
                File.WriteAllText(Path.Combine(Dir, id + ".response.json"), JsonUtility.ToJson(resp));
            }
            catch (Exception e) { Debug.LogWarning("[HarnessDev] write response: " + e.Message); }
        }

        [MenuItem("Tools/ShotField/Harness/批准最近一次 AI 修改请求")]
        public static void ApproveLatest()
        {
            if (!EditorApplication.isPlaying) { Debug.LogWarning("[HarnessDev] 需在 Play Mode 下批准"); return; }
            if (s_Pending == null) { Debug.Log("[HarnessDev] 没有待批准的 AI 修改"); return; }
            var exec = Sp01HarnessExecutor.Shared;
            if (exec.CurrentVersion() != s_Pending.version)
            {
                Debug.LogWarning("[HarnessDev] 场景版本已变，旧审批作废；请让 Agent 重新 scene.read 后再发起");
                s_Pending = null;
                return;
            }
            exec.State.IssueApproval(s_Pending.projectId, s_Pending.version, s_Pending.intent, 1);
            Debug.Log($"[HarnessDev] 已批准（一次性）：{s_Pending.summary}");
            s_Pending = null;
        }

        [MenuItem("Tools/ShotField/Harness/打开通道目录")]
        public static void OpenDir()
        {
            Directory.CreateDirectory(Dir);
            EditorUtility.RevealInFinder(Dir);
        }

        [Serializable]
        sealed class ReceiptLite
        {
            public string protocol, projectId, taskId, requestId, baseVersion, observedVersion;
            public bool ok;
            public HarnessErrorDto error;
            public static ReceiptLite From(HarnessReceipt r) => new ReceiptLite
            {
                protocol = r.protocol, projectId = r.projectId, taskId = r.taskId, requestId = r.requestId,
                baseVersion = r.baseVersion, observedVersion = r.observedVersion, ok = r.ok, error = r.error
            };
        }
    }
}
#endif
