using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.SP01
{
    public sealed partial class Sp01World
    {
        void SetupLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.60f, 0.59f, 0.56f);
            RenderSettings.ambientIntensity = 1f;

            var keyGo = new GameObject("Sp01KeyLight");
            keyGo.transform.SetParent(m_Root, false);
            keyGo.transform.rotation = Quaternion.Euler(52f, -34f, 0f);
            var key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.97f, 0.92f);
            key.intensity = 0.95f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.5f;

            var fillGo = new GameObject("Sp01FillLight");
            fillGo.transform.SetParent(m_Root, false);
            fillGo.transform.localPosition = new Vector3(0f, 0.85f, -0.15f);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(0.92f, 0.95f, 1f);
            fill.intensity = 0.9f;
            fill.range = 2.2f;
            fill.shadows = LightShadows.None;
        }
    }
}
