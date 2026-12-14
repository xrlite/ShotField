using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>
    /// 一位演员在编辑快照里的站位与朝向。id 取场景内 GameObject 名，重载时按名匹配。
    /// </summary>
    [Serializable]
    public class SceneActorDto
    {
        public string id;
        public Vector3 position;
        public Vector3 eulerAngles;

        public SceneActorDto() { }

        public SceneActorDto(string id, Vector3 position, Quaternion rotation)
        {
            this.id = id;
            this.position = position;
            this.eulerAngles = rotation.eulerAngles;
        }
    }

    /// <summary>一件本轮新增道具的登记：propId 对应 PropLibrary 条目，position 为落地点。</summary>
    [Serializable]
    public class ScenePropDto
    {
        public string propId;
        public Vector3 position;

        public ScenePropDto() { }

        public ScenePropDto(string propId, Vector3 position)
        {
            this.propId = propId;
            this.position = position;
        }
    }

    /// <summary>
    /// 场景编辑快照：演员站位 + 新增道具。纯数据 DTO，不碰场景、不引用 RuntimeUI/Editor。
    /// </summary>
    [Serializable]
    public class SceneEditStateDto
    {
        public string savedUtc;
        public SceneActorDto[] actors = Array.Empty<SceneActorDto>();
        public ScenePropDto[] props = Array.Empty<ScenePropDto>();
    }

    /// <summary>
    /// 场景编辑快照落盘/读取。路径解析顺序：环境变量 SHOTFIELD_SAVE_DIR →
    /// Editor 用 Application.dataPath/../Saves → 播放器用 persistentDataPath/Saves。
    /// 文件名固定 scene_edit.json。
    /// </summary>
    public static class SceneEditStateStore
    {
        public const string FileName = "scene_edit.json";

        public static string ProjectFolderOverride { get; set; }

        public static string ResolveFolder() => ProjectFolderOverride ?? DefaultFolder();

        public static string DefaultFolder()
        {
            var env = Environment.GetEnvironmentVariable("SHOTFIELD_SAVE_DIR");
            if (!string.IsNullOrWhiteSpace(env)) return Path.GetFullPath(env);
            return Application.isEditor
                ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Saves"))
                : Path.Combine(Application.persistentDataPath, "Saves");
        }

        public static string ResolvePath() => Path.Combine(ResolveFolder(), FileName);

        public static bool Exists() => File.Exists(ResolvePath());

        /// <summary>写入场景编辑段落（落进 ProjectDoc，不再单写 scene_edit.json）。返回文档路径。</summary>
        public static string Save(SceneEditStateDto state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.savedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss'Z'");
            Directory.CreateDirectory(ResolveFolder());
            var doc = ProjectDocumentStore.LoadOrCreate();
            doc.sceneEditJson = JsonUtility.ToJson(state, false);
            var path = ProjectDocumentStore.Save(doc);
            var lib = UnityEngine.Object.FindAnyObjectByType<ShotLibrary>(FindObjectsInactive.Include);
            UnifiedProjectState.Current.SyncFromEditState(state, lib);
            return path;
        }

        /// <summary>读场景编辑段落：ProjectDoc 优先，旧 scene_edit.json 只读兜底。</summary>
        public static SceneEditStateDto Load(out string error)
        {
            error = null;
            if (ProjectDocumentStore.TryLoad(out var doc) && !string.IsNullOrEmpty(doc.sceneEditJson))
                return Parse(doc.sceneEditJson, ProjectDocumentStore.ResolvePath(), out error);

            var path = ResolvePath();
            if (!File.Exists(path)) { error = "存档不存在: " + ProjectDocumentStore.ResolvePath(); return null; }
            try
            {
                return Parse(File.ReadAllText(path, Encoding.UTF8), path, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        static SceneEditStateDto Parse(string json, string path, out string error)
        {
            error = null;
            var dto = JsonUtility.FromJson<SceneEditStateDto>(json);
            if (dto == null) { error = "存档 JSON 为空: " + path; return null; }
            if (dto.actors == null) dto.actors = Array.Empty<SceneActorDto>();
            if (dto.props == null) dto.props = Array.Empty<ScenePropDto>();
            return dto;
        }
    }
}
