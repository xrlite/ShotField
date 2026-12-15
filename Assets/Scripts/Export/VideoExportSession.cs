using System;
using System.IO;
using ShotField.Core;
using UnityEngine;

namespace ShotField.Export
{
    /// <summary>
    /// 封装 Android 原生音视频编码与 Windows Unity 预览编码，统一返回成片回执。
    /// </summary>
    public sealed partial class VideoExportSession : IDisposable
    {
#if !UNITY_EDITOR_WIN
        private const string JavaClassName = "com.haoyunlai.shotfield.ShotFieldVideoEncoder";
        private AndroidJavaObject _encoder;
        private byte[] _androidPcm16;
        private byte[] _androidFrameBuffer;
        private int _androidPcmFrameCursor;
        private int _androidFps;
        private TimelineAudioCue[] _androidAudioCues;
#endif
        private bool _configured;
        private int _frameCount;

        public bool IsConfigured => _configured;
        public int FrameCount => _frameCount;

        public static bool PlatformSupported(out string reason)
        {
#if UNITY_EDITOR_WIN
            reason = null;
            return true;
#else
            if (Application.platform != RuntimePlatform.Android)
            {
                reason = "当前平台不支持应用内 mp4 导出";
                return false;
            }
            reason = null;
            return true;
#endif
        }

        public void Begin(int width, int height, int fps, int bitrate, string fileName,
            float durationSeconds = 0f, TimelineAudioCue[] audioCues = null)
        {
            if (!PlatformSupported(out string supportReason))
                throw new PlatformNotSupportedException(supportReason);
            if (_configured) throw new InvalidOperationException("session already started");
            if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentException("file name is empty");

#if UNITY_EDITOR_WIN
            BeginEditor(width, height, fps, fileName, durationSeconds, audioCues);
#else
            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            if (activity == null) throw new InvalidOperationException("Android activity unavailable");

            _encoder = new AndroidJavaObject(JavaClassName, activity);
            _encoder.Call("configure", width, height, fps, bitrate, fileName);
            _encoder.Call("configureAudio", TimelineAudioRenderer.SampleRate, TimelineAudioRenderer.Channels, 128000);
            _androidFps = Mathf.Max(1, fps);
            _androidAudioCues = audioCues;
            float seedSeconds = durationSeconds > 0f ? durationSeconds : 15f;
            _androidPcm16 = TimelineAudioRenderer.RenderPcm16Stereo48k(seedSeconds, audioCues);
            _androidPcmFrameCursor = 0;
            PushAndroidAudioUpToFrame(Mathf.Min(1920, _androidPcm16.Length / 4));
#endif
            _configured = true;
            _frameCount = 0;
        }

        public void PushFrame(Texture2D frame, long timestampUs)
        {
            if (!_configured) throw new InvalidOperationException("session not started");
            if (frame == null) throw new ArgumentNullException(nameof(frame));
#if UNITY_EDITOR_WIN
            if (!_editorEncoder.AddFrame(frame)) throw new InvalidOperationException("编辑器编码器拒绝了视频帧");
            PushEditorFrameAudio(_frameCount + 1);
#else
            int targetAudioFrames = (int)((long)(_frameCount + 1) * TimelineAudioRenderer.SampleRate / _androidFps);
            PushAndroidAudioUpToFrame(targetAudioFrames);
            // 每帧一次 8MB 的 ToArray() 会在设备上疯狂触发 GC（实测模拟器编码只有 ~2fps）。
            // 改成复用一块缓冲：GetRawTextureData 是零拷贝视图，CopyTo 直接落进复用的数组。
            var raw = frame.GetRawTextureData<byte>();
            if (_androidFrameBuffer == null || _androidFrameBuffer.Length != raw.Length)
                _androidFrameBuffer = new byte[raw.Length];
            raw.CopyTo(_androidFrameBuffer);
            _encoder.Call("pushFrame", _androidFrameBuffer, timestampUs);
#endif
            _frameCount++;
        }

