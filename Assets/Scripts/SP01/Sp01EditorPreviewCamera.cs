using UnityEngine;
using UnityEngine.XR;

namespace ShotField.SP01
{
    /// <summary>
    /// Editor 无头显预览兜底：当 SpatialAdapter 在无设备 Play Mode 下清零 MainCamera 位姿时，
    /// 保留编辑态设定的机位与朝向，确保 Game View 可直接预览片场。真机/XR 激活时不介入。
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class Sp01EditorPreviewCamera : MonoBehaviour
    {
        private Vector3 _initPos;
        private Quaternion _initRot;
        private bool _captured;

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
            _initPos = transform.position;
            _initRot = transform.rotation;
            _captured = _initPos.sqrMagnitude > 0.01f;
        }

        private void LateUpdate()
        {
            if (!_captured || !Application.isEditor || XRSettings.isDeviceActive) return;
            transform.SetPositionAndRotation(_initPos, _initRot);
        }
    }
}
