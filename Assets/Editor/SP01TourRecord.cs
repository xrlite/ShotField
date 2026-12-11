// 仅编辑器：把 SP01 的「沙盘 ⇄ 1:1」切换录成 MP4（Unity Recorder，GameView 输入）。
// 用法：进 Play Mode 后由 MCP 调用 Start() / Stop()，按键由外部模拟，录到的就是真实操作。

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEngine;

public static class SP01TourRecord
{
    static RecorderController s_Ctrl;

    public static string Start(string fileName)
    {
        if (s_Ctrl != null) return "ALREADY_RECORDING";

        var dir = System.IO.Path.Combine(Application.dataPath, "..", "Logs", "tour");
        System.IO.Directory.CreateDirectory(dir);
        var outPath = System.IO.Path.Combine(dir, fileName);

        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        settings.FrameRate = 30f;
        settings.CapFrameRate = true;

        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "SP01Tour";
        movie.Enabled = true;
        movie.RecordMode = RecordMode.Manual;
        movie.OutputFile = outPath;
        movie.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High
        };
        movie.CaptureAudio = false;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1600, OutputHeight = 900 };

        settings.AddRecorderSettings(movie);
        s_Ctrl = new RecorderController(settings);
        s_Ctrl.StartRecording();
        return "recording " + outPath + ".mp4";
    }

    public static string Stop()
    {
        if (s_Ctrl == null) return "NO_CTRL";
        s_Ctrl.StopRecording();
        s_Ctrl = null;
        return "stopped";
    }
}
#endif
