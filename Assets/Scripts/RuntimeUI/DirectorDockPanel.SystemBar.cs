using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 面板右下固定三键位：返回 / 撤销 / 保存（UI 全局状态模型 D4「如何取消/返回/保存」）。
    /// 五个页签切换时三键不消失；撤销与保存都接现成入口，不另造撤销栈或存档路径。
    /// </summary>
    public sealed partial class DirectorDockPanel
    {
        private Button _undoBtn;

        /// <summary>常驻件：右上「归位」+ 左下状态文案 + 右下固定三键位。状态文案占左下并左对齐，避免与键位重叠。</summary>
        private void BuildChrome(Transform root)
        {
            // 面板可自由拖动后需要一个回来的入口：右上角小圆钮，把窗口摆回视线正前方。
            var recenter = RuntimeUiFactory.CreateTmpButton(root, "DockCenterBtn", "归位",
                new Vector2(322f, 160f), new Vector2(58f, 36f), TabNormal,
                () =>
                {
                    GetComponent<DirectorDockGrab>()?.SnapInFront();
                    SetStatus("面板已回到视野正前方");
                });
            var centerLabel = recenter.GetComponentInChildren<TMP_Text>();
            if (centerLabel != null) { centerLabel.fontSize = 17f; centerLabel.fontStyle = FontStyles.Bold; }

            _status = RuntimeUiFactory.CreateTmpLabel(root, "DockStatus", "",
                22, new Vector2(-170f, -167f), new Vector2(370f, 44f), new Color(0.87f, 0.82f, 0.72f));
            _status.alignment = TextAlignmentOptions.MidlineLeft;
            _status.overflowMode = TextOverflowModes.Ellipsis;
            BuildSystemBar(root);
        }

        private void BuildSystemBar(Transform root)
        {
            CreateDockButton(root, "SysBackBtn", "返回", new Vector2(174f, -167f), new Vector2(72f, 44f), null, GoBack);
            _undoBtn = CreateDockButton(root, "SysUndoBtn", "撤销", new Vector2(250f, -167f), new Vector2(72f, 44f), null, UndoFromBar);
            CreateDockButton(root, "SysSaveBtn", "保存", new Vector2(326f, -167f), new Vector2(72f, 44f), null, SaveProjectFromDock);
        }

        /// <summary>退一层：先关面板内的二级层，再收起打开的空间卡片，最后才收起面板本身。创作态不动。</summary>
        private void GoBack()
        {
            if (DockBackLayer.CloseTopmost()) { SetStatus("已返回上一层"); return; }
            var cards = FindAnyObjectByType<ThreeCardWorkspace>(FindObjectsInactive.Include);
            string[] order = { ThreeCardWorkspace.DrawerId, ThreeCardWorkspace.TimelineId, ThreeCardWorkspace.MonitorId };
            foreach (string id in order)
            {
                if (cards == null || !cards.IsOpen(id)) continue;
                cards.ToggleCard(id);
                SetStatus("已收起「" + cards.GetCard(id)?.Title + "」，创作进度已保留");
                return;
            }
            Close();
        }

        private void UndoFromBar()
        {
            var bench = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include);
            bool ok = bench != null && bench.library != null && bench.library.Undo();
            if (ok) bench.RefreshUI();
            SetStatus(ok ? "已撤销上一步" : "没有可撤销的操作");
        }

        /// <summary>保存当前项目：剧本与空间设置 + 最新镜头护照。故事页「保存项目」与右下「保存」共用这一条路径。</summary>
        private void SaveProjectFromDock()
        {
            string script = _scriptField != null ? _scriptField.text : WelcomeHubProjectState.PendingScriptText;
            var library = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library;
            if (string.IsNullOrWhiteSpace(script) && (library == null || library.Count == 0) &&
                !WelcomeHubProjectState.HasUnsavedTimelineContent())
            {
                SetStatus("先写下故事、录一段表演或拍一个镜头");
                return;
            }
            if (!WelcomeHubProjectState.SaveProjectMetadata(script, WelcomeHubProjectState.IsNonInteriorScope))
            {
                SetStatus("项目保存失败，请重试");
                return;
            }
            library?.TriggerAutoSave();
            SetStatus("项目已保存");
        }
    }
}
