using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>显式挂载的示例面板，展示空间 UI 的尺寸和视觉规范。</summary>
    [DisallowMultipleComponent]
    public sealed class UI_TemplatePanel : MonoBehaviour
    {
        public const float EyeDistanceMeters = 1.35f;
        public const float RightYawDegrees = 18f;
        public static readonly Vector2 PanelSize = new Vector2(760f, 410f);

        [SerializeField] private Camera viewingCamera;

        private void Start()
        {
            if (viewingCamera == null) viewingCamera = Camera.main;
            if (viewingCamera == null)
            {
                Debug.LogWarning("[UI_TemplatePanel] 缺少预览相机。");
                return;
            }

            var canvas = ShotFieldUI.CreateWorldCanvas(transform, viewingCamera, PanelSize);
            Place(canvas, viewingCamera.transform);
            var panel = ShotFieldUI.CreatePanel(canvas, PanelSize);
            ShotFieldUI.CreateTitle(panel, "镜头确认", new Vector2(0f, 100f), new Vector2(560f, 48f));
            ShotFieldUI.CreateBody(panel, "将当前机位作为下一镜。", new Vector2(0f, 38f), new Vector2(560f, 36f));

            const float primaryWidth = 164f;
            const float textWidth = 112f;
            const float gap = 2f * ShotFieldUI.MinimumGapPixels;
            ShotFieldUI.CreateButton(panel, ShotFieldUI.ButtonKind.Primary, "保存镜头",
                new Vector2(-(textWidth + gap) * 0.5f, -67f), primaryWidth);
            ShotFieldUI.CreateButton(panel, ShotFieldUI.ButtonKind.Text, "稍后",
                new Vector2((primaryWidth + gap) * 0.5f, -67f), textWidth);
        }

        private static void Place(Transform canvas, Transform head)
        {
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            var direction = Quaternion.AngleAxis(RightYawDegrees, Vector3.up) * forward.normalized;
            canvas.SetPositionAndRotation(head.position + direction * EyeDistanceMeters,
                Quaternion.LookRotation(direction, Vector3.up));
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("ShotField/UI/Preview Template Panel", true)]
        private static bool CanPreview() => Application.isPlaying;

        [UnityEditor.MenuItem("ShotField/UI/Preview Template Panel")]
        private static void Preview()
        {
            if (FindAnyObjectByType<UI_TemplatePanel>() != null) return;
            new GameObject(nameof(UI_TemplatePanel)).AddComponent<UI_TemplatePanel>();
        }
#endif
    }
}
