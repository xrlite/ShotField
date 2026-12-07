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

        private void BuildMoreSheet(Transform page)
        {
            var sheet = SpatialUiKit.Surface(page, "MoreSheet", Vector2.zero, new Vector2(780f, 232f),
                SpatialUiKit.CornerCard, SpatialUiKit.Card, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);
            sheet.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            RuntimeUiFactory.CreateTmpLabel(sheet.transform, "MoreTitle", "更多拍摄设置", (int)SpatialUiKit.Caption,
                new Vector2(-240f, 94f), new Vector2(280f, 30f), SpatialUiKit.TextSecondary).alignment = TextAlignmentOptions.MidlineLeft;
            float h = SpatialUiKit.MinTouchHeight;
            CreateDockButton(sheet.transform, "Cam1Btn", "1号机位", new Vector2(-294f, 42f), new Vector2(184f, h), SpatialUiKit.Emphasis.Secondary, () => SetStatus(_shooter.SelectCameraSlot(0)));
            CreateDockButton(sheet.transform, "Cam2Btn", "2号机位", new Vector2(-98f, 42f), new Vector2(184f, h), SpatialUiKit.Emphasis.Secondary, () => SetStatus(_shooter.SelectCameraSlot(1)));
            CreateDockButton(sheet.transform, "Cam3Btn", "3号机位", new Vector2(98f, 42f), new Vector2(184f, h), SpatialUiKit.Emphasis.Secondary, () => SetStatus(_shooter.SelectCameraSlot(2)));
            CreateDockButton(sheet.transform, "GridBtn", "监看与三分线", new Vector2(294f, 42f), new Vector2(184f, h), SpatialUiKit.Emphasis.Secondary, ToggleDirectorGrid);
            CreateDockButton(sheet.transform, "StyleBtn", "拍法切换", new Vector2(-294f, -22f), new Vector2(184f, h), SpatialUiKit.Emphasis.Secondary, () => SetStatus(_shooter.CycleShootStyle()));
            CreateDockButton(sheet.transform, "ZoomBtn", "焦距变焦", new Vector2(-98f, -22f), new Vector2(184f, h), SpatialUiKit.Emphasis.Secondary, () => SetStatus(_shooter.CycleFocalLength()));
            CreateDockButton(sheet.transform, "DofBtn", "景深虚焦", new Vector2(98f, -22f), new Vector2(184f, h), SpatialUiKit.Emphasis.Secondary, () => SetStatus(_shooter.ToggleDepthOfField()));
            CreateDockButton(sheet.transform, "SpeechLab", "语音记录", new Vector2(294f, -22f), new Vector2(184f, h), SpatialUiKit.Emphasis.Secondary, ToggleSpeech);
            CreateDockButton(sheet.transform, "ResetSpaceBtn", "复原空间布局", new Vector2(-196f, -84f), new Vector2(376f, h), SpatialUiKit.Emphasis.Ghost,
                () => { FindAnyObjectByType<ThreeCardWorkspace>()?.ResetLayout(); SetStatus("已恢复推荐空间布局"); });
            CreateDockButton(sheet.transform, "CloseMoreBtn", "收起更多", new Vector2(196f, -84f), new Vector2(376f, h), SpatialUiKit.Emphasis.Ghost,
                () => ShowMoreSheet(false));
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
