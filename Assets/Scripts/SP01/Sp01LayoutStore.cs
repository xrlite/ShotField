// 微缩沙盘的摆位存档（SP01 独立小契约，不改 ShotPassportStore / SceneSnapshot）。
//
// 为什么不复用 ShotPassportStore：那份是「镜头护照」的 DTO，含 Clone 语义与既有 JSON 兼容要求，
// 属于核心禁区；摆位只需要「id → 位置 + 绕 Y 旋转」这一层，单独文件更不容易相互牵连。
//
// 文件：Application.persistentDataPath/sp01_layout.json
// 写入方式：先写 .tmp 再原子替换，避免中途被杀留下半截 JSON。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ShotField.SP01
{
    public static class Sp01LayoutStore
    {
        [Serializable]
        public struct Pose
        {
            public float x, y, z, yaw;
            public Pose(Vector3 p, float yawDeg) { x = p.x; y = p.y; z = p.z; yaw = yawDeg; }
            public Vector3 Position => new Vector3(x, y, z);
        }

        [Serializable]
        class Entry
        {
            public string id;
            public float x, y, z, yaw;
        }

        [Serializable]
        class Doc
        {
            public int version = 1;
            public string scene = "SP01_MVP";
            public string savedAtUtc;
            public List<Entry> pieces = new List<Entry>();
        }

        public static string FilePath => Path.Combine(Application.persistentDataPath, "sp01_layout.json");

        public static bool TryLoad(out Dictionary<string, Pose> map)
        {
            map = new Dictionary<string, Pose>();
            try
            {
                if (!File.Exists(FilePath)) return false;
                var doc = JsonUtility.FromJson<Doc>(File.ReadAllText(FilePath));
                if (doc == null || doc.pieces == null) return false;
                foreach (var e in doc.pieces)
                {
                    if (string.IsNullOrEmpty(e.id)) continue;
                    map[e.id] = new Pose(new Vector3(e.x, e.y, e.z), e.yaw);
                }
                return map.Count > 0;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SP01-STORE] load failed: " + ex.Message);
                map.Clear();
                return false;
            }
        }

        public static bool Save(IEnumerable<KeyValuePair<string, Pose>> poses, out string path)
        {
            path = FilePath;
            try
            {
                var doc = new Doc { savedAtUtc = DateTime.UtcNow.ToString("o") };
                foreach (var kv in poses)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    doc.pieces.Add(new Entry
                    {
                        id = kv.Key,
                        x = kv.Value.x,
                        y = kv.Value.y,
                        z = kv.Value.z,
                        yaw = kv.Value.yaw
                    });
                }

                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(doc, true));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[SP01-STORE] save failed: " + ex.Message);
                return false;
            }
        }

        public static void Clear()
        {
            try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
        }
    }
}
