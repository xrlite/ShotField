using System;
using System.IO;
using UnityEngine;

namespace ShotField.Import
{
    /// <summary>
    /// Android SAF（Storage Access Framework）接线点。
    /// <para>Editor / Standalone：路径直接透传。</para>
    /// <para>Android：用户从 SAF 选择器拿到的是 <c>content://</c> URI，不能直接走 File.ReadAllText；
    /// 必须先通过 ContentResolver 打开流，复制进应用沙盒 <c>persistentDataPath/imports/</c>，再交给导入器解析。</para>
    /// <para>Java 侧（shotfield-script-picker.jar，ShotFieldScriptPicker）已实现：
    /// ① ACTION_OPEN_DOCUMENT 选择器 + MIME 过滤（txt/md/docx/pdf）；
    /// ② takePersistableUriPermission 持久化 URI 授权；
    /// ③ 选择结果经 UnityPlayer.UnitySendMessage 回传 Unity。</para>
    /// <para>本桥接负责「URI → 沙盒本地文件」；回传接收端见 <see cref="ScriptImportReceiver"/>。</para>
    /// <para>宿主 Activity 在 onActivityResult 中
    /// 转发到 ShotFieldScriptPicker.handleActivityResult；场景内建名为
    /// <see cref="PickerGameObject"/> 的 GameObject 并挂上 ScriptImportReceiver。</para>
    /// </summary>
    public static class AndroidScriptFileBridge
    {
        private const string ImportFolder = "imports";

        /// <summary>UnitySendMessage 目标 GameObject 名，与 Java 侧常量一致。</summary>
        public const string PickerGameObject = "ShotFieldScriptImport";

        private const string PickerJavaClass = "com.haoyunlai.shotfield.ShotFieldScriptPicker";

        /// <summary>
        /// 把选中的文件（Editor 下为本地路径，Android 下为 content:// URI）复制进沙盒，返回可被导入器读取的本地路径。
        /// </summary>
        public static bool TryCopyToSandbox(string uriOrPath, out string sandboxPath, out string reason,
            string displayName = null)
        {
            sandboxPath = string.Empty;
            reason = string.Empty;

#if UNITY_ANDROID && !UNITY_EDITOR
            if (IsContentUri(uriOrPath))
                return CopyContentUri(uriOrPath, displayName, out sandboxPath, out reason);

            sandboxPath = uriOrPath;
            return true;
#else
            sandboxPath = uriOrPath;
            return true;
#endif
        }

        /// <summary>
        /// 在 Android 上唤起 SAF 选择器；Editor / Standalone 下返回 false。
        /// 选中结果由 <see cref="ScriptImportReceiver"/> 经 UnitySendMessage 接收。
        /// </summary>
        public static bool OpenPicker()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null)
                {
                    Debug.LogWarning("[ScriptImport] currentActivity 为空，无法唤起选择器。");
                    return false;
                }

                using var picker = new AndroidJavaObject(PickerJavaClass, activity);
                return picker.Call<bool>("pickScriptFile");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ScriptImport] 唤起 SAF 选择器失败：{ex.Message}");
                return false;
            }
#else
            Debug.LogWarning("[ScriptImport] SAF 选择器仅在 Android 真机可用。");
            return false;
#endif
        }

        private static bool IsContentUri(string uri)
        {
            return uri != null && uri.StartsWith("content://", StringComparison.OrdinalIgnoreCase);
        }

#if UNITY_ANDROID && !UNITY_EDITOR

        private static bool CopyContentUri(string uri, string displayName, out string sandboxPath, out string reason)
        {
            sandboxPath = string.Empty;
            reason = string.Empty;
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null) throw new IOException("Android Activity 暂不可用");

                using var uriType = new AndroidJavaClass("android.net.Uri");
                using var parsedUri = uriType.CallStatic<AndroidJavaObject>("parse", uri);
                using var resolver = activity.Call<AndroidJavaObject>("getContentResolver");
                using var input = resolver.Call<AndroidJavaObject>("openInputStream", parsedUri);
                if (input == null) throw new IOException("系统未返回可读文件流");

                using var bytes = new MemoryStream();
                CopyToMemory(input, bytes);
                string extension = Path.GetExtension(displayName ?? string.Empty).ToLowerInvariant();
                if (extension != ".txt" && extension != ".md" && extension != ".docx" && extension != ".pdf")
                    throw new IOException("文件没有可识别的剧本格式");
                string folder = Path.Combine(Application.persistentDataPath, ImportFolder);
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + extension);
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                bytes.WriteTo(file);
                sandboxPath = path;
                return true;
            }
            catch (Exception ex)
            {
                reason = $"SAF 文件导入失败：{ex.Message}";
                return false;
            }
        }

        private static void CopyToMemory(AndroidJavaObject input, MemoryStream destination)
        {
            const int capacity = 8192;
            var managed = new byte[capacity];
            using var channels = new AndroidJavaClass("java.nio.channels.Channels");
            using var channel = channels.CallStatic<AndroidJavaObject>("newChannel", input);
            using var bufferType = new AndroidJavaClass("java.nio.ByteBuffer");
            using var buffer = bufferType.CallStatic<AndroidJavaObject>("allocate", capacity);
            try
            {
                while (true)
                {
                    int read = channel.Call<int>("read", buffer);
                    if (read < 0) break;
                    if (read == 0) throw new IOException("文件流没有返回内容");
                    if (destination.Length + read > ScriptImporterRouter.MaxFileBytes)
                        throw new IOException("文件超过 25 MB");
                    var javaBytes = buffer.Call<sbyte[]>("array");
                    Buffer.BlockCopy(javaBytes, 0, managed, 0, read);
                    destination.Write(managed, 0, read);
                    using var cleared = buffer.Call<AndroidJavaObject>("clear");
                }
            }
            finally { channel.Call("close"); }
        }
#endif
    }
}
