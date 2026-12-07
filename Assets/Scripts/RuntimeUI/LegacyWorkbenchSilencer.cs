using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 旧「六窗口空间工作台」显隐收口（2026-12-06）。
    ///
    /// 背景：Spatial_Workbench_Canvas 上挂着 TabletopDirector / DirectorTimeline / ThreeCardWorkspace 等
    /// 一整套核心组件，**绝不能整体 SetActive(false)**；但它同时也是旧按钮墙的宿主，
    /// 在 1:1 态会在远处露出一角深蓝残片，和新的导演机窗口并排时像另一个时代的产物。
    ///
    /// 策略：导演机面板打开时把这些窗口整体收起，面板关闭时按原样恢复。
    /// 功能不删——沙盘态（面板关闭）旧窗口照常可点；1:1 态视野干净。
    /// 只改子窗口的 activeSelf，不动 canvas 本体与任何组件。
    /// </summary>
    public static class LegacyWorkbenchSilencer
    {
        private const string CanvasName = "Spatial_Workbench_Canvas";

        // 只收 UI 窗口与散落按钮；带功能组件的根节点（canvas 本体）不在列表里。
        // ComfortSettingsPanel（防晕 / 舒适设置）刻意保留：它是安全功能，1:1 态也必须可达。
        private static readonly string[] WindowNames =
        {
            "WindowA_Monitor", "WindowB_Controls", "WindowC_HUD", "WindowD_PropBrowser",
            "WindowE_Inspector", "WindowF_Timeline", "WindowD_Lighting", "LightingConsole",
            "Notify", "PlayMotion", "PlayActor", "ScreenShot", "ToggleBoard",
            "ExportBtn", "UndoBtn", "RedoBtn", "HistoryText", "StoryBtn", "ReviewBtn", "CompareBtn",
            "ReviewProgress", "ChainRoot"
        };

        private static readonly System.Collections.Generic.Dictionary<Transform, bool> _original =
            new System.Collections.Generic.Dictionary<Transform, bool>();

        /// <summary>hidden=true 收起旧窗口；false 按进入前的 activeSelf 逐个还原。</summary>
        public static void Apply(bool hidden)
        {
            var canvas = GameObject.Find(CanvasName);
            if (canvas != null)
            {
                foreach (var name in WindowNames)
                {
                    var child = canvas.transform.Find(name);
                    if (child == null) continue;
                    if (hidden)
                    {
                        if (!_original.ContainsKey(child)) _original[child] = child.gameObject.activeSelf;
                        child.gameObject.SetActive(false);
                    }
                    else if (_original.TryGetValue(child, out bool was))
                    {
                        child.gameObject.SetActive(was);
                    }
                }
            }
            // 演员上下文气泡由 ActorContextBubble 自己在 LateUpdate 里判断（面板开着就收起），
            // 这里不重复处理，避免和它每帧的 SetActive 打架。
            if (!hidden) _original.Clear();
        }
    }
}
