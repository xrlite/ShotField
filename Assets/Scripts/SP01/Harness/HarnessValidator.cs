// Harness 严格入参校验与意图摘要：与 contract.v01.json (sf.draft.1) 约束一致。
// 拒绝未知字段、自批字段、越界坐标/角度/FOV、非单调时间戳、非规范 ID 与外部路径注入。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ShotField.SP01.Harness
{
    public static class HarnessValidator
    {
        static readonly Regex IdRegex = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,95}$", RegexOptions.Compiled);
        static readonly Regex VersionRegex = new Regex(@"^[0-9a-f]{64}$", RegexOptions.Compiled);
        static readonly Regex TitleRegex = new Regex(@"^[^\u0000-\u001F\u007F]{1,64}$", RegexOptions.Compiled);

        public static bool IsValidId(string s) => !string.IsNullOrEmpty(s) && IdRegex.IsMatch(s);
        public static bool IsValidVersion(string s) => !string.IsNullOrEmpty(s) && VersionRegex.IsMatch(s);
        public static bool IsValidTitle(string s) => !string.IsNullOrEmpty(s) && TitleRegex.IsMatch(s);
        public static bool IsFiniteRange(float v, float min, float max) =>
            !float.IsNaN(v) && !float.IsInfinity(v) && v >= min && v <= max;

        public static bool ValidatePoint(Point3Dto p) => p != null
            && IsFiniteRange(p.x, -1000f, 1000f)
            && IsFiniteRange(p.y, -1000f, 1000f)
            && IsFiniteRange(p.z, -1000f, 1000f);

        public static bool ValidateEnvelope(HarnessRequest req, out HarnessErrorCode code, out string msg)
        {
            code = HarnessErrorCode.INVALID;
            if (req == null) { msg = "请求为空"; return false; }
            if (req.protocol != "sf.draft.1") { msg = "不支持的协议"; return false; }
            if (!IsValidId(req.projectId) || !IsValidId(req.taskId) || !IsValidId(req.requestId))
            {
                msg = "projectId / taskId / requestId 格式非法";
                return false;
            }
            if (!IsValidVersion(req.baseVersion)) { msg = "baseVersion 必须为 64 位小写十六进制"; return false; }
            if (req.intent == null || !HarnessToolNames.IsKnown(req.intent.tool))
            {
                msg = "未知或未授权的工具";
                return false;
            }
            return ValidateIntent(req.intent, out code, out msg);
        }

        public static bool ValidateIntent(HarnessIntent intent, out HarnessErrorCode code, out string msg)
        {
            code = HarnessErrorCode.INVALID;
            msg = "";
            switch (intent.tool)
            {
                case HarnessToolNames.SceneRead:
                    if (intent.offset < 0) { msg = "offset 不可为负"; return false; }
                    return true;

                case HarnessToolNames.ObjectSpawn:
                    if (!IsValidId(intent.assetId)) { msg = "assetId 非法"; return false; }
                    if (!string.IsNullOrEmpty(intent.entityId)) { msg = "禁止模型指定 entityId"; return false; }
                    if (!IsValidTitle(intent.title)) { msg = "title 非法"; return false; }
                    if (!ValidatePoint(intent.position)) { msg = "position 越界或非有限数"; return false; }
                    if (!IsFiniteRange(intent.yawDeg, -180f, 180f)) { msg = "yawDeg 须在 [-180, 180]"; return false; }
                    return true;

                case HarnessToolNames.ObjectMove:
                    if (!IsValidId(intent.entityId)) { msg = "entityId 非法"; return false; }
                    if (!ValidatePoint(intent.position)) { msg = "position 越界或非有限数"; return false; }
                    if (!IsFiniteRange(intent.yawDeg, -180f, 180f)) { msg = "yawDeg 须在 [-180, 180]"; return false; }
                    return true;

                case HarnessToolNames.ActorSetRoute:
                    if (!IsValidId(intent.actorId)) { msg = "actorId 非法"; return false; }
                    if (!ValidatePoint(intent.from) || !ValidatePoint(intent.to)) { msg = "路径端点非法"; return false; }
                    return true;

                case HarnessToolNames.CameraSetTrajectory:
                    if (intent.camera != "A" && intent.camera != "B") { msg = "camera 仅限 A 或 B"; return false; }
                    if (intent.keys == null || intent.keys.Count < 2 || intent.keys.Count > 64)
                    {
                        msg = "轨迹关键点数须在 2–64 之间";
                        return false;
                    }
                    if (!IsFiniteRange(intent.keys[0].seconds, 0f, 0f)) { msg = "首关键点 seconds 必须为 0"; return false; }
                    for (int i = 0; i < intent.keys.Count; i++)
                    {
                        var k = intent.keys[i];
                        if (k == null || !ValidatePoint(k.position)
                            || !IsFiniteRange(k.seconds, 0f, 600f)
                            || !IsFiniteRange(k.yawDeg, -180f, 180f)
                            || !IsFiniteRange(k.pitchDeg, -89f, 89f)
                            || !IsFiniteRange(k.fovDeg, 12f, 90f))
                        {
                            msg = "轨迹关键点参数越界";
                            return false;
                        }
                        if (i > 0 && k.seconds <= intent.keys[i - 1].seconds)
                        {
                            msg = "轨迹关键点时间必须严格递增";
                            return false;
                        }
                    }
                    return true;

                case HarnessToolNames.ProjectSave:
                    return true;

                case HarnessToolNames.QaVerify:
                    if (intent.camera != "A" && intent.camera != "B") { msg = "camera 仅限 A 或 B"; return false; }
                    return true;

                case HarnessToolNames.CanvasPlan:
                    if (string.IsNullOrWhiteSpace(intent.instruction) && string.IsNullOrWhiteSpace(intent.title))
                    { msg = "canvas.plan 需要 instruction 或 title"; return false; }
                    if ((intent.instruction ?? "").Length > 2000) { msg = "instruction 过长"; return false; }
                    if (!string.IsNullOrEmpty(intent.nodeId) && !IsValidId(intent.nodeId)) { msg = "nodeId 非法"; return false; }
                    return true;

                case HarnessToolNames.SubjectRegister:
                    if (string.IsNullOrWhiteSpace(intent.title)) { msg = "subject.register 需要主体名称"; return false; }
                    if (!IsValidTitle(intent.title)) { msg = "主体 title 非法"; return false; }
                    if (!string.IsNullOrEmpty(intent.subjectId) && !IsValidId(intent.subjectId)) { msg = "subjectId 非法"; return false; }
                    if (!string.IsNullOrEmpty(intent.assetId) && !IsValidId(intent.assetId)) { msg = "assetId 非法"; return false; }
                    if (intent.paletteHex != null)
                    {
                        for (int i = 0; i < intent.paletteHex.Count; i++)
                            if (!IsValidHex(intent.paletteHex[i])) { msg = "paletteHex 非法"; return false; }
                    }
                    return true;

                case HarnessToolNames.MeshParametric:
                    if ((intent.payloadJson ?? "").Length > 4096) { msg = "payloadJson 过长"; return false; }
                    if (!string.IsNullOrEmpty(intent.nodeId) && !IsValidId(intent.nodeId)) { msg = "nodeId 非法"; return false; }
                    return true;

                case HarnessToolNames.TimelineAutoCut:
                    if (float.IsNaN(intent.targetDurationSeconds) || float.IsInfinity(intent.targetDurationSeconds)
                        || intent.targetDurationSeconds < 0f || intent.targetDurationSeconds > 600f)
                    { msg = "targetDurationSeconds 须在 [0, 600]"; return false; }
                    return true;
            }
            msg = "未知工具";
            return false;
        }

        /// <summary>规范意图摘要（幂等重放与审批绑定用）：按统一格式串求 SHA-256。</summary>
        public static string IntentDigest(HarnessIntent i)
        {
            if (i == null) return "";
            var sb = new StringBuilder();
            sb.Append(i.tool).Append('|').Append(i.offset).Append('|')
              .Append(i.assetId).Append('|').Append(i.title).Append('|')
              .Append(i.entityId).Append('|').Append(i.actorId).Append('|')
              .Append(i.camera).Append('|').Append(F(i.yawDeg)).Append('|');
            AppendPt(sb, i.position);
            AppendPt(sb, i.from);
            AppendPt(sb, i.to);
            if (i.keys != null)
            {
                for (int k = 0; k < i.keys.Count; k++)
                {
                    var p = i.keys[k];
                    sb.Append(';').Append(F(p.seconds)).Append(',');
                    AppendPt(sb, p.position);
                    sb.Append(F(p.yawDeg)).Append(',').Append(F(p.pitchDeg)).Append(',').Append(F(p.fovDeg));
                }
            }
            sb.Append('|').Append(i.instruction ?? "").Append('|').Append(i.nodeId ?? "").Append('|')
              .Append(i.subjectId ?? "").Append('|').Append(i.subjectKind ?? "").Append('|')
              .Append(i.rhythm ?? "").Append('|').Append(F(i.targetDurationSeconds)).Append('|')
              .Append(i.payloadJson ?? "").Append('|');
            if (i.paletteHex != null)
                for (int k = 0; k < i.paletteHex.Count; k++) sb.Append(i.paletteHex[k]).Append(',');
            return Sha256Hex(sb.ToString());
        }

        static readonly Regex HexRegex = new Regex(@"^#?[0-9A-Fa-f]{3}([0-9A-Fa-f]{3})?([0-9A-Fa-f]{2})?$", RegexOptions.Compiled);
        public static bool IsValidHex(string s) => !string.IsNullOrEmpty(s) && HexRegex.IsMatch(s.Trim());

        public static string Sha256Hex(string input)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? ""));
                var sb = new StringBuilder(64);
                for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static string F(float v) => v.ToString("G9", CultureInfo.InvariantCulture);
        static void AppendPt(StringBuilder sb, Point3Dto p)
        {
            if (p == null) { sb.Append("null|"); return; }
            sb.Append(F(p.x)).Append(',').Append(F(p.y)).Append(',').Append(F(p.z)).Append('|');
        }

        public static bool RejectExtraArgs(Dictionary<string, object> rawArgs, params string[] allowed)
        {
            if (rawArgs == null) return false;
            var allow = new HashSet<string>(allowed, StringComparer.Ordinal);
            foreach (var k in rawArgs.Keys)
                if (!allow.Contains(k)) return true;
            return false;
        }
    }
}
