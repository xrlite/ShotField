#if UNITY_EDITOR_WIN
using System;
using System.IO;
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

        private void BeginEditor(int width, int height, int fps, string fileName)
        {
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../..", "05_验证记录", "Video"));
            Directory.CreateDirectory(folder);
            var name = Path.GetFileNameWithoutExtension(fileName) + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            _editorPath = Path.Combine(folder, name + ".mp4");
            _editorStagingPath = Path.Combine(folder, name + ".encoding.mp4");
            var attributes = new VideoTrackAttributes
            {
                frameRate = new MediaRational(fps),
                width = (uint)width,
                height = (uint)height,
                includeAlpha = false,
                bitRateMode = UnityEditor.VideoBitrateMode.High
            };
            _editorEncoder = new MediaEncoder(_editorStagingPath, attributes);
            _editorWidth = width;
            _editorHeight = height;
            _editorFps = fps;
        }

        private VideoExportResult FinishEditor()
        {
            CloseEditorEncoder();
            if (_frameCount <= 0) throw new InvalidOperationException("编辑器编码器未接收到视频帧");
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
            encoder?.Dispose();
        }
    }
}
#endif
