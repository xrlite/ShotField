using System;
using System.Collections.Generic;
using System.IO;
using ShotField.Core.Community;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>头显内创作资产社区面板：列出官方案例包并支持一键下载加载。</summary>
    public sealed class VrCommunityPanel : MonoBehaviour
    {
        public Transform headAnchor;
        public bool Visible { get; private set; }
        public Transform PanelRoot => _root != null ? _root.transform : null;

        private LocalCommunityAssetRepository _repo;
        private readonly List<CommunityAssetManifest> _items = new List<CommunityAssetManifest>();
        private GameObject _root;
        private TMP_Text _status;
        private readonly TMP_Text[] _slotLabels = new TMP_Text[3];

        private void Awake()
        {
            if (_repo == null) _repo = new LocalCommunityAssetRepository();
            Build();
        }

        public void Toggle() => SetVisible(!Visible);

        public void SetVisible(bool visible)
        {
            if (_root == null) Build();
            if (headAnchor == null && Camera.main != null) headAnchor = Camera.main.transform;
            Visible = visible;
            if (_root != null) _root.SetActive(visible);
            if (visible) { Place(); RefreshCatalogAsync(); }
        }

        private void Build()
        {
            _root = new GameObject("VrCommunityPanel", typeof(RectTransform), typeof(Canvas),
                typeof(TrackedDeviceGraphicRaycaster), typeof(Image));
            _root.layer = LayerMask.NameToLayer("UI");
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            var rt = (RectTransform)_root.transform;
            rt.sizeDelta = new Vector2(520f, 440f); rt.localScale = Vector3.one * 0.001f;
            SpatialUiKit.ApplyGlassSurface(_root.GetComponent<Image>(), SpatialUiKit.Window,
                SpatialUiKit.CornerWindow, SpatialUiKit.TokenRole.Window);

            var title = RuntimeUiFactory.CreateTmpLabel(rt, "Title", "社区案例库", (int)SpatialUiKit.Title,
                new Vector2(0f, 176f), new Vector2(464f, 44f), SpatialUiKit.TextPrimary, FontStyle.Bold);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            _status = RuntimeUiFactory.CreateTmpLabel(rt, "Status", "点击下方案例一键加载",
                (int)SpatialUiKit.Caption, new Vector2(0f, 134f), new Vector2(464f, 34f), SpatialUiKit.TextSecondary);
            _status.alignment = TextAlignmentOptions.MidlineLeft;

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var btn = SpatialUiKit.Button(rt, "Pkg_" + i, "加载中...",
                    new Vector2(0f, 68f - i * 68f), new Vector2(464f, SpatialUiKit.MinTouchHeight),
                    SpatialUiKit.Emphasis.Secondary, () => LoadItemAsync(idx));
                _slotLabels[i] = btn.GetComponentInChildren<TMP_Text>();
                if (_slotLabels[i] != null) _slotLabels[i].fontSize = SpatialUiKit.Subtitle;
            }

            SpatialUiKit.Button(rt, "Refresh", "刷新", new Vector2(-112f, -158f),
                new Vector2(180f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, RefreshCatalogAsync);
            SpatialUiKit.Button(rt, "Close", "关闭", new Vector2(112f, -158f),
                new Vector2(180f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, () => SetVisible(false));
            _root.SetActive(false);
        }

        private async void RefreshCatalogAsync()
        {
            try
            {
                var list = await _repo.ListAsync(null);
                _items.Clear();
                if (list != null) _items.AddRange(list);
                for (int i = 0; i < _slotLabels.Length; i++)
                {
                    if (_slotLabels[i] == null) continue;
                    _slotLabels[i].text = i < _items.Count ? $"一键加载：{_items[i].title}" : "（空槽位）";
                }
                if (_status != null) _status.text = $"已扫描 {_items.Count} 套社区案例包";
            }
            catch (Exception ex) { if (_status != null) _status.text = "扫描失败: " + ex.Message; }
        }

        private async void LoadItemAsync(int index)
        {
            if (index < 0 || index >= _items.Count) return;
            var item = _items[index];
            try
            {
                string destDir = Path.Combine(Application.persistentDataPath, "CommunityLoaded");
                string localPath = await _repo.DownloadPackageAsync(item.id, destDir);
                if (_status != null) _status.text = $"已加载 {item.title} -> {Path.GetFileName(localPath)}";
            }
            catch (Exception ex) { if (_status != null) _status.text = "加载失败: " + ex.Message; }
        }

        private void Place()
        {
            if (headAnchor == null) return;
            _root.transform.position = headAnchor.position + headAnchor.forward * 0.85f - headAnchor.up * 0.05f;
            Vector3 away = _root.transform.position - headAnchor.position;
            _root.transform.rotation = Quaternion.LookRotation(away.normalized, headAnchor.up);
        }

        private void LateUpdate() { if (Visible) Place(); }
        private void OnDestroy()
        {
            if (_root != null) { if (Application.isPlaying) Destroy(_root); else DestroyImmediate(_root); }
        }
    }
}
