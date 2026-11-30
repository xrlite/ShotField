using UnityEngine;

namespace ShotField.RuntimeUI.Diagnostics
{
    /// <summary>
    /// 只读时间戳与 UnityStats 的过渡测量器；不逐帧 Render，不污染画面与帧率。
    /// 运行时临时创建，过渡结束后自行销毁。
    /// </summary>
    public sealed class TransitionTimingProbe : MonoBehaviour
    {
        public StudioFadeTransition transition;
        public string label = "transition";
        public float startRealtime;

        private int _startDrawCalls;
        private int _maxDrawCalls;
        private bool _sampledStart;

        private static int DrawCalls
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.UnityStats.drawCalls;
#else
                return 0;
#endif
            }
        }

        public void Begin(StudioFadeTransition source, string tag)
        {
            transition = source;
            label = tag;
            startRealtime = Time.realtimeSinceStartup;
            _startDrawCalls = DrawCalls;
            _maxDrawCalls = _startDrawCalls;
            _sampledStart = true;
        }

        private void Update()
        {
            if (!_sampledStart || transition == null) return;
            _maxDrawCalls = Mathf.Max(_maxDrawCalls, DrawCalls);
            if (transition.IsRunning) return;

            float elapsed = Time.realtimeSinceStartup - startRealtime;
            int endDrawCalls = DrawCalls;
            Debug.Log($"TRANSITION_CLEAN {label} elapsed={elapsed:F3}s dcStart={_startDrawCalls} dcMax={_maxDrawCalls} dcEnd={endDrawCalls} mode={transition.tabletop.currentMode}");
            Destroy(this);
        }
    }
}
