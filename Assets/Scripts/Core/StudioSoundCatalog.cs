namespace ShotField.Core
{
    public static class StudioSoundCatalog
    {
        public static readonly string[] Files = { "Atrium", "Workprint", "LastLight", "Canopy", "Open", "Set", "Cut" };
#if UNITY_EDITOR
        public static string SourceFolder => System.IO.Path.GetFullPath(System.IO.Path.Combine(
            UnityEngine.Application.dataPath, "../../../06_素材/音频/Studio_v01"));
#endif
    }
}
