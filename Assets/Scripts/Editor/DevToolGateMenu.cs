using ShotField.Core;
using UnityEditor;

namespace ShotField.EditorTools
{
    /// <summary>
    /// Editor 桌面工具总闸的显式入口。默认关闭，正式运行与构建产物始终不绘制 IMGUI。
    /// </summary>
    public static class DevToolGateMenu
    {
        private const string MenuPath = "镜场 ShotField/开发工具/桌面工具";
        private const string SessionKey = "ShotField.DevTools.EditorEnabled";

        [InitializeOnLoadMethod]
        private static void RestoreSessionState()
        {
            DevToolGate.EditorToolsEnabled = SessionState.GetBool(SessionKey, false);
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateToggle()
        {
            Menu.SetChecked(MenuPath, DevToolGate.EditorToolsEnabled);
            return true;
        }

        [MenuItem(MenuPath)]
        private static void Toggle()
        {
            DevToolGate.EditorToolsEnabled = !DevToolGate.EditorToolsEnabled;
            SessionState.SetBool(SessionKey, DevToolGate.EditorToolsEnabled);
        }
    }
}
