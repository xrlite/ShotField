namespace ShotField.Core
{
    public static class StudioSoundCatalog
    {
        public static readonly string[] Files = { "Atrium", "Workprint", "LastLight", "Canopy", "Open", "Set", "Cut" };
#if UNITY_EDITOR
        public static string SourceFolder => ResolveSourceFolder();

        static string ResolveSourceFolder()
        {
            string repoLocal = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                UnityEngine.Application.dataPath, "../Tools/GeneratedAudio/Studio_v01"));
            if (HasAnyAudio(repoLocal)) return repoLocal;

            string legacy = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                UnityEngine.Application.dataPath, "../../../06_素材/音频/Studio_v01"));
            if (HasAnyAudio(legacy)) return legacy;

            return repoLocal;
        }

        static bool HasAnyAudio(string folder)
        {
            if (!System.IO.Directory.Exists(folder)) return false;
            for (int i = 0; i < Files.Length; i++)
                if (System.IO.File.Exists(System.IO.Path.Combine(folder, Files[i] + ".ogg")))
                    return true;
            return false;
        }
#endif
    }
}
