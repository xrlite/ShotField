#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ShotField.Core;
using UnityEditor;
using UnityEngine;

namespace ShotField.Export.EditorTools
{
    /// <summary>
    /// 编辑器内一键静态自测：插件产物在位（含 AAC 音频）、TimelineAudioRenderer 48kHz 混音与重采样、
    /// 帧缓冲格式正确、回执 DTO 文案齐全、平台守卫生效。
    /// </summary>
    public static class VideoExportSelfTest
    {
        private const string JarRelative =
            "Assets/Plugins/Android/libs/shotfield-video-encoder.jar";
        private const string JavaRelative =
            "Assets/Plugins/Android/source-java/com/haoyunlai/shotfield/ShotFieldVideoEncoder.java";

        [MenuItem("ShotField/Export/MP4 链路自测（编辑器）")]
        public static void Run()
        {
            var logs = new System.Collections.Generic.List<string>();
            try
            {
                CheckPluginArtifacts(logs);
                CheckAudioRenderer(logs);
                CheckFileName();
                CheckFrameBuffer();
                CheckResultDto();
                CheckPlatformGuard();
                logs.Add("SELF-TEST PASS：mp4 音视频导出链路静态检查通过（真机/模拟器编码未验证）");
            }
            catch (Exception ex)
            {
                logs.Add("SELF-TEST FAIL：" + ex.Message);
                Debug.LogError(string.Join("\n", logs));
                throw;
            }
            Debug.Log(string.Join("\n", logs));
        }

        private static void CheckPluginArtifacts(System.Collections.Generic.List<string> logs)
        {
            string jarPath = Path.GetFullPath(JarRelative);
            if (!File.Exists(jarPath)) throw new FileNotFoundException("缺少编码器 jar：" + jarPath);
            var jarInfo = new FileInfo(jarPath);
            if (jarInfo.Length <= 0) throw new InvalidOperationException("编码器 jar 为 0 字节");

            string javaPath = Path.GetFullPath(JavaRelative);
            if (!File.Exists(javaPath)) throw new FileNotFoundException("缺少 Java 源码：" + javaPath);
            string source = File.ReadAllText(javaPath);
            if (!source.Contains("MediaMuxer")) throw new InvalidOperationException("Java 源码未引用 MediaMuxer");
            if (!source.Contains("MIMETYPE_VIDEO_AVC")) throw new InvalidOperationException("Java 源码未配置 AVC");
            if (!source.Contains("MIMETYPE_AUDIO_AAC")) throw new InvalidOperationException("Java 源码未配置 MIMETYPE_AUDIO_AAC");
            if (!source.Contains("configureAudio") || !source.Contains("pushAudioPcm16"))
                throw new InvalidOperationException("Java 源码缺少音频配置/推流接口");

            logs.Add($"[1] 插件在位（AVC+AAC）：jar {jarInfo.Length} 字节，Java 源码 {source.Length} 字符");
        }

