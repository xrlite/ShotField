using System;
using UnityEngine;
using ShotField.Core;

namespace ShotField.Export
{
    /// <summary>
    /// 录制成片（验收规格：1920×1080、30fps 固定、15 秒、≥8Mbps、含 48kHz 立体声音轨）。
    /// 绑定相机或 RenderTexture，按目标帧率抓 RGBA 帧喂编码器并混入时间轴音频；停止后回执
    /// 文件名 / 绝对路径 / 时长 / 体积。≥3 个真实切镜由场景相机动画保证，
    /// 本组件不负责机位调度。失败显式上报，不产出假文件。
    /// </summary>
    public sealed partial class VideoRecorderController : MonoBehaviour, IPrevisVideoRecorder
    {
        [Header("Source（二选一，优先 RenderTexture）")]
        [SerializeField] private Camera sourceCamera;
        [SerializeField] private RenderTexture sourceTexture;

        [Header("Output（验收规格：1080p30 / 15s / 8Mbps）")]
        [SerializeField] private int width = 1920;
        [SerializeField] private int height = 1080;
        [SerializeField] private int targetFps = 30;
        [SerializeField] private float durationSeconds = 15f;
        [SerializeField] private int bitrate = 8_000_000;

        private VideoExportSession _session;
        private TimedCaptureClock _clock;
        private VideoExportState _state = VideoExportState.Idle;
        private Texture2D _readBuffer;
        private float _startTime;
        private Action<float> _seekFrame;
        private Action<bool, string> _exportCompleted;
        private int _exportFrame;
        private int _exportFrameCount;

        public VideoExportResult LastResult { get; private set; }
        public bool IsRecording => _state == VideoExportState.Recording;

        public event Action<VideoExportResult> OnCompleted;
        public event Action<string> OnFailed;

        public void SetOutputSize(int w, int h)
        {
            if (IsRecording || _state == VideoExportState.Processing || w <= 0 || h <= 0) return;
            width = w;
            height = h;
        }

        public void ExportTimeline(Camera camera, float seconds, Action<float> seek,
            Action<bool, string> completed, TimelineAudioCue[] audioCues = null)
        {
            if (IsRecording || _state == VideoExportState.Processing) { completed(false, "正在导出视频"); return; }
            if (camera == null || camera == Camera.main || seek == null || seconds <= 0 || !float.IsFinite(seconds))
            { completed(false, "需要至少一个已保存的摄影机镜头"); return; }
            if (!VideoExportSession.PlatformSupported(out string reason)) { completed(false, reason); return; }
            sourceCamera = camera;
            _seekFrame = seek;
            _exportCompleted = completed;
            _exportFrame = 0;
            _exportFrameCount = Mathf.CeilToInt(seconds * targetFps);
            _pendingDurationSeconds = seconds;
            _pendingAudioCues = audioCues;
            StartVideoRecording();
        }

        public void StartVideoRecording()
        {
            if (_state == VideoExportState.Recording || _state == VideoExportState.Processing) return;

            string sourceError = ValidateSource();
            if (sourceError != null) { Fail(sourceError); return; }
            if (!VideoExportSession.PlatformSupported(out string supportReason)) { Fail(supportReason); return; }

            var relativePath = VideoExportPaths.BuildRelativePath(DateTime.Now);
            _session = new VideoExportSession();
            try
            {
                BeginSessionWithAudio(relativePath);
            }
            catch (Exception ex)
            {
                _session.Dispose();
                _session = null;
                Fail("编码器初始化失败：" + ex.Message);
                return;
            }

            _clock = new TimedCaptureClock();
            _clock.BeginRecording(Time.unscaledTime, targetFps);
            _startTime = Time.unscaledTime;
            _state = VideoExportState.Recording;
            LastResult = null;
        }

        public void StopVideoRecording()
        {
            if (_state != VideoExportState.Recording) return;
            _state = VideoExportState.Processing;
            FinishSession();
        }

        private void LateUpdate()
        {
            if (_state != VideoExportState.Recording) return;
            if (_seekFrame != null)
            {
                if (_exportFrame >= _exportFrameCount) { StopVideoRecording(); return; }
                try { _seekFrame(_exportFrame / (float)targetFps); }
                catch (Exception ex) { Fail(ex.Message); return; }
                CaptureAndPush((long)_exportFrame * 1_000_000 / targetFps);
                _exportFrame++;
                return;
            }
            if (Time.unscaledTime - _startTime >= durationSeconds)
            {
                StopVideoRecording();
                return;
            }
            if (!_clock.PollSample(Time.unscaledTime, targetFps, out _)) return;
            CaptureAndPush((long)((Time.unscaledTime - _startTime) * 1_000_000.0));
        }

        private void FinishSession()
        {
            VideoExportResult result;
            try { result = _session.Finish(); }
            catch (Exception ex)
            {
                result = new VideoExportResult
                {
                    State = VideoExportState.Failed,
                    ErrorMessage = ex.Message
                };
            }
            _session?.Dispose();
            _session = null;
            LastResult = result;

            if (result.Ok)
            {
                _state = VideoExportState.Done;
                Debug.Log($"[MP4] path={result.AbsolutePath} frames={result.FrameCount} durationMs={result.DurationMs}");
                CompleteExport(true, result.FileName);
                OnCompleted?.Invoke(result);
            }
            else
            {
                _state = VideoExportState.Failed;
                CompleteExport(false, result.ErrorMessage);
                OnFailed?.Invoke(result.ErrorMessage);
            }
        }

        private string ValidateSource()
        {
            if (sourceCamera == null && sourceTexture == null) return "未绑定相机或 RenderTexture";
            if (width <= 0 || height <= 0) return "导出分辨率非法";
            if (targetFps <= 0) return "帧率非法";
            if (bitrate <= 0) return "码率非法";
            return null;
        }

        private void Fail(string message)
        {
            _state = VideoExportState.Failed;
            LastResult = new VideoExportResult { State = VideoExportState.Failed, ErrorMessage = message };
            _session?.Dispose();
            _session = null;
            CompleteExport(false, message);
            OnFailed?.Invoke(message);
        }

        private void CompleteExport(bool success, string message)
        {
            var completed = _exportCompleted;
            _seekFrame = null;
            _exportCompleted = null;
            completed?.Invoke(success, message);
        }

        private void OnDestroy()
        {
            _session?.Dispose();
            _session = null;
            if (_readBuffer != null) Destroy(_readBuffer);
        }
    }
}
