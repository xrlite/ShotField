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
                    throw new BuildFailedException("Missing Studio music. Run py Tools/ComposeStudio.py: " + key);
                context.AddAdditionalPathToStreamingAssets(path, "StudioSound/" + key + ".ogg");
            }
            Debug.Log("[SP01SOUND] staged " + StudioSoundCatalog.Files.Length + " clips");
        }
    }
}
