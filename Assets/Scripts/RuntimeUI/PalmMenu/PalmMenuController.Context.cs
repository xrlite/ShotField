using TMPro;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>掌心菜单上下文按钮构建与三态（常规/录制/审片）去噪布局。</summary>
    public sealed partial class PalmMenuController
    {
        private static readonly Vector2 ContextButtonSize =
            new Vector2(PalmMenuUiFactory.ButtonWidth, PalmMenuUiFactory.ButtonHeight);

        private void BuildCommands()
        {
            CreateCommand(0, "WristBackBtn", "返回", OnBack);
            CreateCommand(1, "WristUndoBtn", "撤销", OnUndoOrFinish);
            CreateCommand(2, "WristSaveBtn", "保存", OnSaveOrCancel);
            CreateCommand(3, "WristWorkspaceBtn", "工作台", OpenWorkspace);

        }

        private void CreateCommand(int index, string id, string label, System.Action action)
        {
            var button = SpatialUiKit.Button(buttonRoot, id, label, SlotForNormal(index),
                ContextButtonSize, SpatialUiKit.Emphasis.Secondary, () =>
                {
                    _haptics.PulseSelect();
                    action();
                    if (_state.IsOpen && index < 3 && statusLabel != null)
                        statusLabel.text = _dock != null ? _dock.LatestDockStatus : "工作台暂不可用";
                });
            var text = button.GetComponentInChildren<TMP_Text>();
            if (text != null) text.fontSize = SpatialUiKit.Subtitle;
            _buttons[index] = button;
            if (index < _labels.Length) _labels[index] = text;
        }

        private void RefreshCommandAvailability()
        {
            bool recording = _performance != null && _performance.IsRecording;
            bool reviewing = _workspaces != null && _workspaces.IsReviewing;
            int commandMode = recording ? 1 : reviewing ? 2 : 0;
            if (_commandMode == commandMode) return;
            _commandMode = commandMode;

            _buttons[1].gameObject.SetActive(!reviewing);
            _buttons[2].gameObject.SetActive(!reviewing);
            _buttons[3].gameObject.SetActive(!recording && !reviewing);


            _labels[0].text = recording ? "收起" : reviewing ? "退出审片" : "返回";
            _labels[1].text = recording ? "结束回放" : "撤销";
            _labels[2].text = recording ? "取消录制" : "保存";
            ApplyModeLayout(commandMode);
        }

        private void ApplyModeLayout(int commandMode)
        {
            if (commandMode == 2)
            {
                SetButtonSlot(0, Vector2.zero);
                return;
            }
            if (commandMode == 1)
            {
                SetButtonSlot(0, new Vector2(0f, 68f));
                SetButtonSlot(1, Vector2.zero);
                SetButtonSlot(2, new Vector2(0f, -68f));
                return;
            }
            for (int i = 0; i < _buttons.Length; i++)
                SetButtonSlot(i, SlotForNormal(i));
        }

        private void SetButtonSlot(int index, Vector2 slot)
        {
            if (_buttons[index] != null)
                ((RectTransform)_buttons[index].transform).anchoredPosition = slot;
        }

        private static Vector2 SlotForNormal(int index) => index < 4
            ? new Vector2(index % 2 == 0 ? -74f : 74f, index < 2 ? 68f : 0f)
            : new Vector2(0f, -68f);

        private void OnBack()
        {
            if (_performance != null && _performance.IsRecording) Close();
            else if (_workspaces != null && _workspaces.IsReviewing) { _workspaces.ExitReview(); Close(); }
            else _dock?.GoBack();
        }

        private void OnUndoOrFinish()
        {
            if (_performance != null && _performance.IsRecording) { _performance.FinishRecording(true); Close(); }
            else _dock?.UndoFromBar();
        }

        private void OnSaveOrCancel()
        {
            if (_performance != null && _performance.IsRecording) { _performance.FinishRecording(false); Close(); }
            else _dock?.SaveProjectFromDock();
        }

        private void OpenWorkspace()
        {
            if (_workspaces == null) return;
            if (_workspaces.OpenPresentation(ThreeCardWorkspace.Presentation.Overview)) Close();
        }

    }
}
