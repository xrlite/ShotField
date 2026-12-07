using System;
using ShotField.Studio;

namespace ShotField.RuntimeUI
{
    public partial class TabletopDirector
    {
        /// <summary>尺度模式切换事件（消费方：StudioEnvironment 等解耦模块）。</summary>
        public static event Action<ScaleMode> ScaleModeChanged;

        /// <summary>舞台或沙盘布景切换事件（消费方：DirectorCutaway 等）。</summary>
        public static event Action StageChanged;

        private ScaleMode _lastNotifiedMode;
        private bool _hasNotifiedMode;

        private void OnEnable()
        {
            NotifyScaleModeChanged(force: true);
            NotifyStageChanged();
        }

        internal void NotifyScaleModeChanged(bool force = false)
        {
            if (DirectorCutaway.Instance != null)
                DirectorCutaway.Instance.SetTabletopMiniMode(currentMode == ScaleMode.TabletopMini);
            if (!force && _hasNotifiedMode && _lastNotifiedMode == currentMode) return;
            _hasNotifiedMode = true;
            _lastNotifiedMode = currentMode;
            ScaleModeChanged?.Invoke(currentMode);
        }

        internal void NotifyStageChanged()
        {
            if (DirectorCutaway.Instance != null)
            {
                DirectorCutaway.Instance.SetTabletopMiniMode(currentMode == ScaleMode.TabletopMini);
                DirectorCutaway.Instance.Rebuild();
            }
            StageChanged?.Invoke();
        }
    }
}
