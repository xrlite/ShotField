using System;
using System.IO;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    internal static class ReferencePackageLocation
    {
        private const string FolderName = "ShotField";

        public static string WorkingFolder
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return Path.Combine(Application.persistentDataPath, FolderName);
#else
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), FolderName);
#endif
            }
        }

        public const string Receipt = "参考包已存好 · 在本机文件的 ShotField 文件夹";

        public static string Export(SpatialWorkbench workbench, ShotData shot)
        {
            string folder = WorkingFolder;
            string path = Path.Combine(folder, $"ShotField_{shot.shotId}_{DateTime.Now:yyyyMMdd_HHmm_ssfff}_{Guid.NewGuid():N}.zip");
            Directory.CreateDirectory(folder);
            SpatialStudioLayout.ExportDynamicOrStatic(workbench, shot, workbench.monitor, path);
            if (!ShotPackageExporter.VerifyZipPackage(path, out var entries) ||
                !File.Exists(path) || new FileInfo(path).Length == 0 || entries.Count < 3)
                throw new InvalidDataException("Reference package did not pass validation");
            string location = Publish(path);
            Debug.Log("[ExportReferencePackage] Archive=" + path + " VisibleLocation=" + location);
            return path;
        }

        private static string Publish(string path)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return PublishToDownloads(path);
#else
            return path;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static string PublishToDownloads(string path)
        {
            const string relativeFolder = "Download/ShotField/";
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            using var downloads = new AndroidJavaClass("android.provider.MediaStore$Downloads");
            using var collection = downloads.GetStatic<AndroidJavaObject>("EXTERNAL_CONTENT_URI");
            using var metadata = new AndroidJavaObject("android.content.ContentValues");
            string name = Path.GetFileName(path);
            PutText(metadata, "_display_name", name);
            PutText(metadata, "mime_type", "application/zip");
            PutText(metadata, "relative_path", relativeFolder);
            PutNumber(metadata, "is_pending", 1);

            using var uri = resolver.Call<AndroidJavaObject>("insert", collection, metadata);
            if (uri == null) throw new IOException("Unable to allocate a download");
            using (var output = resolver.Call<AndroidJavaObject>("openOutputStream", uri))
            {
                if (output == null) throw new IOException("Unable to open the download");
                try { CopyPackage(path, output); }
                finally { output.Call("close"); }
            }
            using var completed = new AndroidJavaObject("android.content.ContentValues");
            PutNumber(completed, "is_pending", 0);
            if (resolver.Call<int>("update", uri, completed, "", Array.Empty<string>()) != 1)
                throw new IOException("Unable to publish the download");
            return relativeFolder + name;
        }

        private static void CopyPackage(string path, AndroidJavaObject output)
        {
            using var input = File.OpenRead(path);
            var bytes = new byte[64 * 1024];
            var signed = new sbyte[bytes.Length];
            int read;
            while ((read = input.Read(bytes, 0, bytes.Length)) > 0)
            {
                Buffer.BlockCopy(bytes, 0, signed, 0, read);
                output.Call("write", signed, 0, read);
            }
        }

        private static void PutText(AndroidJavaObject metadata, string key, string value) =>
            metadata.Call("put", key, value);

        private static void PutNumber(AndroidJavaObject metadata, string key, int value)
        {
            using var number = new AndroidJavaObject("java.lang.Integer", value);
            metadata.Call("put", key, number);
        }
#endif
    }
}
