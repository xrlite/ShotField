using UnityEngine;
using UnityEngine.XR;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// Editor 预览相机的常驻守卫：禁用贴地 XR 相机，并按沙盘/片场自动构图。
    /// 真机或 XR 设备已激活时不执行；autoFrame=false 供证据相机临时接管。
    /// </summary>
    public sealed class EditorCameraFallbackDriver : MonoBehaviour
    {
        public bool autoFrame = true;
        private Camera _camera;
        private TabletopDirector _tabletop;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _tabletop = FindAnyObjectByType<TabletopDirector>();
        }

        private void LateUpdate()
        {
            if (!Application.isEditor || XRSettings.isDeviceActive || _camera == null) return;
            var xr = Resources.FindObjectsOfTypeAll<Camera>();
            foreach (var camera in xr)
                if (camera != null && camera.name == "XR_Headset" && camera.gameObject.scene.IsValid())
                    camera.enabled = false;
            if (!autoFrame) return;
            if (WelcomeHubOverlay.IsOpen)
            {
                FrameWelcome();
                return;
            }
            if (_tabletop == null) _tabletop = FindAnyObjectByType<TabletopDirector>();

            bool mini = _tabletop != null &&
                        _tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            var entrance = !mini && _tabletop != null ? _tabletop.ImmersiveSpawn : null;
            if (entrance != null)
            {
                _camera.transform.SetPositionAndRotation(entrance.position + Vector3.up * 1.65f, entrance.rotation);
                _camera.fieldOfView = 62f;
                return;
            }

            if (mini && _tabletop != null && _tabletop.TabletopAnchor != null)
            {
                // 「桌边俯身」：距沙盘 0.95 m、俯角 45°、FOV 40。
                // 原站位 (0.20,1.85,-1.65) 距桌面 1.6 m + FOV 66，8.5 cm 的小人只有 ~65 px；
                // 缩到 0.95 m 并收 FOV 后 8.5 cm ≈ 121 px（验收要 ≥120）。
                var a = _tabletop.TabletopAnchor.position;
                const float dist = 0.95f;
                // 俯角 42°：竖直 8.5 cm 在屏幕上只剩 0.085×cos(42°)=6.3 cm，
                // 要凑到 120 px 必须同时收 FOV（45°/FOV40 实测只有 95 px）。
                const float pitchDeg = 42f;
                float pitch = pitchDeg * Mathf.Deg2Rad;
                _camera.transform.position = a + new Vector3(0f, Mathf.Sin(pitch) * dist, -Mathf.Cos(pitch) * dist);
                _camera.transform.LookAt(a + Vector3.up * 0.01f);
                _camera.fieldOfView = _tabletop.CaseStage != null ? 40f : 30f;
                return;
            }
            _camera.transform.position = new Vector3(0.00f, 1.55f, 0.20f);
            _camera.transform.LookAt(new Vector3(-0.20f, 0.75f, 2.20f));
            _camera.fieldOfView = 62f;
        }

        private void FrameWelcome()
        {
            if (_tabletop == null) _tabletop = FindAnyObjectByType<TabletopDirector>();
            if (_tabletop == null) return;
            var anchor = _tabletop.TabletopAnchor;
            if (anchor == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(anchor.forward, Vector3.up).normalized;
            Vector3 eye = anchor.position - forward * 1.32f + Vector3.up * 0.66f;
            _camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(forward));
            _camera.fieldOfView = 55f;
        }
    }
}
