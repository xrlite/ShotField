using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>「继续我的项目」落位：记住用户离开时在沙盘还是 1:1 现场，重进时回到同一尺度。</summary>
    public static partial class WelcomeHubProjectState
    {
        private const string LastMode1to1Key = "hub.lastMode1to1";

        /// <summary>离开项目时是否在 1:1 现场（只记用户主动切换）；「继续」按它落位，不再固定回沙盘。</summary>
        public static bool LastMode1to1 { get; private set; } = PlayerPrefs.GetInt(LastMode1to1Key, 0) == 1;

        /// <summary>项目能否进 1:1 现场：有案例布景，或属于客厅这类室内题材。</summary>
        public static bool CanResume1to1 => !string.IsNullOrEmpty(CaseResource) || !IsNonInteriorScope;

        public static void SaveLastMode1to1(bool value)
        {
            if (LastMode1to1 == value) return;
            LastMode1to1 = value;
            PlayerPrefs.SetInt(LastMode1to1Key, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
