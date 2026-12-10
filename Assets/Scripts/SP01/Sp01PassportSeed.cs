// 设备首次启动时，把随包带来的 A/B 护照播种到 persistentDataPath。
//
// 为什么需要：Editor 里护照落在 F:/pico/04_Project/ShotField/Passports，
// 而设备上 ShotPassportStore.ProjectFolder 指向 Application.persistentDataPath/Passports。
// 这两个目录不通，于是设备冷启动 RestoreOnStart 读到的是空目录，
// 实测日志 `[SP01DIR] restore 0/2 shotA=False shotB=False` 就是这么来的。
//
// 为什么不走 StreamingAssets：Android 上它是 jar:file:// 伪路径，Directory/File 读不了。
// 放 Resources 走 TextAsset，两条平台都能读。

using System;
using System.IO;
using UnityEngine;

namespace ShotField.SP01
{
    public static class Sp01PassportSeed
    {
        const string ResFolder = "Sp01Seed";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static int Seed()
        {
            int written = 0;
            try
            {
                var list = Resources.LoadAll<TextAsset>(ResFolder);
                if (list == null || list.Length == 0) return 0;

                string root = Path.Combine(Application.persistentDataPath, "Passports");
                foreach (var ta in list)
                {
                    // 资源名形如 SC01-S01_rev054：前半是镜头 id（也是目录名），后半是版本号。
                    string[] parts = ta.name.Split('_');
                    if (parts.Length < 2) continue;
                    string shotId = parts[0];
                    string rev = parts[parts.Length - 1];

                    string dir = Path.Combine(root, shotId);
                    string path = Path.Combine(dir, rev + ".json");

                    // 已经存过就不覆盖：设备上的新改动优先于随包基线。
                    if (File.Exists(path)) continue;
                    if (Directory.Exists(dir) && Directory.GetFiles(dir, "*.json").Length > 0) continue;

                    Directory.CreateDirectory(dir);
                    File.WriteAllText(path, ta.text, System.Text.Encoding.UTF8);
                    written++;
                }
                if (written > 0) Debug.Log($"[SP01SEED] 播种 {written} 份护照 -> {root}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SP01SEED] 播种失败: {e.GetType().Name} {e.Message}");
            }
            return written;
        }
    }
}
