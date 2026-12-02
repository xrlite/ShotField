using System;
using UnityEngine;

namespace ShotField.Core
{
    public interface IPrevisVideoRecorder
    {
        bool IsRecording { get; }
        void ExportTimeline(Camera camera, float seconds, Action<float> seek, Action<bool, string> completed);
    }
}
