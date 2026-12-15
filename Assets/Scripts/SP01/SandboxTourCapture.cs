// SP01 体验链取证用：Play Mode 里按固定时间轴跑一遍「沙盘 → 1:1 片场 → 回沙盘」，
// 逐帧把相机渲进 1280x720 的 RT 再存 PNG，供 Editor 侧编码成 MP4。
//
// 只在 PlayerPrefs["SP01TourCapture"]=="1" 且当前场景是 SP01_MVP 时自启，平时不影响正常播放。
// 时间轴用 Time.captureFramerate=30 固定成虚拟 30fps，慢机器上也不会掉帧、不会出现时间抖动。

using System.Collections;
using System.IO;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed class SandboxTourCapture : MonoBehaviour
    {
        public ScaleRig rig;
        public string framesDir = "Logs/tour/frames";
        public int width = 1280;
        public int height = 720;

        [Tooltip("沙盘停留 / 1:1 停留 / 回沙盘停留（秒）")]
        public float holdSandbox = 1.6f;
        public float holdOneToOne = 2.4f;
        public float holdBack = 1.4f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (PlayerPrefs.GetInt("SP01TourCapture", 0) != 1) return;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (!scene.name.StartsWith("SP01")) return;
            var go = new GameObject("SandboxTourCapture");
            go.AddComponent<SandboxTourCapture>().Capture();
        }

        public void Capture()
        {
            var r = rig != null ? rig : FindAnyObjectByType<ScaleRig>(FindObjectsInactive.Include);
            if (r == null) { Debug.LogError("[TourCapture] 没找到 ScaleRig"); return; }
            rig = r;
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            // 老主线整套 Bootstrap（[StudioEnvironment] / 欢迎浮层 / PalmMenu / ScaleToggleCapsule …）
            // 在 SP01 里同样会自举，会直接盖住沙盘。录制前先让它们跑完，再统一关掉。
            yield return null;
            SuppressLegacyBootstraps();

            var cam = rig.targetCamera != null ? rig.targetCamera : Camera.main;
            if (cam == null) { Debug.LogError("[TourCapture] 没相机"); yield break; }

            var dir = Path.Combine(Directory.GetCurrentDirectory(), framesDir);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            int savedCapture = Time.captureFramerate;
            Time.captureFramerate = 30;

            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            var prevTarget = cam.targetTexture;
            float step = 1f / 30f;

            // 录制期间由本脚本独占时间轴，关掉 ScaleRig 自己的 Update，避免两边同时改相机。
            rig.enabled = false;
            rig.ApplyBlend(0f);
            yield return null;

            float blendSpan = Mathf.Max(0.1f, rig.blendDuration);
            float t = 0f;
            float total = holdSandbox + blendSpan + holdOneToOne + blendSpan + holdBack;
            int idx = 0;

            while (t < total)
            {
                float k;
                if (t < holdSandbox) k = 0f;
                else if (t < holdSandbox + blendSpan) k = Smooth((t - holdSandbox) / blendSpan);
                else if (t < holdSandbox + blendSpan + holdOneToOne) k = 1f;
                else if (t < holdSandbox + blendSpan * 2f + holdOneToOne)
                    k = 1f - Smooth((t - holdSandbox - blendSpan - holdOneToOne) / blendSpan);
                else k = 0f;

                rig.ApplyBlend(k);

                try
                {
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    tex.Apply();
                }
                finally
                {
                    // 读回中途抛异常时不能让 rt 继续挂在 RenderTexture.active 上：
                    // 收尾的 Destroy(rt) 会刷「Releasing render texture that is set to be RenderTexture.active!」。
                    if (RenderTexture.active == rt) RenderTexture.active = null;
                    cam.targetTexture = prevTarget;
                }

                File.WriteAllBytes(Path.Combine(dir, "f_" + idx.ToString("0000") + ".png"), tex.EncodeToPNG());
                idx++;
                t += step;
                yield return null;
            }

            rig.ApplyBlend(0f);
            rig.enabled = true;

            File.WriteAllText(Path.Combine(dir, "done.txt"), idx.ToString());
            Debug.Log("[TourCapture] 抓帧完成 frames=" + idx + " dir=" + dir);

            Time.captureFramerate = savedCapture;
            Destroy(rt);
            Destroy(tex);
            PlayerPrefs.SetInt("SP01TourCapture", 0);
            PlayerPrefs.Save();
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        static readonly string[] k_LegacyRoots =
        {
            "[StudioEnvironment]", "[PalmMenu]", "[PalmMenuAutoBinder]", "[WorldOrbBridge]",
            "[DirectorCutaway]", "[DirectorStageBootstrap]", "[ActorContextBubble]",
            "WelcomeHubOverlay", "ScaleToggleCapsule", "ExternalScriptReceiver"
        };

        static void SuppressLegacyBootstraps()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            foreach (var go in scene.GetRootGameObjects())
            {
                for (int i = 0; i < k_LegacyRoots.Length; i++)
                {
                    if (go.name == k_LegacyRoots[i]) { go.SetActive(false); break; }
                }
            }

            // SpatialCamera / SpatialFlowProbe 会在运行时重拟合机位，跟双尺度的相机插值打架，
            // 取证时先停掉（真机接入阶段再把两者合成一条相机链路）。
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                var tn = mb.GetType().Name;
                if (tn == "SpatialCamera" || tn == "SpatialFlowProbe") mb.enabled = false;
            }
        }
    }
}
