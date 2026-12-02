using UnityEngine;

namespace ShotField.Core
{
    public static class PrevisCameraRender
    {
        public static void RenderScene(Camera camera)
        {
            // An offscreen camera should see the set even when a release UI canvas sits in its frustum.
            var canvases = Object.FindObjectsByType<Canvas>();
            for (int i = 0; i < canvases.Length; i++)
            {
                var canvas = canvases[i];
                if (!canvas.enabled || canvas.renderMode != RenderMode.WorldSpace) canvases[i] = null;
                else canvas.enabled = false;
            }
            try { camera.Render(); }
            finally
            {
                foreach (var canvas in canvases)
                    if (canvas != null) canvas.enabled = true;
            }
        }
    }
}
