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
        private GameObject _systemBar;
        private TMP_Text _leakBadge;
        private ShotField.Studio.DirectorCutaway _cutawayBound;

        /// <summary>底部左区状态与剖视透视提示，与右侧内置三键对齐。</summary>
        private void BuildChrome(Transform root)
        {
            SpatialUiKit.Divider(root, -158f, 780f);
            _leakBadge = RuntimeUiFactory.CreateTmpLabel(root, "CutawayLeakBadge", "",
                (int)SpatialUiKit.Caption, new Vector2(-205f, -175f), new Vector2(370f, 26f),
                SpatialUiKit.Warning, FontStyle.Bold);
            _leakBadge.alignment = TextAlignmentOptions.MidlineLeft;
            _leakBadge.overflowMode = TextOverflowModes.Ellipsis;
            _leakBadge.gameObject.SetActive(false);

            _status = RuntimeUiFactory.CreateTmpLabel(root, "DockStatus", "",
                (int)SpatialUiKit.Subtitle, new Vector2(-205f, -200f), new Vector2(370f, 32f),
                SpatialUiKit.TextSecondary);
            _status.alignment = TextAlignmentOptions.MidlineLeft;
            _status.overflowMode = TextOverflowModes.Ellipsis;
        }

        /// <summary>底部内置三键条：返回 / 撤销 / 保存，嵌入工作台底框右侧。</summary>
        private void BuildSystemBar(Transform panelRoot)
        {
            _systemBar = new GameObject("DockSystemBar", typeof(RectTransform));
            _systemBar.layer = LayerMask.NameToLayer("UI");
            _systemBar.transform.SetParent(panelRoot, false);
            var rt = (RectTransform)_systemBar.transform;
            rt.anchoredPosition = new Vector2(204f, -192f);
            rt.sizeDelta = new Vector2(376f, SpatialUiKit.MinTouchHeight);
            CreateDockButton(_systemBar.transform, "SysBackBtn", "返回", new Vector2(-126f, 0f),
                new Vector2(116f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, GoBack);
            _undoBtn = CreateDockButton(_systemBar.transform, "SysUndoBtn", "撤销", new Vector2(0f, 0f),
                new Vector2(116f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, UndoFromBar);
            CreateDockButton(_systemBar.transform, "SysSaveBtn", "保存", new Vector2(126f, 0f),
                new Vector2(116f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, SaveProjectFromDock);
        }

        private void EnsureCutawayLeakSubscription()
        {
            var cutaway = ShotField.Studio.DirectorCutaway.Instance;
            if (cutaway == null || cutaway == _cutawayBound) return;
            UnbindCutawayLeak();
            _cutawayBound = cutaway;
            _cutawayBound.ShotCutawayLeakChanged += OnShotCutawayLeakChanged;
            OnShotCutawayLeakChanged(_cutawayBound.HasShotCutawayLeak);
        }

        private void UnbindCutawayLeak()
        {
            if (_cutawayBound == null) return;
            _cutawayBound.ShotCutawayLeakChanged -= OnShotCutawayLeakChanged;
            _cutawayBound = null;
        }

        private void OnShotCutawayLeakChanged(bool leaked)
        {
            if (_leakBadge == null) return;
            _leakBadge.gameObject.SetActive(leaked);
            if (!leaked) return;
            string reason = _cutawayBound != null && !string.IsNullOrEmpty(_cutawayBound.ShotCutawayLeakReason)
                ? _cutawayBound.ShotCutawayLeakReason
                : "镜头覆盖隐藏了边界墙";
            _leakBadge.text = "⚠ 剖视外泄：" + reason;
        }

        internal void SetSystemBarVisible(bool visible)
        {
            if (_systemBar != null) _systemBar.SetActive(visible);
        }

        /// <summary>退一层：先关面板内的二级层，再收起打开的空间卡片，最后才收起面板本身。创作态不动。</summary>
        internal string LatestDockStatus => _status != null ? _status.text : string.Empty;

        internal void GoBack()
        {
            if (DockBackLayer.CloseTopmost()) { SetStatus("已返回上一层"); return; }
            var cards = FindAnyObjectByType<ThreeCardWorkspace>(FindObjectsInactive.Include);
            if (cards != null && cards.IsReviewing) { cards.ExitReview(); return; }
            string[] order = { ThreeCardWorkspace.InspectorId, ThreeCardWorkspace.DrawerId, ThreeCardWorkspace.TimelineId, ThreeCardWorkspace.MonitorId };
            foreach (string id in order)
            {
                if (cards == null || !cards.IsOpen(id)) continue;
                cards.ToggleCard(id);
                SetStatus("已收起「" + cards.GetCard(id)?.Title + "」，创作进度已保留");
                return;
            }
            Close();
        }

        internal void UndoFromBar()
        {
            var bench = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include);
            bool ok = bench != null && bench.library != null && bench.library.Undo();
            if (ok) bench.RefreshUI();
            SetStatus(ok ? "已撤销上一步" : "没有可撤销的操作");
        }

        /// <summary>保存当前项目：剧本与空间设置 + 最新镜头护照。故事页「保存项目」与右下「保存」共用这一条路径。</summary>
        internal void SaveProjectFromDock()
        {
            string script = _scriptField != null ? _scriptField.text : WelcomeHubProjectState.PendingScriptText;
            var library = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library;
            if (string.IsNullOrWhiteSpace(script) && (library == null || library.Count == 0) &&
                string.IsNullOrEmpty(WelcomeHubProjectState.CaseResource) && !WelcomeHubProjectState.HasUnsavedTimelineContent())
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



