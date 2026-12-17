// V5 主体资产库：角色/场景/道具/色板四类主体，桥接 Sp01AssetCatalog，项目内与跨项目共享库 JSON 持久化。
// VR 口径：主体携带真实世界尺度（米）与沙盘展示高度，供空间画布、磁吸落位与色板氛围灯统一引用；
// 锁定主体由人类/宿主签发，AI 不可覆盖；引用血缘记录谁在画布/舞台/时间线上引用了它。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ShotField.Core;
using ShotField.SP01.Harness;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public static class V5SubjectKinds
    {
        public const string Character = "Character";
        public const string Scene = "Scene";
        public const string Prop = "Prop";
        public const string Palette = "Palette";
        public static readonly string[] All = { Character, Scene, Prop, Palette };

        public static string Normalize(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return Prop;
            string s = raw.Trim();
            if (s == Character || s == Scene || s == Prop || s == Palette) return s;
            if (s.Contains("角色") || s.Contains("人物") || s.Contains("演员") || s == "actor" || s == "character") return Character;
            if (s.Contains("场景") || s.Contains("环境") || s == "scene" || s == "stage") return Scene;
            if (s.Contains("色板") || s.Contains("配色") || s == "palette" || s == "color") return Palette;
            return Prop;
        }

        public static string FromCatalog(Sp01AssetEntry e)
        {
            if (e == null) return Prop;
            if (e.rigged || e.semanticKind == SemanticMarker.Kind.ActorPrimary
                || e.semanticKind == SemanticMarker.Kind.ActorSecondary) return Character;
            if (e.semanticKind == SemanticMarker.Kind.Environment
                || e.category == "建筑" || e.category == "地面") return Scene;
            return Prop;
        }
    }

    [Serializable]
    public sealed class V5SubjectReference
    {
        public string ownerKind = "";
        public string ownerId = "";
        public string label = "";
    }

    [Serializable]
    public sealed class V5SubjectEntry
    {
        public string id = "";
        public string displayName = "";
        public string kind = V5SubjectKinds.Prop;
        public string catalogId = "";
        public string sourceKind = "generated";
        public string sourceKey = "";
        public string style = "写实";
        public string group = "道具";
        public float realHeightMeters = 0.2f;
        public float sandboxHeight = 0.1f;
        public List<string> paletteHex = new List<string>();
        public bool locked;
        public string originProjectId = "";
        public string note = "";
        public List<V5SubjectReference> references = new List<V5SubjectReference>();
    }

    [Serializable]
    public sealed class V5SubjectLineage
    {
        public string subjectId = "";
        public string displayName = "";
        public string kind = "";
        public bool locked;
        public List<V5SubjectReference> referencedBy = new List<V5SubjectReference>();
    }

    public sealed class V5SubjectVault
    {
        [Serializable]
        sealed class ProjectFile
        {
            public string projectId = "";
            public List<V5SubjectEntry> subjects = new List<V5SubjectEntry>();
        }

        [Serializable]
        sealed class SharedFile
        {
            public List<V5SubjectEntry> subjects = new List<V5SubjectEntry>();
        }

        readonly Dictionary<string, List<V5SubjectEntry>> m_Projects =
            new Dictionary<string, List<V5SubjectEntry>>(StringComparer.Ordinal);
        readonly HashSet<string> m_LoadedProjects = new HashSet<string>(StringComparer.Ordinal);
        readonly List<V5SubjectEntry> m_Shared = new List<V5SubjectEntry>();
        bool m_SharedLoaded;

        /// <summary>测试/离线工具可重定向落盘根目录（默认 persistentDataPath/ShotField/v5）。</summary>
        public static string StorageRootOverride;

        public static string Root => !string.IsNullOrEmpty(StorageRootOverride)
            ? StorageRootOverride
            : Path.Combine(Application.persistentDataPath, "ShotField", "v5");

        public static string ProjectDirectory(string projectId) => Path.Combine(Root, "Projects", SafeId(projectId));
        public static string ProjectSubjectsPath(string projectId) => Path.Combine(ProjectDirectory(projectId), "subjects.json");
        public static string SharedSubjectsPath => Path.Combine(Root, "shared", "subjects_shared.json");

        public IReadOnlyList<V5SubjectEntry> ListProject(string projectId)
        {
            EnsureLoaded(projectId);
            return m_Projects[projectId];
        }

        public IReadOnlyList<V5SubjectEntry> ListShared()
        {
            EnsureSharedLoaded();
            return m_Shared;
        }

        public V5SubjectEntry Find(string projectId, string subjectId)
        {
            if (string.IsNullOrEmpty(subjectId)) return null;
            var local = FindIn(ListFor(projectId), subjectId);
            if (local != null) return local;
            EnsureSharedLoaded();
            return FindIn(m_Shared, subjectId);
        }

        public V5SubjectEntry FindShared(string subjectId)
        {
            EnsureSharedLoaded();
            return FindIn(m_Shared, subjectId);
        }

        public bool IsLocked(string projectId, string subjectId)
        {
            var e = Find(projectId, subjectId);
            return e != null && e.locked;
        }

        public bool IsLockedByDisplayName(string projectId, string displayName)
        {
            EnsureLoaded(projectId);
            var list = m_Projects[projectId];
            for (int i = 0; i < list.Count; i++)
                if (list[i].locked && string.Equals(list[i].displayName, displayName, System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public bool TryRegister(string projectId, V5SubjectEntry draft, out V5SubjectEntry saved, out string denyReason)
        {
            saved = null;
            denyReason = "";
            if (string.IsNullOrEmpty(projectId) || draft == null) { denyReason = "主体定义为空"; return false; }
            EnsureLoaded(projectId);
            var list = m_Projects[projectId];
            string name = (draft.displayName ?? "").Trim();
            if (name.Length == 0) name = "未命名主体";
            string kind = V5SubjectKinds.Normalize(draft.kind);
            V5SubjectEntry existing = null;
            if (!string.IsNullOrEmpty(draft.id)) existing = FindIn(list, draft.id);
            if (existing == null) existing = FindByName(list, kind, name);
            if (existing != null)
            {
                if (existing.locked)
                {
                    denyReason = $"主体 {existing.id} 已锁定，禁止 AI 覆盖";
                    saved = existing;
                    return false;
                }
                existing.displayName = name;
                existing.kind = kind;
                if (!string.IsNullOrEmpty(draft.catalogId)) existing.catalogId = draft.catalogId;
                if (!string.IsNullOrEmpty(draft.sourceKind)) existing.sourceKind = draft.sourceKind;
                if (!string.IsNullOrEmpty(draft.sourceKey)) existing.sourceKey = draft.sourceKey;
                if (!string.IsNullOrEmpty(draft.style)) existing.style = draft.style;
                if (!string.IsNullOrEmpty(draft.group)) existing.group = draft.group;
                if (draft.realHeightMeters > 0f) existing.realHeightMeters = draft.realHeightMeters;
                if (draft.sandboxHeight > 0f) existing.sandboxHeight = draft.sandboxHeight;
                if (!string.IsNullOrEmpty(draft.note)) existing.note = draft.note;
                if (draft.paletteHex != null && draft.paletteHex.Count > 0)
                    existing.paletteHex = NormalizePalette(draft.paletteHex);
                saved = existing;
                return true;
            }

            var entry = new V5SubjectEntry
            {
                id = !string.IsNullOrEmpty(draft.id) ? draft.id : MakeId(projectId, kind, name, list),
                displayName = name,
                kind = kind,
                catalogId = draft.catalogId ?? "",
                sourceKind = string.IsNullOrEmpty(draft.sourceKind) ? "generated" : draft.sourceKind,
                sourceKey = draft.sourceKey ?? "",
                style = string.IsNullOrEmpty(draft.style) ? "写实" : draft.style,
                group = string.IsNullOrEmpty(draft.group) ? "道具" : draft.group,
                realHeightMeters = draft.realHeightMeters > 0f ? draft.realHeightMeters : 0.2f,
                sandboxHeight = draft.sandboxHeight > 0f ? draft.sandboxHeight : 0.1f,
                paletteHex = NormalizePalette(draft.paletteHex),
                locked = draft.locked,
                originProjectId = projectId,
                note = draft.note ?? ""
            };
            list.Add(entry);
            saved = entry;
            return true;
        }

        public V5SubjectEntry RegisterFromCatalog(string projectId, string catalogId, out string denyReason,
            string nameOverride = null, string kindOverride = null)
        {
            denyReason = "";
            var asset = Sp01AssetCatalog.Find(catalogId) ?? Sp01AssetCatalog.FindBySource(catalogId);
            if (asset == null) { denyReason = $"资产目录中找不到 {catalogId}"; return null; }
            var draft = new V5SubjectEntry
            {
                displayName = string.IsNullOrEmpty(nameOverride) ? asset.displayName : nameOverride,
                kind = string.IsNullOrEmpty(kindOverride) ? V5SubjectKinds.FromCatalog(asset) : V5SubjectKinds.Normalize(kindOverride),
                catalogId = asset.id,
                sourceKind = asset.sourceKind,
                sourceKey = asset.sourceKey,
                style = asset.style,
                group = asset.group,
                realHeightMeters = asset.sandboxHeight > 0f ? asset.sandboxHeight : 0.2f,
                sandboxHeight = asset.sandboxHeight > 0f ? asset.sandboxHeight : 0.1f,
                note = "桥接 Sp01AssetCatalog"
            };
            return TryRegister(projectId, draft, out var saved, out denyReason) ? saved : null;
        }

        public V5SubjectEntry RegisterPalette(string projectId, string displayName, IList<string> hexes, out string denyReason)
        {
            var draft = new V5SubjectEntry
            {
                displayName = string.IsNullOrEmpty(displayName) ? "空间色板" : displayName,
                kind = V5SubjectKinds.Palette,
                sourceKind = "palette",
                style = "色板",
                group = "配色",
                realHeightMeters = 0f,
                sandboxHeight = 0f,
                paletteHex = NormalizePalette(hexes),
                note = "HEX 色板主体"
            };
            return TryRegister(projectId, draft, out var saved, out denyReason) ? saved : null;
        }

        public bool SetLocked(string projectId, string subjectId, bool locked)
        {
            var e = FindIn(ListFor(projectId), subjectId);
            if (e == null) return false;
            e.locked = locked;
            return true;
        }

        public bool AddReference(string projectId, string subjectId, string ownerKind, string ownerId, string label = "")
        {
            var e = Find(projectId, subjectId);
            if (e == null) return false;
            if (e.references == null) e.references = new List<V5SubjectReference>();
            for (int i = 0; i < e.references.Count; i++)
            {
                var r = e.references[i];
                if (r.ownerKind == ownerKind && r.ownerId == ownerId)
                {
                    r.label = label ?? "";
                    return true;
                }
            }
            e.references.Add(new V5SubjectReference { ownerKind = ownerKind ?? "", ownerId = ownerId ?? "", label = label ?? "" });
            return true;
        }

        public V5SubjectLineage GetLineage(string projectId, string subjectId)
        {
            var e = Find(projectId, subjectId);
            if (e == null) return null;
            var result = new V5SubjectLineage
            {
                subjectId = e.id,
                displayName = e.displayName,
                kind = e.kind,
                locked = e.locked
            };
            if (e.references != null)
            {
                for (int i = 0; i < e.references.Count; i++)
                {
                    var r = e.references[i];
                    result.referencedBy.Add(new V5SubjectReference { ownerKind = r.ownerKind, ownerId = r.ownerId, label = r.label });
                }
            }
            return result;
        }

        public bool ShareToLibrary(string projectId, string subjectId, out string message)
        {
            message = "";
            var e = FindIn(ListFor(projectId), subjectId);
            if (e == null) { message = "项目内找不到该主体"; return false; }
            EnsureSharedLoaded();
            var existing = FindIn(m_Shared, e.id);
            if (existing != null && existing.locked) { message = "共享库同名主体已锁定"; return false; }
            var clone = Clone(e);
            clone.originProjectId = projectId;
            if (existing != null) m_Shared.Remove(existing);
            m_Shared.Add(clone);
            SaveShared();
            message = "已共享到跨项目主体库";
            return true;
        }

        public V5SubjectEntry ImportFromShared(string projectId, string sharedSubjectId, out string denyReason)
        {
            denyReason = "";
            EnsureSharedLoaded();
            var src = FindIn(m_Shared, sharedSubjectId);
            if (src == null) { denyReason = "共享库中找不到该主体"; return null; }
            var copy = Clone(src);
            copy.locked = false;
            copy.originProjectId = src.originProjectId;
            return TryRegister(projectId, copy, out var saved, out denyReason) ? saved : null;
        }

        public void LoadProject(string projectId, bool forceReload = false)
        {
            if (string.IsNullOrEmpty(projectId)) return;
            if (!forceReload && m_LoadedProjects.Contains(projectId)) return;
            var list = new List<V5SubjectEntry>();
            string path = ProjectSubjectsPath(projectId);
            try
            {
                if (File.Exists(path))
                {
                    var file = JsonUtility.FromJson<ProjectFile>(File.ReadAllText(path, Encoding.UTF8));
                    if (file != null && file.subjects != null) list = file.subjects;
                }
            }
            catch { list = new List<V5SubjectEntry>(); }
            m_Projects[projectId] = Repair(list);
            m_LoadedProjects.Add(projectId);
        }

        public void SaveProject(string projectId)
        {
            if (string.IsNullOrEmpty(projectId)) return;
            EnsureLoaded(projectId);
            var file = new ProjectFile { projectId = projectId, subjects = m_Projects[projectId] };
            string path = ProjectSubjectsPath(projectId);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(file, true), Encoding.UTF8);
        }

        public void SaveShared()
        {
            var file = new SharedFile { subjects = m_Shared };
            string path = SharedSubjectsPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(file, true), Encoding.UTF8);
        }

        public string ExportProjectJson(string projectId)
        {
            EnsureLoaded(projectId);
            return JsonUtility.ToJson(new ProjectFile { projectId = projectId, subjects = m_Projects[projectId] });
        }

        public bool RestoreProjectJson(string projectId, string json)
        {
            if (string.IsNullOrEmpty(projectId)) return false;
            try
            {
                var file = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<ProjectFile>(json);
                m_Projects[projectId] = Repair(file != null ? file.subjects : new List<V5SubjectEntry>());
                m_LoadedProjects.Add(projectId);
                SaveProject(projectId);
                return true;
            }
            catch { return false; }
        }

        public string Fingerprint(string projectId)
        {
            EnsureLoaded(projectId);
            return HarnessValidator.Sha256Hex(JsonUtility.ToJson(new ProjectFile { projectId = projectId, subjects = m_Projects[projectId] }));
        }

        List<V5SubjectEntry> ListFor(string projectId)
        {
            EnsureLoaded(projectId);
            return m_Projects[projectId];
        }

        void EnsureLoaded(string projectId)
        {
            if (!m_LoadedProjects.Contains(projectId)) LoadProject(projectId);
        }

        void EnsureSharedLoaded()
        {
            if (m_SharedLoaded) return;
            m_Shared.Clear();
            try
            {
                if (File.Exists(SharedSubjectsPath))
                {
                    var file = JsonUtility.FromJson<SharedFile>(File.ReadAllText(SharedSubjectsPath, Encoding.UTF8));
                    if (file != null && file.subjects != null) m_Shared.AddRange(Repair(file.subjects));
                }
            }
            catch { /* 共享库损坏按空处理，不阻断项目打开 */ }
            m_SharedLoaded = true;
        }

        static List<V5SubjectEntry> Repair(List<V5SubjectEntry> list)
        {
            var result = new List<V5SubjectEntry>();
            if (list == null) return result;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                e.kind = V5SubjectKinds.Normalize(e.kind);
                if (e.paletteHex == null) e.paletteHex = new List<string>();
                if (e.references == null) e.references = new List<V5SubjectReference>();
                result.Add(e);
            }
            return result;
        }

        static V5SubjectEntry FindIn(List<V5SubjectEntry> list, string id)
        {
            if (list == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].id, id, StringComparison.OrdinalIgnoreCase)) return list[i];
            return null;
        }

        static V5SubjectEntry FindByName(List<V5SubjectEntry> list, string kind, string name)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (e.kind == kind && string.Equals(e.displayName, name, StringComparison.OrdinalIgnoreCase)) return e;
            }
            return null;
        }

        static string MakeId(string projectId, string kind, string name, List<V5SubjectEntry> existing)
        {
            string hash = HarnessValidator.Sha256Hex(projectId + "|" + kind + "|" + name);
            string id = "subj." + hash.Substring(0, 8);
            int suffix = 2;
            while (FindIn(existing, id) != null)
                id = "subj." + hash.Substring(0, 8) + "_" + suffix++;
            return id;
        }

        static V5SubjectEntry Clone(V5SubjectEntry e)
        {
            var clone = JsonUtility.FromJson<V5SubjectEntry>(JsonUtility.ToJson(e));
            if (clone.paletteHex == null) clone.paletteHex = new List<string>();
            if (clone.references == null) clone.references = new List<V5SubjectReference>();
            return clone;
        }

        public static List<string> NormalizePalette(IList<string> raw)
        {
            var result = new List<string>();
            if (raw == null) return result;
            for (int i = 0; i < raw.Count; i++)
            {
                string hex = NormalizeHex(raw[i]);
                if (!string.IsNullOrEmpty(hex) && !result.Contains(hex)) result.Add(hex);
                if (result.Count >= 16) break;
            }
            return result;
        }

        public static string NormalizeHex(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim().ToUpperInvariant();
            if (!s.StartsWith("#")) s = "#" + s;
            string digits = s.Substring(1);
            if (digits.Length == 3)
            {
                var sb = new StringBuilder("#", 7);
                for (int i = 0; i < 3; i++) { sb.Append(digits[i]); sb.Append(digits[i]); }
                digits = sb.ToString(1, 6);
            }
            if (digits.Length != 6 && digits.Length != 8) return "";
            for (int i = 0; i < digits.Length; i++)
            {
                char c = digits[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F');
                if (!ok) return "";
            }
            return "#" + digits;
        }

        static string SafeId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "legacy";
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length && sb.Length < 64; i++)
            {
                char c = raw[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                          || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-';
                sb.Append(ok ? c : '_');
            }
            return sb.Length == 0 ? "legacy" : sb.ToString();
        }
    }
}
