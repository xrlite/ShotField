// 项目文档（ProjectDoc）：全工程唯一的「场景摆位」落盘契约。
//
// 旧状态：scene_edit.json / Passports/<shot>/*.json / sp01_layout.json /
//         Projects/<id>/timeline_*.json 四套各写各的，谁也不认谁。
// 新口径（2026-12-11 人拍板）：
//   ProjectDoc = 唯一真相（实体 id + 基准位姿 + 场景 revision）；
//   护照降为「镜头子件」（仍是 SC01-S01/02 的拍摄记录，挂在项目文档之下）；
//   sp01_layout.json / scene_edit.json 只读迁移，不再作为写入端。
//
// 边界：Core 只存/取，不认识 SP01 的实体规则；实体收集与套用在 SP01 侧适配。

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ShotField.Core
{
    [Serializable]
    public class ProjectEntityDto
    {
        public string id;
        public string kind;
        public Vector3 position;   // 沙盘基准（米），Stage=BaseScale 时的世界坐标
        public float yaw;          // 只存水平朝向，避免欧拉角多解
        public bool active = true;
        // Optional for user-created objects. Missing source means an existing scene entity.
        public string assetRef;
        public string displayName;
        public Vector3 stageLocal;
        public Vector3 localScale;
        public Quaternion localRotation;
    }

    [Serializable]
    public class ProjectDocumentDto
    {
        public int schemaVersion = 1;
        public string projectId = "sp01";
        public int sceneRevision = 1;
        public string savedUtc;
        public List<ProjectEntityDto> entities = new List<ProjectEntityDto>();

        // 子件：场景编辑快照与项目时间轴。两者原本各写一份文件，
        // 现在作为「项目文档内的段落」存放，各自仍是独立 DTO，只换承载文件。
        public string sceneEditJson;
        public string timelineJson;
        // 分镜段落：AI 提案里的镜头表落进项目文档，旧档没有这个字段时为 null，不影响读取。
        public string storyboardJson;
        // 镜头序列：剪辑台里排好的「A→B→A」顺序，旧档没有这个字段时为 null，不影响读取。
        public string sequenceJson;
    }

    /// <summary>project_doc.json 的读写。目录与 scene_edit 同源（Saves/ 或 persistentDataPath/Saves）。</summary>
    public static class ProjectDocumentStore
    {
        public const string FileName = "project_doc.json";

        public static string ResolvePath() => Path.Combine(SceneEditStateStore.ResolveFolder(), FileName);
        public static bool HasDocument() => File.Exists(ResolvePath());

        public static string Save(ProjectDocumentDto doc)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            doc.savedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss'Z'");
            var folder = SceneEditStateStore.ResolveFolder();
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, FileName);
            File.WriteAllText(path, JsonUtility.ToJson(doc, true), new UTF8Encoding(false));
            return path;
        }

        public static bool TryLoad(out ProjectDocumentDto doc)
        {
            doc = null;
            var path = ResolvePath();
            if (!File.Exists(path)) return false;
            try
            {
                doc = JsonUtility.FromJson<ProjectDocumentDto>(File.ReadAllText(path, Encoding.UTF8));
                return doc != null && doc.entities != null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PROJDOC] 读失败 {path}: {e.Message}");
                doc = null;
                return false;
            }
        }

        /// <summary>取现有文档，没有就建一份空壳（供子件写入时用）。</summary>
        public static ProjectDocumentDto LoadOrCreate()
        {
            if (TryLoad(out var doc)) return doc;
            return new ProjectDocumentDto
            {
                projectId = UnifiedProjectState.Current.ProjectId ?? "sp01",
                sceneRevision = UnifiedProjectState.Current.SceneRevision
            };
        }
    }
}
