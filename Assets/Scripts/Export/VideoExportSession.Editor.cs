#if UNITY_EDITOR_WIN
using System;
using System.IO;
using ShotField.Core;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine;

namespace ShotField.Export
{
    public sealed partial class VideoExportSession
    {
        private MediaEncoder _editorEncoder;
        private string _editorPath;
        private string _editorStagingPath;
        private int _editorWidth, _editorHeight, _editorFps;
        private float[] _editorAudioSamples;
        private int _editorAudioFramesPushed;
        private TimelineAudioCue[] _editorAudioCues;

        private void BeginEditor(int width, int height, int fps, string fileName, float durationSeconds, TimelineAudioCue[] audioCues)
        {
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../..", "05_验证记录", "Video"));
            Directory.CreateDirectory(folder);
            var name = Path.GetFileNameWithoutExtension(fileName) + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            _editorPath = Path.Combine(folder, name + ".mp4");
            _editorStagingPath = Path.Combine(folder, name + ".encoding.mp4");
            var videoAttributes = new VideoTrackAttributes
            {
                frameRate = new MediaRational(fps),
                width = (uint)width,
                height = (uint)height,
                includeAlpha = false,
                bitRateMode = UnityEditor.VideoBitrateMode.High
            };
            var audioAttributes = new AudioTrackAttributes
            {
                sampleRate = new MediaRational(TimelineAudioRenderer.SampleRate),
                channelCount = TimelineAudioRenderer.Channels,
                language = "und"
            };
            _editorEncoder = new MediaEncoder(_editorStagingPath, videoAttributes, audioAttributes);
            _editorWidth = width;
            _editorHeight = height;
            _editorFps = fps;
            _editorAudioCues = audioCues;
            _editorAudioFramesPushed = 0;
            _editorAudioSamples = durationSeconds > 0f
                ? TimelineAudioRenderer.RenderStereo48k(durationSeconds, audioCues)
                : null;
        }

        private void PushEditorFrameAudio(int nextVideoFrameCount)
        {
            if (_editorEncoder == null || _editorAudioSamples == null) return;
            int totalAvailableFrames = _editorAudioSamples.Length / TimelineAudioRenderer.Channels;
            int targetAudioFrames = Math.Min(totalAvailableFrames,
                (int)((long)nextVideoFrameCount * TimelineAudioRenderer.SampleRate / Math.Max(1, _editorFps)));
            if (targetAudioFrames <= _editorAudioFramesPushed) return;
            AddEditorAudioSlice(_editorAudioSamples, _editorAudioFramesPushed, targetAudioFrames - _editorAudioFramesPushed);
            _editorAudioFramesPushed = targetAudioFrames;
        }

        private void FlushRemainingEditorAudio()
        {
            if (_editorEncoder == null || _frameCount <= 0) return;
            int targetTotalFrames = Mathf.Max(1,
                Mathf.RoundToInt((float)_frameCount * TimelineAudioRenderer.SampleRate / Math.Max(1, _editorFps)));
            if (_editorAudioFramesPushed >= targetTotalFrames) return;

            if (_editorAudioSamples == null || _editorAudioSamples.Length / TimelineAudioRenderer.Channels < targetTotalFrames)
            {
                float fallbackDuration = _frameCount / (float)Mathf.Max(1, _editorFps);
                _editorAudioSamples = TimelineAudioRenderer.RenderStereo48k(fallbackDuration, _editorAudioCues);
            }
            int avail = _editorAudioSamples.Length / TimelineAudioRenderer.Channels;
            int endFrame = Math.Min(avail, targetTotalFrames);
            if (endFrame > _editorAudioFramesPushed)
            {
                AddEditorAudioSlice(_editorAudioSamples, _editorAudioFramesPushed, endFrame - _editorAudioFramesPushed);
                _editorAudioFramesPushed = endFrame;
            }
        }

        private void AddEditorAudioSlice(float[] interleaved, int startFrame, int frameCount)
        {
            const int chunkFrames = TimelineAudioRenderer.SampleRate;
            int offsetFrames = 0;
            while (offsetFrames < frameCount)
            {
                int batchFrames = Math.Min(chunkFrames, frameCount - offsetFrames);
                int floatCount = batchFrames * TimelineAudioRenderer.Channels;
                var native = new NativeArray<float>(floatCount, Allocator.Persistent);
                try
                {
                    NativeArray<float>.Copy(interleaved, (startFrame + offsetFrames) * TimelineAudioRenderer.Channels, native, 0, floatCount);
                    if (!_editorEncoder.AddSamples(native))
                        throw new InvalidOperationException("编辑器编码器拒绝了音频采样");
                }
                finally
                {
                    native.Dispose();
                }
                offsetFrames += batchFrames;
            }
        }

        private VideoExportResult FinishEditor()
        {
            if (_frameCount <= 0)
            {
                CloseEditorEncoder();
                throw new InvalidOperationException("编辑器编码器未接收到视频帧");
            }
            FlushRemainingEditorAudio();
            CloseEditorEncoder();
            var file = new FileInfo(_editorStagingPath);
            if (!file.Exists || file.Length <= 0) throw new IOException("编辑器编码器未生成有效视频");
            long bytes = file.Length;
            File.Move(_editorStagingPath, _editorPath);
            return new VideoExportResult
            {
                State = VideoExportState.Done,
                AbsolutePath = _editorPath,
                FileName = Path.GetFileName(_editorPath),
                Width = _editorWidth,
                Height = _editorHeight,
                DurationMs = (long)_frameCount * 1000 / _editorFps,
                FrameCount = _frameCount,
                ByteSize = bytes
            };
        }

        private void CloseEditorEncoder()
        {
            var encoder = _editorEncoder;
            _editorEncoder = null;
            _editorAudioSamples = null;
            _editorAudioCues = null;
            encoder?.Dispose();
        }
    }
}
#endif
