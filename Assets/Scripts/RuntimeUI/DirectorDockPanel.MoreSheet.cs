using TMPro;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 实拍页二级层「更多」：拍法切换 / 焦距 / 景深 / 语音 / 复原空间布局。
    /// 主屏只留常用动作；「返回」键先关这一层再退页面（经 DockBackLayer 登记）。
    /// </summary>
    public sealed partial class DirectorDockPanel
    {
        private GameObject _moreSheet;
        private TMP_Text _moreLabel;
        private static readonly Color SheetText = new Color(0.95f, 0.94f, 0.91f, 1f);

        private void BuildMoreSheet(Transform page)
        {
            var sheet = RuntimeUiFactory.CreatePanel(page, "MoreSheet", BgColor, new Vector2(0f, 14f), new Vector2(692f, 196f));
            SpatialGlass.Apply(sheet.GetComponent<UnityEngine.UI.Image>(), BgColor, 28f);
            RuntimeUiFactory.CreateTmpLabel(sheet.transform, "MoreTitle", "更多拍摄设置", 20,
                new Vector2(0f, 70f), new Vector2(600f, 32f), SheetText).alignment = TextAlignmentOptions.Center;
            CreateDockButton(sheet.transform, "StyleBtn", "拍法切换", new Vector2(-260f, 16f), new Vector2(122f, 44f), onClick: () => SetStatus(_shooter.CycleShootStyle()));
            CreateDockButton(sheet.transform, "ZoomBtn", "焦距变焦", new Vector2(-130f, 16f), new Vector2(122f, 44f), onClick: () => SetStatus(_shooter.CycleFocalLength()));
            CreateDockButton(sheet.transform, "DofBtn", "景深虚焦", new Vector2(0f, 16f), new Vector2(122f, 44f), onClick: () => SetStatus(_shooter.ToggleDepthOfField()));
            CreateDockButton(sheet.transform, "SpeechLab", "语音记录", new Vector2(130f, 16f), new Vector2(122f, 44f), onClick: ToggleSpeech);
            CreateDockButton(sheet.transform, "ResetSpaceBtn", "复原空间布局", new Vector2(260f, 16f), new Vector2(122f, 44f),
                onClick: () => { FindAnyObjectByType<ThreeCardWorkspace>()?.ResetLayout(); SetStatus("已恢复推荐空间布局"); });
            _moreSheet = sheet;
            sheet.SetActive(false);
            DockBackLayer.Register(() => _moreSheet != null && _moreSheet.activeSelf && _moreSheet.activeInHierarchy,
                () => ShowMoreSheet(false));
        }

        private void ToggleMoreSheet() => ShowMoreSheet(_moreSheet == null || !_moreSheet.activeSelf);

        private void ShowMoreSheet(bool open)
        {
            if (_moreSheet == null) return;
            if (open && !_moreSheet.activeSelf) SetStatus("低频设置已收进这里，按「返回」可收起");
            _moreSheet.SetActive(open);
            if (_moreLabel != null) _moreLabel.text = open ? "收起更多" : "更多";
        }
    }
}
