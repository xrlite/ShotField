using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ShotField.SP01.Harness
{
    public sealed partial class OpenAiCompatibleToolAdapter
    {
        public static List<ProposedStep> ParseToolPlanResponse(string raw)
        {
            var result = new List<ProposedStep>();
            if (string.IsNullOrWhiteSpace(raw) || raw.Length > 262144) return result;
            try
            {
                if (!(ReadJson(Unfence(raw)) is JObject root)) return result;
                if (root["choices"] != null)
                {
                    if (!(root["choices"] is JArray choices) || choices.Count == 0 ||
                        !(choices[0] is JObject choice) || !(choice["message"] is JObject message) ||
                        message["content"]?.Type != JTokenType.String ||
                        !(ReadJson(Unfence((string)message["content"])) is JObject decoded)) return result;
                    root = decoded;
                }

                if (root.Count != 1 || !(root["steps"] is JArray steps) || steps.Count > 16) return result;
                foreach (var token in steps)
                {
                    if (!(token is JObject item) || item.Count != 2 || item["rationale"]?.Type != JTokenType.String ||
                        !(item["intent"] is JObject wire) || wire["tool"]?.Type != JTokenType.String)
                        return new List<ProposedStep>();
                    string reason = (string)item["rationale"];
                    if (string.IsNullOrWhiteSpace(reason) || reason.Length > 400)
                        return new List<ProposedStep>();
                    var flat = (JObject)wire.DeepClone();
                    if (wire["arguments"] != null)
                    {
                        if (wire.Count != 2 || !(wire["arguments"] is JObject arguments) || arguments["tool"] != null)
                            return new List<ProposedStep>();
                        flat = (JObject)arguments.DeepClone();
                        flat.Add("tool", (string)wire["tool"]);
                    }
                    if (!HasIntentShape(flat)) return new List<ProposedStep>();
                    var intent = flat.ToObject<HarnessIntent>();
                    if (!HarnessValidator.ValidateIntent(intent, out _, out _)) return new List<ProposedStep>();
                    result.Add(new ProposedStep { rationale = reason, intent = intent });
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is ArgumentException || ex is OverflowException || ex is InvalidOperationException)
            {
                result.Clear();
            }
            return result;
        }

        static JToken ReadJson(string s)
        {
            using var reader = new JsonTextReader(new StringReader(s)) { MaxDepth = 24, DateParseHandling = DateParseHandling.None };
            var token = JToken.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            return reader.Read() ? null : token;
        }

        static string Unfence(string text)
        {
            string s = text.Trim().TrimStart('\uFEFF').Trim();
            if (!s.StartsWith("```", StringComparison.Ordinal)) return s;
            int firstLine = s.IndexOf('\n');
            if (firstLine < 0 || !s.EndsWith("```", StringComparison.Ordinal)) return "";
            string marker = s.Substring(3, firstLine - 3).Trim();
            if (marker.Length != 0 && !marker.Equals("json", StringComparison.OrdinalIgnoreCase)) return "";
            return s.Substring(firstLine + 1, s.Length - firstLine - 4).Trim();
        }

        static bool HasIntentShape(JObject o)
        {
            switch ((string)o["tool"])
            {
                case HarnessToolNames.ObjectSpawn:
                    return o.Count == 5 && Str(o["assetId"]) && Str(o["title"]) && Point(o["position"]) && Num(o["yawDeg"]);
                case HarnessToolNames.ObjectMove:
                    return o.Count == 4 && Str(o["entityId"]) && Point(o["position"]) && Num(o["yawDeg"]);
                case HarnessToolNames.ActorSetRoute:
                    return o.Count == 4 && Str(o["actorId"]) && Point(o["from"]) && Point(o["to"]);
                case HarnessToolNames.CameraSetTrajectory:
                    if (o.Count != 3 || !Str(o["camera"]) || !(o["keys"] is JArray keys) || keys.Count > 64) return false;
                    foreach (var k in keys)
                        if (!(k is JObject p) || p.Count != 5 || !Num(p["seconds"]) || !Point(p["position"]) ||
                            !Num(p["yawDeg"]) || !Num(p["pitchDeg"]) || !Num(p["fovDeg"])) return false;
                    return true;
                case HarnessToolNames.SceneRead:
                    return o.Count == 1 || (o.Count == 2 && o["offset"]?.Type == JTokenType.Integer);
                case HarnessToolNames.QaVerify:
                    return o.Count == 2 && Str(o["camera"]);
                case HarnessToolNames.ProjectSave:
                    return o.Count == 1;
                default:
                    return false;
            }
        }

        static bool Str(JToken t) => t?.Type == JTokenType.String;
        static bool Num(JToken t) => t?.Type == JTokenType.Integer || t?.Type == JTokenType.Float;
        static bool Point(JToken t) => t is JObject p && p.Count == 3 && Num(p["x"]) && Num(p["y"]) && Num(p["z"]);
    }
}
