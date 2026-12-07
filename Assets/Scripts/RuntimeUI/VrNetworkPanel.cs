using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>头显内联机 modal；从掌心菜单呼出，不占三块主工作区卡片。</summary>
    public sealed class VrNetworkPanel : MonoBehaviour
    {
        public NetworkSessionController controller;
        public Transform headAnchor;
        public bool Visible { get; private set; }
        public Transform PanelRoot => _root != null ? _root.transform : null;

        private GameObject _root;
        private Canvas _canvas;
        private TMP_InputField _addressInput;
        private TMP_Text _status;
        private bool _bound;

        private void Awake() => Build();

        public void Bind(NetworkSessionController value)
        {
            if (_bound && controller != null) controller.Changed -= Refresh;
            controller = value; _bound = controller != null;
            if (_bound) controller.Changed += Refresh;
            Refresh();
        }

        public void Toggle() => SetVisible(!Visible);

        public void SetVisible(bool visible)
        {
            if (_root == null) Build();
            ResolveDependencies();
            Visible = visible;
            if (_root != null) _root.SetActive(visible);
            if (visible) { Place(); Refresh(); }
        }

        private void Build()
        {
            _root = new GameObject("VrNetworkPanel", typeof(RectTransform), typeof(Canvas),
                typeof(TrackedDeviceGraphicRaycaster), typeof(Image));
            _root.layer = LayerMask.NameToLayer("UI");
            _root.transform.SetParent(null, false);
            _canvas = _root.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.worldCamera = Camera.main;
            var rt = (RectTransform)_root.transform;
            rt.sizeDelta = new Vector2(540f, 448f); rt.localScale = Vector3.one * 0.001f;
            SpatialUiKit.ApplyGlassSurface(_root.GetComponent<Image>(), SpatialUiKit.Window,
                SpatialUiKit.CornerWindow, SpatialUiKit.TokenRole.Window);

            var title = RuntimeUiFactory.CreateTmpLabel(rt, "Title", "一起创作", (int)SpatialUiKit.Title,
                new Vector2(0f, 180f), new Vector2(484f, 44f), SpatialUiKit.TextPrimary, FontStyle.Bold);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            _status = RuntimeUiFactory.CreateTmpLabel(rt, "Status", "未连接", (int)SpatialUiKit.Caption,
                new Vector2(0f, 136f), new Vector2(484f, 36f), SpatialUiKit.TextSecondary);
            _status.alignment = TextAlignmentOptions.MidlineLeft;

            _addressInput = SpatialUiKit.InputCard(rt, "Address", "主机地址", "127.0.0.1（同一局域网）",
                new Vector2(0f, 76f), new Vector2(484f, SpatialUiKit.MinTouchHeight), 64);
            _addressInput.text = "127.0.0.1";

            float h = SpatialUiKit.MinTouchHeight;
            SpatialUiKit.Button(rt, "Host", "开局", new Vector2(-164f, 2f),
                new Vector2(150f, h), SpatialUiKit.Emphasis.Primary, () => controller?.StartHost());
            SpatialUiKit.Button(rt, "Join", "加入", new Vector2(0f, 2f),
                new Vector2(150f, h), SpatialUiKit.Emphasis.Secondary, () => controller?.Join(_addressInput.text));
            SpatialUiKit.Button(rt, "Disconnect", "断开", new Vector2(164f, 2f),
                new Vector2(150f, h), SpatialUiKit.Emphasis.Secondary, () => controller?.Disconnect());
            SpatialUiKit.Button(rt, "ScanLan", "局域网发现", new Vector2(-128f, -68f),
                new Vector2(180f, h), SpatialUiKit.Emphasis.Secondary, ScanAndFillRoom);
            SpatialUiKit.Button(rt, "QuickJoin", "一键加入", new Vector2(44f, -68f),
                new Vector2(140f, h), SpatialUiKit.Emphasis.Secondary, ScanAndJoinRoom);
            SpatialUiKit.Button(rt, "Close", "关闭", new Vector2(184f, -68f),
                new Vector2(116f, h), SpatialUiKit.Emphasis.Ghost, () => SetVisible(false));

            RuntimeUiFactory.CreateTmpLabel(rt, "Boundary", "等待另一位导演加入", (int)SpatialUiKit.Caption,
                new Vector2(0f, -156f), new Vector2(484f, 32f), SpatialUiKit.TextSecondary);
            _root.SetActive(false);
        }

        private void ScanAndFillRoom()
        {
            var rooms = controller?.ScanLanRooms();
            if (rooms == null || rooms.Count == 0) { if (_status != null) _status.text = "未发现局域网房间"; return; }
            _addressInput.text = rooms[0].hostIp;
            if (_status != null) _status.text = $"发现房间 {rooms[0].roomCode}: {rooms[0].hostIp}";
        }

        private void ScanAndJoinRoom()
        {
            ScanAndFillRoom();
            if (_addressInput != null && !string.IsNullOrEmpty(_addressInput.text))
                controller?.Join(_addressInput.text);
        }

        private void ResolveDependencies()
        {
            if (controller == null) controller = FindAnyObjectByType<NetworkSessionController>();
            if (!_bound && controller != null) Bind(controller);
            if (headAnchor == null && Camera.main != null) headAnchor = Camera.main.transform;
        }

        private void Place()
        {
            if (headAnchor == null) return;
            _root.transform.position = headAnchor.position + headAnchor.forward * 0.8f - headAnchor.up * 0.05f;
            Vector3 away = _root.transform.position - headAnchor.position;
            _root.transform.rotation = Quaternion.LookRotation(away.normalized, headAnchor.up);
        }

        private void Refresh()
        {
            if (_status != null) _status.text = controller != null ? controller.Status : "未绑定联机会话";
        }

        private void LateUpdate()
        {
            if (!Visible) return;
            ResolveDependencies();
            Place();
        }

        private void OnDestroy()
        {
            if (_bound && controller != null) controller.Changed -= Refresh;
            if (_root != null)
            {
                if (Application.isPlaying) Destroy(_root); else DestroyImmediate(_root);
            }
        }
    }
}
