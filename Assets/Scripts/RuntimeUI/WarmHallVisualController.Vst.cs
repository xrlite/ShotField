using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class WarmHallVisualController
    {
        private void EnsureRimLight()
        {
            if (_rimLight != null) return;
            var go = new GameObject("WarmHall_TabletopRimLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0.4f, 2.35f, 1.35f);
            go.transform.LookAt(transform.position + Vector3.up * 0.85f);
            _rimLight = go.AddComponent<Light>();
            _rimLight.type = LightType.Spot;
            _rimLight.color = new Color(1.0f, 0.88f, 0.72f, 1f);
            _rimLight.intensity = 28f;
            _rimLight.range = 6.5f;
            _rimLight.spotAngle = 68f;
            _rimLight.shadows = LightShadows.None;

            var fillGo = new GameObject("WarmHall_TabletopFillLight");
            fillGo.transform.SetParent(transform, false);
            fillGo.transform.localPosition = new Vector3(-0.9f, 1.35f, 0.25f);
            _tabletopFillLight = fillGo.AddComponent<Light>();
            _tabletopFillLight.type = LightType.Point;
            _tabletopFillLight.color = new Color(0.72f, 0.82f, 1.0f, 1f);
            _tabletopFillLight.intensity = 5f;
            _tabletopFillLight.range = 4f;
            _tabletopFillLight.shadows = LightShadows.None;

            var keyGo = new GameObject("WarmHall_TabletopKeyLight");
            keyGo.transform.SetParent(transform, false);
            _tabletopKeyLight = keyGo.AddComponent<Light>();
            _tabletopKeyLight.type = LightType.Directional;
            _tabletopKeyLight.color = new Color(1.0f, 0.93f, 0.82f, 1f);
            _tabletopKeyLight.intensity = 0.85f;
            _tabletopKeyLight.shadows = LightShadows.None;
            keyGo.transform.rotation = Quaternion.Euler(48f, -28f, 0f);
        }

        internal bool TryGetFixedTableSurface(out Vector3 position)
        {
            position = default;
            if (followTabletopAnchor || directorTable == null) return false;
            var tabletopDeck = directorTable.Find("Table_Inset");
            if (tabletopDeck != null && tabletopDeck.TryGetComponent<Renderer>(out var renderer)
                && renderer.enabled && tabletopDeck.gameObject.activeInHierarchy)
            {
                var bounds = renderer.bounds;
                position = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
                return true;
            }
            if (tabletopDeck != null && tabletopDeck.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
            {
                var b = mf.sharedMesh.bounds;
                var worldCenter = tabletopDeck.TransformPoint(b.center);
                var worldTop = tabletopDeck.TransformPoint(new Vector3(b.center.x, b.max.y, b.center.z));
                position = new Vector3(worldCenter.x, worldTop.y, worldCenter.z);
                return true;
            }
            position = directorTable.position + Vector3.up * 0.89f;
            return true;
        }

        private static void SyncMainCameraBackground(bool vstActive)
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = vstActive
                    ? new Color(0f, 0f, 0f, 0f)
                    : new Color(0.03f, 0.028f, 0.025f, 1f);
            }
            var shotCam = FindAnyObjectByType<Core.ShotLibrary>(FindObjectsInactive.Include)?.ShotCamera;
            CameraShootingConsole.EnsureStudioClearFlags(shotCam);
        }
    }
}
