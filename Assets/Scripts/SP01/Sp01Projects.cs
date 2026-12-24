using System;
using System.IO;
using System.Linq;
using ShotField.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShotField.SP01
{
    public static class Sp01Projects
    {
        const string Legacy = "legacy";
        static string current, pending, previousShots, previousHistory, previousFolder;
        static bool loading;

        [Serializable]
        public sealed class ProjectMeta
        {
            public string title = "";
            public string kind = "";
            public string setKey = "";
            public string story = "";
            public string updatedAt = "";
        }

        public static string ResolveSetKey(ProjectMeta meta)
        {
            if (meta != null && !string.IsNullOrEmpty(meta.setKey)) return meta.setKey;
            string s = (meta?.title ?? "") + "\n" + (meta?.story ?? "");
            if (s.Contains("山寺") || s.Contains("古寺")) return "temple";
            if (s.Contains("廊桥")) return "bridge";
            if (s.Contains("站") || s.Contains("雨夜") || s.Contains("末班车")) return "bus";
            return "";
        }

        public static readonly (string key, string title, string script)[] StoryPresets =
        {
            ("bus", "雨夜末班车", "《雨夜末班车》\n场1 公交站 雨夜 外景\n年轻人站在站台避雨。\n撑伞人从街对面走近，递出信封。"),
            ("temple", "山寺清晨", "《山寺清晨》\n场1 古寺石阶 清晨 外景\n僧人提灯走过晨雾。\n香客在门前驻足回望。"),
            ("bridge", "廊桥微光", "《廊桥微光》\n场1 木廊桥 傍晚 外景\n归人在桥头停步，手机亮起微光。"),
        };

        static readonly string[] RenameCycle = { "雨夜末班车", "山寺清晨", "廊桥微光", "都市夜归", "我的微缩片场", "实验分镜" };

        public static string CurrentId => current;
        public static bool Home => current == null;
        public static bool Example => current == Legacy || current?.StartsWith("demo-") == true;
        public static bool Coastal => current?.StartsWith("coastal-") == true;
        // v113: keep existing projects intact while the device lacks the lagoon render assets.
        public static bool AtollAvailable => !Application.isMobilePlatform;
        // 0.2.2: 海岸果冻岛设备端尚未验收，移动端先隐藏入口与列表项，代码和存档保留。
        public static bool CoastalAvailable => !Application.isMobilePlatform;
        public static bool Atoll => current?.StartsWith("atoll-") == true;
        public static bool Tutorial => current?.StartsWith("learn-") == true;
        public static bool Idea => current?.StartsWith("idea-") == true;
        static string Library => Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects");
        static string FolderOf(string id) => id == Legacy ? SceneEditStateStore.DefaultFolder() : Path.Combine(Library, id ?? "Lobby");
        static string Document(string folder) => Path.Combine(folder, "project_doc.json");
        static string MetaFile(string folder) => Path.Combine(folder, "project_meta.json");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            current = pending = null;
            loading = false;
        }

        public static void Bind()
        {
            current = pending;
            loading = false;
            previousShots = Sp01Root.SaveDirOverride;
            previousHistory = ShotLibrary.SaveRootOverride;
            previousFolder = SceneEditStateStore.ProjectFolderOverride;
            if (current == Legacy) return;
            string folder = FolderOf(current);
            SceneEditStateStore.ProjectFolderOverride = folder;
            Sp01Root.SaveDirOverride = folder;
            ShotLibrary.SaveRootOverride = folder;
        }

        public static void Unbind()
        {
            SceneEditStateStore.ProjectFolderOverride = previousFolder;
            ShotLibrary.SaveRootOverride = previousHistory;
            Sp01Root.SaveDirOverride = previousShots;
        }

        public static ProjectMeta ReadMeta(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string path = MetaFile(FolderOf(id));
            if (!File.Exists(path)) return null;
            try { return JsonUtility.FromJson<ProjectMeta>(File.ReadAllText(path)); }
            catch { return null; }
        }

        public static void WriteMeta(string id, ProjectMeta meta)
        {
            if (string.IsNullOrEmpty(id) || id == Legacy || meta == null) return;
            string dir = FolderOf(id);
            Directory.CreateDirectory(dir);
            meta.updatedAt = DateTime.Now.ToString("MM-dd HH:mm");
            File.WriteAllText(MetaFile(dir), JsonUtility.ToJson(meta, true));
        }

        public static string[] List()
        {
            var folders = Directory.Exists(Library) ? Directory.GetDirectories(Library) : Array.Empty<string>();
            var ids = folders
                .Where(path => { string name = Path.GetFileName(path); return name != "Lobby" && name != "_Archived" && (File.Exists(Document(path)) || File.Exists(MetaFile(path))); })
                .OrderByDescending(path => File.Exists(Document(path)) ? File.GetLastWriteTimeUtc(Document(path)) : File.GetLastWriteTimeUtc(MetaFile(path)))
                .Select(Path.GetFileName)
                .Where(id => (AtollAvailable || !id.StartsWith("atoll-", StringComparison.Ordinal))
                          && (CoastalAvailable || !id.StartsWith("coastal-", StringComparison.Ordinal))).ToList();
            if (File.Exists(Document(SceneEditStateStore.DefaultFolder())) || File.Exists(Sp01LayoutStore.FilePath))
                ids.Add(Legacy);
            return ids.ToArray();
        }

        public static string Title(string id)
        {
            if (id == Legacy) return "历史便利店作品";
            var meta = ReadMeta(id);
            if (meta != null && !string.IsNullOrEmpty(meta.title)) return meta.title;
            string label = id.StartsWith("atoll-") ? "蓝洞海岛" : id.StartsWith("coastal-") ? "海岸果冻岛" : id.StartsWith("demo-") ? "便利店" : id.StartsWith("learn-") ? "新手练习" : id.StartsWith("idea-") ? "故事创作" : "空白作品";
            int dash = id.IndexOf('-');
            return label + " · " + (dash >= 0 ? id.Substring(dash + 1) : id);
        }

        public static string Detail(string id)
        {
            string docPath = Document(FolderOf(id));
            int count = 0;
            string when = File.Exists(docPath) ? File.GetLastWriteTime(docPath).ToString("MM-dd HH:mm") : "新建";
            if (File.Exists(docPath))
            {
                try { var d = JsonUtility.FromJson<ProjectDocumentDto>(File.ReadAllText(docPath)); count = d?.entities?.Count ?? 0; }
                catch { }
            }
            return $"{Title(id)}\n{when} · {count} 件对象";
        }

        public static string Rename(string id)
        {
            if (string.IsNullOrEmpty(id) || id == Legacy) return "历史默认档不支持改名";
            var meta = ReadMeta(id) ?? new ProjectMeta { kind = KindOf(id), title = Title(id) };
            if (string.IsNullOrEmpty(meta.setKey)) meta.setKey = ResolveSetKey(meta);
            int idx = Array.IndexOf(RenameCycle, meta.title);
            meta.title = RenameCycle[(idx + 1) % RenameCycle.Length];
            WriteMeta(id, meta);
            return "已改名：" + meta.title;
        }

        public static string Archive(string id)
        {
            if (string.IsNullOrEmpty(id) || id == Legacy) return "历史默认档留存不动";
            string src = FolderOf(id);
            if (!Directory.Exists(src)) return "未找到作品目录";
            string arcRoot = Path.Combine(Library, "_Archived");
            Directory.CreateDirectory(arcRoot);
            string dst = Path.Combine(arcRoot, id + "_" + DateTime.Now.ToString("HHmmss"));
            Directory.Move(src, dst);
            return "已归档移除列表";
        }

        public static string OpenIdea(string presetKey)
        {
            string title = "故事新作";
            string script = "";
            string resolvedKey = presetKey ?? "";
            if (presetKey == "clip")
            {
                string clip = GUIUtility.systemCopyBuffer;
                if (string.IsNullOrWhiteSpace(clip)) return "剪贴板为空，请先复制剧本或选预设故事";
                script = clip.Trim();
                title = "剪贴板剧本";
            }
            else
            {
                var found = StoryPresets.FirstOrDefault(p => p.key == presetKey);
                if (string.IsNullOrEmpty(found.key)) found = StoryPresets[0];
                title = found.title;
                script = found.script;
                resolvedKey = found.key;
            }
            return OpenWithMeta("idea", title, script, resolvedKey);
        }

        public static string Open(string action) => OpenWithMeta(action, null, null, null);

        static string OpenWithMeta(string action, string customTitle, string storyScript, string setKey)
        {
            if (!AtollAvailable && (action == "atoll" || action?.StartsWith("atoll-", StringComparison.Ordinal) == true))
                return "此版本暂不支持蓝洞海岛，已有作品仍保留在本机";
            if (!CoastalAvailable && (action == "coastal" || action?.StartsWith("coastal-", StringComparison.Ordinal) == true))
                return "此版本暂不支持海岸果冻岛，已有作品仍保留在本机";
            var dir = UnityEngine.Object.FindAnyObjectByType<Sp01TakeDirector>();
            if (loading || Sp01ToolRail.Recording || Sp01ExportBridge.FilmBusy || Sp01Session.Replaying || (dir != null && dir.IsReplaying))
                return "请先结束拍摄或回放";
            try
            {
                string next = null;
                bool isNew = action == "blank" || action == "learn" || action == "demo" || action == "coastal" || action == "atoll" || action == "idea";
                if (isNew)
                {
                    next = action + "-" + DateTime.Now.ToString("MMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
                    Directory.CreateDirectory(FolderOf(next));
                    WriteMeta(next, new ProjectMeta
                    {
                        kind = action,
                        title = customTitle ?? DefaultTitle(action),
                        setKey = setKey ?? "",
                        story = storyScript ?? ""
                    });
                }
                else if (action != "home")
                {
                    if (!List().Contains(action)) return "找不到作品";
                    next = action;
                }
                if (!Home)
                {
                    if (dir != null)
                    {
                        var report = dir.SaveVerified();
                        if (!report.ok) return "保存失败，仍在当前作品";
                    }
                    else if (string.IsNullOrEmpty(Sp01ProjectDocument.SaveFromScene()))
                    {
                        return "保存失败，仍在当前作品";
                    }
                }
                pending = next;
                loading = true;
                SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().path);
                return "正在打开";
            }
            catch (Exception e)
            {
                pending = current;
                loading = false;
                Debug.LogWarning("[SP01] Project open failed " + e.GetType().Name);
                return "作品打开失败，请检查存储空间";
            }
        }

        static string KindOf(string id) => id.StartsWith("atoll-") ? "atoll" : id.StartsWith("coastal-") ? "coastal" : id.StartsWith("demo-") ? "demo" : id.StartsWith("learn-") ? "learn" : id.StartsWith("idea-") ? "idea" : "blank";
        static string DefaultTitle(string action) => action == "atoll" ? "蓝洞海岛" : action == "coastal" ? "海岸果冻岛" : action == "demo" ? "五毛便利店示例" : action == "learn" ? "新手第一镜" : "空白创作 " + DateTime.Now.ToString("HH:mm");
    }
}
