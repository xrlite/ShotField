using System;
using UnityEngine;

namespace ShotField.Core
{
    [Serializable]
    public struct TimelineAudioCue
    {
        public string clipKey;
        public float startTime;
        public float duration;
        public float gain;
    }

    public interface IPrevisVideoRecorder
    {
        bool IsRecording { get; }
        void ExportTimeline(
            Camera camera,
            float seconds,
            Action<float> seek,
            Action<bool, string> completed,
            TimelineAudioCue[] audioCues = null);
    }
}
