using UnityEngine;
namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 虚拟摄影机的运镜预设、机位切换和监看构图，头显视角独立。
    /// </summary>
    public sealed partial class CameraShootingConsole : MonoBehaviour
    {
        public enum ShootStyle { Handheld, Rail, AutoFollow }

        private static readonly float[] FocalLengths = { 24f, 35f, 50f, 85f };
        private static readonly string[] StyleNames = { "手持", "轨道", "跟拍" };

        private readonly Vector3[] _slotPos =
        {
            new Vector3(-0.20f, 1.68f, -0.55f),
            new Vector3(1.15f, 1.48f, -0.25f),
            new Vector3(-0.35f, 1.38f, 0.85f)
        };
        private readonly Vector3[] _slotLook =
        {
            new Vector3(-0.10f, 0.95f, 1.80f),
            new Vector3(-0.15f, 1.18f, 1.65f),
            new Vector3(-1.40f, 1.28f, 2.20f)
        };

        public int ActiveSlot { get; private set; }
        public ShootStyle Style { get; private set; } = ShootStyle.Handheld;
        public int FocalIndex { get; private set; } = 1;
        public bool FramingVisible { get; private set; }
        public bool DofEnabled { get; private set; }

        private Transform _followTarget;
        private float _railTimer;
        private DirectorTimeline _timeline;
        private Transform _stageEntrance;

        public string ApplyShotPreset(int preset)
        {
            switch (preset)
            {
                case 0:
                    FocalIndex = 0; Style = ShootStyle.Handheld; SetDof(false);
                    SetStabilizer(CameraStabilizerMode.TripodLocked);
                    return "全景交代 · " + ApplyCameraSlot(0);
                case 1:
                    FocalIndex = 1; Style = ShootStyle.Handheld; SetDof(false);
                    SetStabilizer(CameraStabilizerMode.Steadicam);
                    return "双人对话 · " + ApplyCameraSlot(1);
                case 2:
                    FocalIndex = 3; Style = ShootStyle.Handheld; SetDof(true);
                    SetStabilizer(CameraStabilizerMode.Steadicam);
                    return "紧张特写 · " + ApplyCameraSlot(2);
                default:
                    FocalIndex = 1; Style = ShootStyle.AutoFollow; SetDof(false);
                    SetStabilizer(CameraStabilizerMode.Steadicam);
                    ApplyCameraSlot(1);
                    _followTarget = ResolveFollowTarget();
                    return _followTarget != null ? "已切至「跟拍主角」" : "当前机位未找到前方演员，保留构图";
            }
        }

        public string SelectCameraSlot(int index)
        {
            FocalIndex = index <= 0 ? 0 : index == 1 ? 1 : 3;
            return ApplyCameraSlot(index);
        }

        private string ApplyCameraSlot(int index)
        {
            ActiveSlot = Mathf.Clamp(index, 0, 2);
            var wb = FindAnyObjectByType<SpatialWorkbench>();
            var shotCam = wb?.library != null ? wb.library.ShotCamera : null;
            // P0-7：库未接线时回退到主相机。此前 shotCam==Camera.main 也直接放弃，导致 1/2/3 号机位整条静默失效。
            if (shotCam == null) shotCam = Camera.main;
            if (shotCam == null) return "没有可用的片场摄影机";
            ComputeSlotPose(ActiveSlot, out var position, out var lookAt);
            var rotation = Quaternion.LookRotation(lookAt - position, Vector3.up);
            shotCam.transform.SetPositionAndRotation(position, rotation);
            EnsureStudioClearFlags(shotCam);
            ApplyFov(shotCam);
            FitPresetActors(shotCam, ActiveSlot);
            shotCam.GetComponent<SteadicamDriver>()?.ResetPose();
            SyncMonitorOverlay();
            return AppendBoundsNotice(shotCam, $"已切至 {ActiveSlot + 1} 号机位（{DescribeLens(shotCam)} · {StyleNames[(int)Style]}）");
        }

        public string CycleShootStyle()
        {
            Style = (ShootStyle)(((int)Style + 1) % 3);
            _railTimer = 0f;
            if (Style == ShootStyle.AutoFollow) _followTarget = ResolveFollowTarget();
            SyncMonitorOverlay();
            return $"拍法：{StyleNames[(int)Style]}";
        }

        public string CycleFocalLength()
        {
            FocalIndex = (FocalIndex + 1) % FocalLengths.Length;
            var wb = FindAnyObjectByType<SpatialWorkbench>();
            var shotCam = wb?.library?.ShotCamera;
            if (shotCam != null) ApplyFov(shotCam);
            RequestMonitorRefresh();
            return $"焦距：{FocalLengths[FocalIndex]:0}mm";
        }

        public string ToggleFramingGrid()
        {
            FramingVisible = !FramingVisible;
            SyncMonitorOverlay();
            return FramingVisible ? "已在大屏开启 16:9 三分线构图框" : "已关闭构图框";
        }

        public string ToggleDepthOfField() => SetDof(!DofEnabled);

        private string SetDof(bool enable)
        {
            DofEnabled = enable;
            foreach (var comp in FindObjectsByType<Component>(FindObjectsInactive.Include))
            {
                if (comp == null || comp.GetType().Name != "Volume") continue;
                var prof = comp.GetType().GetProperty("profile")?.GetValue(comp);
                if (prof == null) continue;
                if (!(prof.GetType().GetField("components")?.GetValue(prof) is System.Collections.IList list)) continue;
                foreach (var item in list)
                    if (item != null && item.GetType().Name == "DepthOfField")
                        item.GetType().GetProperty("active")?.SetValue(item, DofEnabled);
            }
            SyncMonitorOverlay();
            return DofEnabled ? "已开启景深虚焦" : "已关闭景深虚焦";
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            if (_timeline == null) _timeline = FindAnyObjectByType<DirectorTimeline>();
            if (_timeline != null && _timeline.isPlaying) return;
            var wb = FindAnyObjectByType<SpatialWorkbench>();
            var cam = wb?.library?.ShotCamera != null ? wb.library.ShotCamera.transform : null;
            if (cam == null) return;

            if (Style == ShootStyle.Rail)
            {
                _railTimer += Time.deltaTime * 0.6f;
                cam.position = StagePoint(_slotPos[ActiveSlot] + Vector3.right * (Mathf.Sin(_railTimer) * 0.45f));
                cam.LookAt(StagePoint(_slotLook[ActiveSlot]));
            }
            else if (Style == ShootStyle.AutoFollow && _followTarget != null)
            {
                cam.LookAt(_followTarget.position + Vector3.up * 1.25f);
            }
        }

        private void ApplyFov(Camera cam)
        {
            float focal = FocalLengths[FocalIndex];
            cam.fieldOfView = 2f * Mathf.Atan(24f / (2f * focal)) * Mathf.Rad2Deg;
        }

        private static void SetStabilizer(CameraStabilizerMode mode)
        {
            var camera = FindAnyObjectByType<SpatialWorkbench>()?.library?.ShotCamera;
            if (camera == null || camera == Camera.main) return;
            var driver = camera.GetComponent<SteadicamDriver>() ?? camera.gameObject.AddComponent<SteadicamDriver>();
            driver.targetCamera = camera;
            driver.applyToCamera = true;
            driver.SetMode(mode);
        }

        private static void RequestMonitorRefresh()
        {
            var mon = FindAnyObjectByType<SpatialMonitor>(FindObjectsInactive.Include);
            mon?.RequestRender();
        }

        private void SyncMonitorOverlay()
        {
            string dof = DofEnabled ? " · 虚焦开" : "";
            var liveCamera = FindAnyObjectByType<SpatialWorkbench>()?.library?.ShotCamera;
            string badge = $"机位 {ActiveSlot + 1} · {DescribeLens(liveCamera)} · {StyleNames[(int)Style]}{dof}";
            var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
            var view = workspace?.GetCard(ThreeCardWorkspace.MonitorId)?.GetComponent<MonitorCardView>();
            view?.SetFramingOverlay(FramingVisible, badge);
            RequestMonitorRefresh();
        }

        private static string AppendBoundsNotice(Camera cam, string msg)
        {
            if (cam == null) return msg;
            Vector3 p = cam.transform.position;
            float limit = ShotField.Core.StageSemanticRegistry.GetCameraBoundaryRadius();
            bool outOfBounds = Mathf.Abs(p.x) > limit || Mathf.Abs(p.z - 1.2f) > limit || p.y < 0.25f || p.y > 4.5f;
            return outOfBounds ? msg + "（提示：接近片场边界，注意防穿帮）" : msg;
        }
    }
}
