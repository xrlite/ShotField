// 仅编辑器：把 SandboxTourCapture 抓出来的 PNG 序列编码成 MP4（Unity 自带 MediaEncoder，无需 ffmpeg）。

#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

public static class SP01TourEncode
{
    public static string Run(string framesDir, string outFile, int fps)
    {
        var root = Directory.GetCurrentDirectory();
        var dir = Path.Combine(root, framesDir);
        if (!Directory.Exists(dir)) return "NO_FRAMES " + dir;

        var files = Directory.GetFiles(dir, "f_*.png");
        System.Array.Sort(files, System.StringComparer.Ordinal);
        if (files.Length == 0) return "EMPTY " + dir;

        var first = new Texture2D(2, 2, TextureFormat.RGB24, false);
        ImageConversion.LoadImage(first, File.ReadAllBytes(files[0]));
        int w = first.width - (first.width % 2);
        int h = first.height - (first.height % 2);
        Object.DestroyImmediate(first);

        var outPath = Path.Combine(root, outFile);
        Directory.CreateDirectory(Path.GetDirectoryName(outPath));

        var attrs = new VideoTrackAttributes
        {
            frameRate = new MediaRational(fps),
            width = (uint)w,
            height = (uint)h,
            includeAlpha = false
        };

        using (var encoder = new MediaEncoder(outPath, attrs))
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
            foreach (var f in files)
            {
                ImageConversion.LoadImage(tex, File.ReadAllBytes(f));
                encoder.AddFrame(tex);
            }
            Object.DestroyImmediate(tex);
        }

        var fi = new FileInfo(outPath);
        return "OK frames=" + files.Length + " -> " + outPath + " bytes=" + fi.Length;
    }
}
#endif
