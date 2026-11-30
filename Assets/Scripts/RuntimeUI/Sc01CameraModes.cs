using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ShotField.RuntimeUI
{
    public sealed class Sc01CameraModes : MonoBehaviour
    {
        [SerializeField] private Camera filmCamera;
        [SerializeField] private Transform handle;
        [SerializeField] private RectTransform panel;
        private XRGrabInteractable grab;
        public int Preset { get; private set; } = -1;

        private void Awake()
        {
            grab = handle.GetComponent<XRGrabInteractable>();
            CreateModeButton("自由机位", -231, SelectFree);
            CreateModeButton("全景", -77, () => SelectPreset(0));
            CreateModeButton("中景", 77, () => SelectPreset(1));
            CreateModeButton("特写", 231, () => SelectPreset(2));
            SelectFree();
        }

        private void LateUpdate()
        {
            if (Preset == -1 && grab && grab.isSelected)
                filmCamera.transform.SetPositionAndRotation(handle.position, handle.rotation);
        }

        public void SelectFree()
        {
            Preset = -1;
            handle.SetPositionAndRotation(filmCamera.transform.position, filmCamera.transform.rotation);
            handle.gameObject.SetActive(true);
        }

        public void SelectPreset(int index)
        {
            Vector3 position, target;
            float fov;
            switch (index)
            {
                case 0: position = new Vector3(-2.10f, 1.60f, 1.14f); target = new Vector3(.53f, 1.03f, 2.38f); fov = 57; break;
                case 1: position = new Vector3(-.48f, 1.4f, 1.36f); target = new Vector3(.95f, .59f, 2.25f); fov = 48; break;
                case 2: position = new Vector3(-.43f, 1.51f, 2.05f); target = new Vector3(1.18f, 1.45f, 3.05f); fov = 43; break;
                default: throw new System.ArgumentOutOfRangeException(nameof(index));
            }
            Preset = index;
            handle.gameObject.SetActive(false);
            filmCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            filmCamera.fieldOfView = fov;
        }

        private void CreateModeButton(string label, float x, UnityEngine.Events.UnityAction action)
        {
            // 2026-11-29 · WorkBuddy：原实现用 UGUI Text + LegacyRuntime.ttf，只能写英文，
            // 于是四个按钮被硬编码成 Free/Entry/Letter/Reaction——其中 Letter 就是《桌上的信》
            // 那封信的机位，把示范案例写进了通用 UI。改走 RuntimeUiFactory 的 TMP 通道
            // （ShotFieldSansSC SDF 带 CJK 字形），中文化并去掉案例专属命名。
            var go = RuntimeUiFactory.CreatePanel(panel, "Mode_" + label,
                new Color(.12f, .13f, .14f), new Vector2(x, -40f), new Vector2(145, 56));
            go.layer = panel.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0f);
            go.AddComponent<Button>().onClick.AddListener(action);
            var text = RuntimeUiFactory.CreateTmpLabel(go.transform, "Caption", label, 22,
                Vector2.zero, new Vector2(145, 56), Color.white, FontStyle.Bold);
            text.raycastTarget = false;
        }
    }
}
