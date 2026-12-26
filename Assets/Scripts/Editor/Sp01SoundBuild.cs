using System.IO;
using UnityEditor.Build;
using UnityEngine;
using ShotField.Core;

namespace ShotField.SP01
{
    // Keep binary masters outside Assets. Only stage the compressed runtime score.
    public sealed class Sp01SoundBuild : BuildPlayerProcessor
    {
        public override void PrepareForBuild(BuildPlayerContext context)
        {
            foreach (string key in StudioSoundCatalog.Files)
            {
                var path = Path.Combine(StudioSoundCatalog.SourceFolder, key + ".ogg");
                if (!File.Exists(path))
                    throw new BuildFailedException(
                        "缺少 Studio 音乐文件：" + path + "。恢复方式：在工程根目录运行 `py Tools/ComposeStudio.py` 重新合成 Studio_v01 音频（或把 06_素材/音频/Studio_v01/" + key + ".ogg 放回该目录），再重新打包。");
                context.AddAdditionalPathToStreamingAssets(path, "StudioSound/" + key + ".ogg");
            }
            Debug.Log("[SP01SOUND] staged " + StudioSoundCatalog.Files.Length + " clips");
        }
    }
}
