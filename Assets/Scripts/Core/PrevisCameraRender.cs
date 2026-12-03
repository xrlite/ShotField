using UnityEngine;

namespace ShotField.Core
{
    public static class PrevisCameraRender
    {
        public static void RenderScene(Camera camera)
        {
            // 离屏相机不应拍到 UI 与调试辅助线；统一走抓帧护栏，异常时也会恢复。
            using (CaptureVisibilityGuard.Begin(camera))
            {
                camera.Render();
            }
        }
    }
}
