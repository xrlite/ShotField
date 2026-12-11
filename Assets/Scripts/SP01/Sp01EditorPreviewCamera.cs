using UnityEngine;
using UnityEngine.XR;

namespace ShotField.SP01
{
    /// <summary>
    /// Editor 无头显预览兜底：仅当 SpatialAdapter 在无设备 Play Mode 下把 MainCamera 清零到原点时，
    /// 恢复最近一次有效机位；允许 ScaleRig / Sp01OnSite 在编辑态自由切换视角，不再每帧覆写。
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class Sp01EditorPreviewCamera : MonoBehaviour
    {
        private Vector3 _lastValidPos;
        private Quaternion _lastValidRot;
        private bool _hasValid;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Attach()
        {
            if (!Application.isEditor || XRSettings.isDeviceActive) return;
            var cam = UnityEngine.Camera.main;
            if (cam == null || cam.GetComponent<Sp01EditorPreviewCamera>() != null) return;
            cam.gameObject.AddComponent<Sp01EditorPreviewCamera>();
        }

        private void Awake()
        {
            if (transform.position.sqrMagnitude > 0.01f)
            {
                _lastValidPos = transform.position;
                _lastValidRot = transform.rotation;
                _hasValid = true;
            }
        }

        private void LateUpdate()
        {
            if (!Application.isEditor || XRSettings.isDeviceActive) return;
            // 若 SpatialAdapter 未接设备把相机重置回原点，才回补上一次有效机位；正常移动则记录新机位。
            if (transform.position.sqrMagnitude < 0.0001f)
            {
                if (_hasValid) transform.SetPositionAndRotation(_lastValidPos, _lastValidRot);
            }
            else
            {
                _lastValidPos = transform.position;
                _lastValidRot = transform.rotation;
                _hasValid = true;
            }
        }
    }
}
