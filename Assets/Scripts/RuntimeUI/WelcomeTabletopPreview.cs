using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;

namespace ShotField.RuntimeUI
{
    internal sealed class WelcomeTabletopPreview : MonoBehaviour
    {
        private TabletopDirector _table;
        private RawImage _image;
        private TMP_Text _metadata;
        private ActorTakePlayer _takePlayer;
        private Camera _camera;
        private RenderTexture _frame;
        private float _nextFrame;

        public void Bind(TabletopDirector table, RawImage image, TMP_Text metadata, ActorTakePlayer takePlayer)
        {
            _table = table;
            _image = image;
            _metadata = metadata;
            _takePlayer = takePlayer;
            UpdateMetadata();
        }

        private void LateUpdate()
        {
            if (_table == null || _image == null || Time.unscaledTime < _nextFrame) return;
            _nextFrame = Time.unscaledTime + 0.16f;
            UpdateMetadata();
            if (_camera == null)
            {
                var go = new GameObject("WelcomeTabletopPreviewCamera");
                go.transform.SetParent(transform, false);
                _camera = go.AddComponent<Camera>();
                _camera.enabled = false;
                _camera.nearClipPlane = 0.04f;
                _camera.farClipPlane = 1.4f;
                _camera.allowHDR = false;
                _camera.cullingMask &= ~LayerMask.GetMask("UI");
                _camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = new Color32(35, 38, 43, 255);
                _frame = new RenderTexture(560, 208, 16);
                _camera.targetTexture = _frame;
                _image.texture = _frame;
            }
            Vector3 center = _table.TabletopAnchor.position;
            Vector3 behind = Vector3.ProjectOnPlane(_table.TabletopAnchor.forward, Vector3.up).normalized;
            // 抬高+收近+陡俯角：让盘面充满取景框，避免上半幅是暗背景看起来像黑块。
            Vector3 offset = Quaternion.AngleAxis(35f, Vector3.up) * -behind * 0.55f;
            _camera.transform.position = center + offset + Vector3.up * 0.38f;
            _camera.transform.LookAt(center + Vector3.up * 0.06f);
            _camera.fieldOfView = 31f;
            _camera.Render();
        }

        private void UpdateMetadata()
        {
            if (_metadata == null) return;
            string ratio = _table == null ? "--" :
                _table.currentMode == TabletopDirector.ScaleMode.TabletopMini ? "1:20" : "1:1";
            string take = _takePlayer != null ? _takePlayer.currentTake?.takeId : null;
            string takeLabel = string.IsNullOrWhiteSpace(take) ? "等待排演" : "已有表演";
            string readout = $"当前比例 {ratio}  |  {takeLabel}";
            if (_metadata.text != readout) _metadata.text = readout;
        }

        private void OnDestroy()
        {
            if (_camera != null) _camera.targetTexture = null;
            if (_frame != null)
            {
                // 释放前必须先把 active 让出来：帧纹理正挂在 RenderTexture.active 上时 Release，
                // Unity 会刷「Releasing render texture that is set to be RenderTexture.active!」。
                if (RenderTexture.active == _frame) RenderTexture.active = null;
                _frame.Release();
                Destroy(_frame);
            }
        }
    }
}