        private static void CheckAudioRenderer(System.Collections.Generic.List<string> logs)
        {
            var cues = new[] { new TimelineAudioCue { clipKey = "Shutter", startTime = 0.1f, duration = 0.25f, gain = 0.25f } };
            float[] stereo = TimelineAudioRenderer.RenderStereo48k(0.5f, cues);
            int expectedFloats = Mathf.CeilToInt(0.5f * TimelineAudioRenderer.SampleRate) * TimelineAudioRenderer.Channels;
            if (stereo.Length != expectedFloats)
                throw new InvalidOperationException($"48kHz 立体声长度异常：{stereo.Length} != {expectedFloats}");
            for (int i = 0; i < stereo.Length; i++)
            {
                if (!float.IsFinite(stereo[i]) || Mathf.Abs(stereo[i]) > 0.9801f)
                    throw new InvalidOperationException($"音频样本超限或非有限值：{stereo[i]}");
            }
            byte[] pcm16 = TimelineAudioRenderer.ToPcm16Bytes(stereo);
            if (pcm16.Length != stereo.Length * 2)
                throw new InvalidOperationException($"PCM16 字节长度异常：{pcm16.Length}");

            const int srcFrames = 4410;
            var clip44k = AudioClip.Create("SelfTest_44k", srcFrames, 1, 44100, false);
            try
            {
                var srcData = new float[srcFrames];
                for (int i = 0; i < srcFrames; i++)
                    srcData[i] = Mathf.Sin(2f * Mathf.PI * 440f * i / 44100f) * 0.5f;
                clip44k.SetData(srcData, 0);
                if (!TimelineAudioRenderer.TryResampleClipToStereo48k(clip44k, out float[] resampled))
                    throw new InvalidOperationException("44.1kHz -> 48kHz 重采样返回 false");
                int expectedResampled = (int)Math.Round((double)srcFrames * 48000 / 44100) * 2;
                if (resampled.Length != expectedResampled || Mathf.Abs(resampled[100]) <= 1e-5f)
                    throw new InvalidOperationException($"44.1kHz 重采样结果异常：len={resampled.Length}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip44k);
            }
            logs.Add($"[2] 音频管线：48kHz 立体声 ({stereo.Length} floats) + 44.1kHz 重采样校验通过");
        }

        private static void CheckFileName()
        {
            var when = new DateTime(2026, 11, 23, 14, 30, 0);
            var rel = VideoExportPaths.BuildRelativePath(when);
            if (rel != "Build/Video/SC01_Demo_20261123_1430.mp4")
                throw new InvalidOperationException("相对路径规则不符：" + rel);
            if (!Regex.IsMatch(VideoExportPaths.BuildFileName(when), @"^SC01_Demo_\d{8}_\d{4}\.mp4$"))
                throw new InvalidOperationException("文件名规则不符：" + rel);
            if (rel.ToLowerInvariant().Contains("final"))
                throw new InvalidOperationException("文件名禁用 final 后缀");
        }

        private static void CheckFrameBuffer()
        {
            const int w = 16;
            const int h = 16;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                var pixels = texture.GetPixels();
                for (int i = 0; i < pixels.Length; i++)
                {
                    float t = (float)i / pixels.Length;
                    pixels[i] = new Color(t, 1f - t, 0.5f, 1f);
                }
                texture.SetPixels(pixels);
                texture.Apply(false);

                byte[] raw = texture.GetRawTextureData<byte>().ToArray();
                if (raw.Length != w * h * 4)
                    throw new InvalidOperationException($"RGBA 缓冲长度异常：{raw.Length}");
                if (raw.Distinct().Count() <= 1)
                    throw new InvalidOperationException("测试帧是纯色，缓冲通路可疑");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static void CheckResultDto()
        {
            var done = new VideoExportResult
            {
                State = VideoExportState.Done,
                FileName = "SC01_Demo_test.mp4",
                DurationMs = 15000,
                ByteSize = 9_000_000,
                FrameCount = 450
            };
            if (!done.Ok) throw new InvalidOperationException("有效回执未判定为 Ok");
            if (!done.Summary.Contains("已保存") || !done.Summary.Contains("SC01_Demo_test.mp4"))
                throw new InvalidOperationException("成功回执文案缺文件名");

            var failed = new VideoExportResult
            {
                State = VideoExportState.Failed,
                ErrorMessage = "编码器初始化失败：boom"
            };
            if (failed.Ok) throw new InvalidOperationException("失败回执被误判为 Ok");
            if (!failed.Summary.Contains("导出失败")) throw new InvalidOperationException("失败回执文案缺原因");
        }

        private static void CheckPlatformGuard()
        {
            bool supported = VideoExportSession.PlatformSupported(out string reason);
            bool windowsPreview = Application.platform == RuntimePlatform.WindowsEditor;
            if (supported != windowsPreview || (!supported && string.IsNullOrWhiteSpace(reason)))
                throw new InvalidOperationException("编辑器编码平台守卫与当前平台不符");
        }
    }
}
#endif
