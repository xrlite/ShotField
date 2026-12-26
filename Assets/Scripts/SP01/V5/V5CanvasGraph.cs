// V5 无限画布节点图（纯数据模型）：Idea / Script / Subject / Stage / CameraShot / RoughCut。
// VR 口径：画布不是平面像素表，而是围绕用户的 2.5D 环绕弧面空间画布——每个节点携带空间锚点
// （弧角 / 距离米 / 眼高偏移 / 朝向 / 景深层），Step 2 可据此直接生成世界空间面板并支持
// Pull-into-Stage 抓进沙盘。支持有向连线、上游血缘、下游影响范围与 JSON 序列化。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public static class V5NodeKinds
    {
        public const string Idea = "Idea";
        public const string Script = "Script";
        public const string Subject = "Subject";
        public const string Stage = "Stage";
        public const string CameraShot = "CameraShot";
        public const string RoughCut = "RoughCut";
        public static readonly string[] All = { Idea, Script, Subject, Stage, CameraShot, RoughCut };

        public static string Normalize(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return Idea;
            string s = raw.Trim();
            if (s == Idea || s == Script || s == Subject || s == Stage || s == CameraShot || s == RoughCut) return s;
            string lower = s.ToLowerInvariant();
            if (lower.Contains("idea") || s.Contains("想法") || s.Contains("创意")) return Idea;
            if (lower.Contains("script") || s.Contains("剧本") || s.Contains("大纲")) return Script;
            if (lower.Contains("subject") || s.Contains("主体") || s.Contains("角色")) return Subject;
            if (lower.Contains("stage") || s.Contains("舞台") || s.Contains("场景")) return Stage;
            if (lower.Contains("shot") || lower.Contains("camera") || s.Contains("镜头") || s.Contains("机位")) return CameraShot;
            if (lower.Contains("rough") || lower.Contains("cut") || s.Contains("粗剪") || s.Contains("时间线")) return RoughCut;
            return Idea;
        }
    }

    [Serializable]
    public sealed class V5SpatialAnchor
    {
        public float arcDeg;                 // 相对用户正前方的水平弧角（度），建议 [-70, 70]
        public float radiusMeters = 1.15f;   // 距用户距离（米）
        public float heightOffsetMeters;     // 相对眼高的垂直偏移（米）
        public float panelYawDeg;            // 面板朝向（度），朝向用户时约等于 arcDeg
        public float depthLayer;             // 景深层：0 为主弧面，负值更靠后

        /// <summary>转成以用户眼位为原点、面向 +Z 的本地坐标（米），供空间面板布局使用。</summary>
        public Vector3 LocalPosition()
        {
            float a = arcDeg * Mathf.Deg2Rad;
            float r = Mathf.Max(0.2f, radiusMeters + depthLayer);
            return new Vector3(Mathf.Sin(a) * r, heightOffsetMeters, Mathf.Cos(a) * r);
        }
    }

    [Serializable]
    public sealed class V5CanvasNode
    {
        public string id = "";
        public string kind = V5NodeKinds.Idea;
        public string title = "";
        public string body = "";
        public string subjectId = "";
        public string assetId = "";
        public string camera = "A";
        public float durationSeconds = 4f;
        public int order;
        public bool locked;
        public V5SpatialAnchor anchor = new V5SpatialAnchor();
        public string resultRef = "";
    }

    [Serializable]
    public sealed class V5CanvasEdge
    {
        public string id = "";
        public string from = "";
        public string to = "";
        public string relation = "derives";
    }

    [Serializable]
    public sealed class V5CanvasGraph
    {
        public string projectId = "";
        public string title = "";
        public List<V5CanvasNode> nodes = new List<V5CanvasNode>();
        public List<V5CanvasEdge> edges = new List<V5CanvasEdge>();

        public V5CanvasNode FindNode(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i] != null && string.Equals(nodes[i].id, id, StringComparison.OrdinalIgnoreCase)) return nodes[i];
            return null;
        }

        public List<V5CanvasNode> NodesOfKind(string kind)
        {
            string k = V5NodeKinds.Normalize(kind);
            var list = new List<V5CanvasNode>();
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i] != null && nodes[i].kind == k) list.Add(nodes[i]);
            return list;
        }

        public V5CanvasNode FindByKindAndTitle(string kind, string title)
        {
            string k = V5NodeKinds.Normalize(kind);
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n != null && n.kind == k && string.Equals(n.title ?? "", title ?? "", StringComparison.OrdinalIgnoreCase))
                    return n;
            }
            return null;
        }

        public V5CanvasNode AddNode(string kind, string title, string body = "")
        {
            string k = V5NodeKinds.Normalize(kind);
            var node = new V5CanvasNode
            {
                id = NextNodeId(k),
                kind = k,
                title = string.IsNullOrEmpty(title) ? k : title,
                body = body ?? "",
                order = nodes.Count,
                anchor = DefaultAnchor(k, nodes.Count)
            };
            nodes.Add(node);
            return node;
        }

        public V5CanvasNode EnsureNode(string kind, string title, string body = "")
        {
            string k = V5NodeKinds.Normalize(kind);
            var existing = FindByKindAndTitle(k, title);
            if (existing == null) return AddNode(k, title, body);
            if (!string.IsNullOrEmpty(body) && !existing.locked) existing.body = body;
            return existing;
        }

        public V5CanvasEdge Connect(string fromId, string toId, string relation = "derives")
        {
            var from = FindNode(fromId);
            var to = FindNode(toId);
            if (from == null || to == null || from.id == to.id) return null;
            string rid = string.IsNullOrEmpty(relation) ? "derives" : relation;
            for (int i = 0; i < edges.Count; i++)
            {
                var e = edges[i];
                if (e.from == from.id && e.to == to.id && e.relation == rid) return e;
            }
            var edge = new V5CanvasEdge { id = from.id + "->" + to.id + ":" + rid, from = from.id, to = to.id, relation = rid };
            edges.Add(edge);
            return edge;
        }

        /// <summary>上游血缘：沿入边反向回溯的全部祖先节点 ID（不含自身）。</summary>
        public List<string> GetUpstreamLineage(string nodeId)
        {
            return Traverse(nodeId, false);
        }

        /// <summary>下游影响范围：改动该节点会影响到的全部后代节点 ID（不含自身），用于改稿核对。</summary>
        public List<string> GetDownstreamImpact(string nodeId)
        {
            return Traverse(nodeId, true);
        }

        public List<V5CanvasNode> GetUpstreamLineageNodes(string nodeId)
        {
            return ToNodeList(GetUpstreamLineage(nodeId));
        }

        public List<V5CanvasNode> GetDownstreamImpactNodes(string nodeId)
        {
            return ToNodeList(GetDownstreamImpact(nodeId));
        }

        public List<V5CanvasNode> NodesReferencingSubject(string subjectId)
        {
            var list = new List<V5CanvasNode>();
            if (string.IsNullOrEmpty(subjectId)) return list;
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i] != null && nodes[i].subjectId == subjectId) list.Add(nodes[i]);
            return list;
        }

        List<string> Traverse(string nodeId, bool downstream)
        {
            var result = new List<string>();
            if (FindNode(nodeId) == null) return result;
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { nodeId };
            var queue = new Queue<string>();
            queue.Enqueue(nodeId);
            while (queue.Count > 0)
            {
                string cur = queue.Dequeue();
                for (int i = 0; i < edges.Count; i++)
                {
                    var e = edges[i];
                    if (e == null) continue;
                    string next = downstream ? (e.from == cur ? e.to : null) : (e.to == cur ? e.from : null);
                    if (string.IsNullOrEmpty(next) || !visited.Add(next)) continue;
                    result.Add(next);
                    queue.Enqueue(next);
                }
            }
            return result;
        }

        List<V5CanvasNode> ToNodeList(List<string> ids)
        {
            var list = new List<V5CanvasNode>();
            for (int i = 0; i < ids.Count; i++)
            {
                var n = FindNode(ids[i]);
                if (n != null) list.Add(n);
            }
            return list;
        }

        public string ToJson(bool pretty = true) => JsonUtility.ToJson(this, pretty);

        public static V5CanvasGraph FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var graph = JsonUtility.FromJson<V5CanvasGraph>(json);
                if (graph == null) return null;
                graph.Repair();
                return graph;
            }
            catch { return null; }
        }

        public V5CanvasGraph Clone() => FromJson(ToJson(false));

        public void SaveToFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, ToJson(true), Encoding.UTF8);
        }

        public static V5CanvasGraph LoadFromFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try { return FromJson(File.ReadAllText(path, Encoding.UTF8)); }
            catch { return null; }
        }

        void Repair()
        {
            if (nodes == null) nodes = new List<V5CanvasNode>();
            if (edges == null) edges = new List<V5CanvasEdge>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n == null) continue;
                n.kind = V5NodeKinds.Normalize(n.kind);
                if (n.anchor == null) n.anchor = DefaultAnchor(n.kind, i);
            }
        }

        string NextNodeId(string kind)
        {
            string prefix = "node." + kind.ToLowerInvariant() + ".";
            int index = 1;
            while (FindNode(prefix + index.ToString("D3")) != null) index++;
            return prefix + index.ToString("D3");
        }

        /// <summary>按节点类型给出默认环绕弧面站位：左创意 → 右粗剪，主弧面略高于视线、后排略远。</summary>
        public static V5SpatialAnchor DefaultAnchor(string kind, int order)
        {
            string k = V5NodeKinds.Normalize(kind);
            float arc, radius, height, layer;
            switch (k)
            {
                case V5NodeKinds.Idea: arc = -32f; radius = 1.18f; height = 0.12f; layer = -0.04f; break;
                case V5NodeKinds.Script: arc = -16f; radius = 1.12f; height = 0.04f; layer = -0.01f; break;
                case V5NodeKinds.Subject: arc = 0f; radius = 1.08f; height = -0.06f; layer = 0f; break;
                case V5NodeKinds.Stage: arc = 16f; radius = 1.18f; height = -0.14f; layer = -0.02f; break;
                case V5NodeKinds.CameraShot: arc = 32f; radius = 1.14f; height = 0.02f; layer = 0.02f; break;
                default: arc = 46f; radius = 1.22f; height = -0.18f; layer = -0.05f; break;
            }
            arc = Mathf.Clamp(arc + (order % 3) * 1.5f, -70f, 70f);
            return new V5SpatialAnchor
            {
                arcDeg = arc,
                radiusMeters = radius + (order % 2) * 0.03f,
                heightOffsetMeters = height,
                panelYawDeg = arc,
                depthLayer = layer
            };
        }
    }
}
