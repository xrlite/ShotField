using ShotField.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class AssetDrawerCardView
    {
        private StagePlacedProp _replacementTarget;
        private GameObject _replacementCancel;

        private void BuildAssetsLibrarySection(float w)
        {
            RuntimeUiFactory.CreateTmpLabel(_assetsPanel.transform, "LibraryHint",
                $"道具库 {PropLibrary.Count} 件，点选即可摆放",
                (int)SpatialUiKit.Caption, new Vector2(0f, 96f), new Vector2(w - 28f, 28f), SpatialUiKit.TextSecondary);
            var scrollGo = SpatialUiKit.Surface(_assetsPanel.transform, "AssetsScroll", new Vector2(0f, 6f),
                new Vector2(w - 24f, 136f), SpatialUiKit.CornerControl, SpatialUiKit.Control, border: false, shadow: false);
            scrollGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.08f);
            scrollGo.AddComponent<RectMask2D>();
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.vertical = true; scroll.scrollSensitivity = 24f;
            scroll.viewport = (RectTransform)scrollGo.transform;

            var content = new GameObject("PropGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            content.layer = LayerMask.NameToLayer("UI");
            content.transform.SetParent(scrollGo.transform, false);
            var rt = (RectTransform)content.transform;
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = Vector2.zero;
            var grid = content.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2((w - 56f) / 3f, SpatialUiKit.MinTouchHeight);
            grid.spacing = new Vector2(8f, 8f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = rt;

            foreach (var entry in PropLibrary.All)
                DrawerButton(content.transform, "Prop_" + entry.id, entry.displayName, Vector2.zero,
                    grid.cellSize, () => SpawnExisting(entry.id));
            _assetsStatus = Label(_assetsPanel.transform, "Status", LastNote, -94f, w - 28f, 40f);
        }

        private static Button DrawerButton(Transform parent, string name, string label, Vector2 pos, Vector2 size,
            UnityEngine.Events.UnityAction onClick, SpatialUiKit.Emphasis emphasis = SpatialUiKit.Emphasis.Secondary)
        {
            var btn = SpatialUiKit.Button(parent, name, label, pos, size, emphasis, onClick);
            var txt = btn.GetComponentInChildren<TMP_Text>();
            if (txt != null) txt.fontSize = SpatialUiKit.Caption;
            return btn;
        }

        private static GameObject ModePanel(Transform root, string name, float width) =>
            SpatialUiKit.Surface(root, name, new Vector2(0f, 26f), new Vector2(width, 250f),
                SpatialUiKit.CornerCard, SpatialUiKit.Card, border: true, shadow: false,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);

        private static TMP_Text Label(Transform parent, string name, string text, float y, float width, float height = 28f) =>
            RuntimeUiFactory.CreateTmpLabel(parent, name, text, (int)SpatialUiKit.Caption,
                new Vector2(0f, y), new Vector2(width, height), SpatialUiKit.TextSecondary);

        private void BuildPropReplacementControls()
        {
            _replacementCancel = DrawerButton(_assetsPanel.transform, "CancelPropReplace", "取消替换",
                new Vector2(226f, -92f), new Vector2(150f, SpatialUiKit.MinTouchHeight), CancelPropReplacement).gameObject;
            _replacementCancel.SetActive(false);
            DockBackLayer.Register(() => _replacementTarget != null && isActiveAndEnabled, CancelPropReplacement);
        }

        internal bool BeginPropReplacement(StagePlacedProp target)
        {
            if (_browser == null || target == null || !SelectSource("assets")) return false;
            _replacementTarget = target;
            LastNote = "选一种新道具替换当前道具";
            _replacementCancel.SetActive(true);
            Refresh();
            return true;
        }

        private void CancelPropReplacement()
        {
            if (_replacementTarget == null) return;
            var previous = _replacementTarget;
            _replacementTarget = null;
            _replacementCancel.SetActive(false);
            LastNote = "已取消替换";
            ActorContextBubble.FocusProp(previous.gameObject);
            Refresh();
        }

        private void OnDisable() => CancelPropReplacement();

        private bool HandleReplacement(string propId)
        {
            if (_replacementTarget == null) return false;
            if (_browser.TryReplaceProp(_replacementTarget, propId, out var placed, out string message))
            {
                _replacementTarget = null;
                _replacementCancel.SetActive(false);
                ActorContextBubble.FocusProp(placed);
            }
            LastError = "";
            LastReconciliation = null;
            LastNote = message;
            Refresh();
            return true;
        }
    }
}
