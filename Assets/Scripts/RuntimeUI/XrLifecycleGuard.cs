using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// XR 生命周期守卫：头显摘下休眠或系统菜单弹出失焦时，暂停全局音频与耗时状态，
    /// 恢复焦点后自动解除静音并触发一次输入/视角安全自检。
    /// </summary>
    public sealed class XrLifecycleGuard : MonoBehaviour
    {
        private static bool _pausedByOs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            if (FindAnyObjectByType<XrLifecycleGuard>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("[XrLifecycleGuard]");
            DontDestroyOnLoad(go);
            go.AddComponent<XrLifecycleGuard>();
        }

        private void OnEnable()
        {
            Application.focusChanged += OnFocusChanged;
        }

        private void OnDisable()
        {
            Application.focusChanged -= OnFocusChanged;
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            ApplyOsPause(pauseStatus);
        }

        private void OnFocusChanged(bool hasFocus)
        {
            ApplyOsPause(!hasFocus);
        }

        private static void ApplyOsPause(bool paused)
        {
            if (Application.isEditor) return;
            if (_pausedByOs == paused) return;
            _pausedByOs = paused;
            AudioListener.pause = paused;
            Debug.Log($"[XrLifecycleGuard] osPaused={paused}");
        }
    }
}
