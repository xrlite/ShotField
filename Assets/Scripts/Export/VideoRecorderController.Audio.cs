using ShotField.Core;
using UnityEngine;

namespace ShotField.Export
{
    public sealed partial class VideoRecorderController
    {
        private TimelineAudioCue[] _pendingAudioCues;
        private float _pendingDurationSeconds;

        private void BeginSessionWithAudio(string relativePath)
        {
            float expectedSeconds = _seekFrame != null && _pendingDurationSeconds > 0f
                ? _pendingDurationSeconds
                : durationSeconds;
            var cues = _pendingAudioCues;
            _pendingAudioCues = null;
            _pendingDurationSeconds = 0f;
            Debug.Log($"[MP4 Audio] prepare duration={expectedSeconds:F2}s cues={(cues != null ? cues.Length : 0)}");
            _session.Begin(width, height, targetFps, bitrate, relativePath, expectedSeconds, cues);
        }
    }
}
