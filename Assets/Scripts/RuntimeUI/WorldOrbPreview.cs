using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// World Orb 内部低面单 Draw Call 微缩核心网格与紧凑 SpatialUiKit 悬浮标签。
    /// </summary>
    public sealed partial class WorldOrbPreview : MonoBehaviour
    {
        private Transform _core;
        private GameObject _labelGo;
        private TMP_Text _labelText;
        private float _spinDegPerSec = 14f;
        private bool _labelVisible;

        public static WorldOrbPreview Attach(SceneOrb orb)
        {
            if (orb == null) return null;
            var preview = orb.GetComponent<WorldOrbPreview>();
            if (preview == null) preview = orb.gameObject.AddComponent<WorldOrbPreview>();
            preview.EnsureVisual(orb);
            return preview;
        }

        public void EnsureVisual(SceneOrb orb)
        {
            if (orb == null) return;
            _core = FindOrCreateCore(orb.transform, orb.name + "_Core");
            var mf = _core.GetComponent<MeshFilter>();
            if (mf == null) mf = _core.gameObject.AddComponent<MeshFilter>();
            var mr = _core.GetComponent<MeshRenderer>();
            if (mr == null) mr = _core.gameObject.AddComponent<MeshRenderer>();
            if (mf.sharedMesh == null || mf.sharedMesh.name == "Cube")
                mf.sharedMesh = BuildCoreMesh(orb.orbId);
            mr.sharedMaterial = GetSharedCoreMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _core.localPosition = new Vector3(0f, -0.06f, 0f);
            _core.localScale = Vector3.one * 0.62f;
            var col = _core.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            }
            if (Application.isPlaying) EnsureLabel(orb);
        }

        public void SetLabelVisible(bool visible, string text = null)
        {
            _labelVisible = visible;
            if (_labelText != null && !string.IsNullOrEmpty(text)) _labelText.text = text;
            if (_labelGo != null && _labelGo.activeSelf != visible) _labelGo.SetActive(visible);
        }

        public void SetSpinSpeed(float degPerSec) => _spinDegPerSec = degPerSec;

        private void LateUpdate()
        {
            if (_core != null)
                _core.Rotate(Vector3.up, _spinDegPerSec * Time.deltaTime, Space.Self);
            if (_labelVisible && _labelGo != null && _labelGo.activeSelf && Camera.main != null)
            {
                var away = _labelGo.transform.position - Camera.main.transform.position;
                if (away.sqrMagnitude > 1e-4f)
                    _labelGo.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
            }
        }

        private static Transform FindOrCreateCore(Transform parent, string defaultName)
        {
            var exact = parent.Find(defaultName);
            if (exact != null) return exact;
            for (int i = 0; i < parent.childCount; i++)
                if (parent.GetChild(i).name.EndsWith("_Core")) return parent.GetChild(i);
            var go = new GameObject(defaultName);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private void EnsureLabel(SceneOrb orb)
        {
            if (_labelGo != null) return;
            _labelGo = new GameObject("WorldOrbLabel", typeof(RectTransform), typeof(Canvas));
            _labelGo.layer = LayerMask.NameToLayer("UI");
            _labelGo.transform.SetParent(orb.transform, false);
            var rt = (RectTransform)_labelGo.transform;
            float parentScale = Mathf.Max(0.02f, Mathf.Abs(orb.transform.localScale.x));
            rt.localScale = Vector3.one * (0.00078f / parentScale);
            rt.localPosition = new Vector3(0f, 0.88f, 0f);
            rt.sizeDelta = new Vector2(184f, 52f);
            var canvas = _labelGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 3250;
            canvas.worldCamera = Camera.main;
            var bg = SpatialUiKit.Surface(rt, "LabelBg", Vector2.zero, rt.sizeDelta,
                SpatialUiKit.CornerControl, SpatialUiKit.Window, border: true, shadow: false);
            bg.GetComponent<Image>().raycastTarget = false;
            string caption = string.IsNullOrEmpty(orb.label) ? orb.orbId : orb.label;
            _labelText = RuntimeUiFactory.CreateTmpLabel(bg.transform, "Text", caption,
                (int)SpatialUiKit.Body, Vector2.zero, new Vector2(168f, 44f), SpatialUiKit.TextPrimary);
            _labelText.raycastTarget = false;
            _labelGo.SetActive(false);
        }
    }
}