        /// <summary>停止编码、封装 mp4，回收原生对象；回执始终返回，不向外抛。</summary>
        public VideoExportResult Finish()
        {
            var result = new VideoExportResult();
            if (!_configured)
            {
                result.State = VideoExportState.Failed;
                result.ErrorMessage = "会话未开始";
                return result;
            }

            try
            {
#if UNITY_EDITOR_WIN
                return FinishEditor();
#else
                if (_frameCount > 0)
                {
                    int targetAudioFrames = Mathf.Max(1, Mathf.RoundToInt((float)_frameCount * TimelineAudioRenderer.SampleRate / _androidFps));
                    PushAndroidAudioUpToFrame(targetAudioFrames);
                }
                _encoder.Call("stop");
                string absolutePath = SafeCallString("getOutputPath");
                result.AbsolutePath = absolutePath ?? string.Empty;
                result.FileName = string.IsNullOrEmpty(absolutePath) ? string.Empty : Path.GetFileName(absolutePath);
                result.DurationMs = SafeCallLong("getDurationMs");
                result.ByteSize = SafeCallLong("getFileSizeBytes");
                result.Width = SafeCallInt("getWidth");
                result.Height = SafeCallInt("getHeight");
                result.FrameCount = SafeCallInt("getFrameCount");

                string javaError = SafeCallString("getError");
                if (result.ByteSize <= 0 || result.FrameCount <= 0)
                {
                    result.State = VideoExportState.Failed;
                    result.ErrorMessage = string.IsNullOrEmpty(javaError)
                        ? "编码器未产出有效画面（0 帧或 0 字节）"
                        : javaError;
                }
                else
                {
                    result.State = VideoExportState.Done;
                }
#endif
            }
            catch (Exception ex)
            {
                result.State = VideoExportState.Failed;
                result.ErrorMessage = ex.Message;
            }
            finally
            {
                Dispose();
            }
            return result;
        }

        public void Dispose()
        {
#if UNITY_EDITOR_WIN
            CloseEditorEncoder();
#else
            if (_encoder != null)
            {
                try { _encoder.Call("release"); } catch { }
                _encoder.Dispose();
                _encoder = null;
            }
            _androidPcm16 = null;
            _androidFrameBuffer = null;
            _androidAudioCues = null;
#endif
            _configured = false;
        }

#if !UNITY_EDITOR_WIN
        private void PushAndroidAudioUpToFrame(int targetAudioFrame)
        {
            if (_encoder == null) return;
            if (_androidPcm16 == null || _androidPcm16.Length / 4 < targetAudioFrame)
            {
                float neededSec = Math.Max(0.1f, targetAudioFrame / (float)TimelineAudioRenderer.SampleRate);
                _androidPcm16 = TimelineAudioRenderer.RenderPcm16Stereo48k(neededSec, _androidAudioCues);
            }
            int availableFrames = _androidPcm16.Length / 4;
            int clampedTarget = Math.Min(availableFrames, targetAudioFrame);
            if (clampedTarget <= _androidPcmFrameCursor) return;

            int frameDelta = clampedTarget - _androidPcmFrameCursor;
            int byteOffset = _androidPcmFrameCursor * 4;
            int byteLength = frameDelta * 4;
            byte[] slice = new byte[byteLength];
            Buffer.BlockCopy(_androidPcm16, byteOffset, slice, 0, byteLength);
            long ptsUs = (long)_androidPcmFrameCursor * 1_000_000L / TimelineAudioRenderer.SampleRate;
            _encoder.Call("pushAudioPcm16", slice, ptsUs);
            _androidPcmFrameCursor = clampedTarget;
        }

        private string SafeCallString(string method) { try { return _encoder.Call<string>(method); } catch { return null; } }
        private long SafeCallLong(string method) { try { return _encoder.Call<long>(method); } catch { return 0L; } }
        private int SafeCallInt(string method) { try { return _encoder.Call<int>(method); } catch { return 0; } }
#endif
    }
}
