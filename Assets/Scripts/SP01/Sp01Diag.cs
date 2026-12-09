// 设备端取证探针：解释「编辑器正常、打包后洋红或缩小」这类只在 Player 出现的差异。
// 只打印，不改任何状态；不开场景、不改材质。

using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.SP01
{
    static class Sp01Diag
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("Sp01Diag");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Sp01DiagRunner>();
        }
    }

    public sealed class Sp01DiagRunner : MonoBehaviour
    {
        int m_Frames;

        void Start() => Dump("start");

        void Update()
        {
            if (++m_Frames == 150) Dump("f150");
        }

        void Dump(string tag)
        {
            var world = Object.FindFirstObjectByType<Sp01World>();
            var root = world != null ? world.transform : null;
            var stage = root != null ? root.parent : null;
            var cam = Camera.main;
            var rp = GraphicsSettings.currentRenderPipeline;
            var qrp = QualitySettings.renderPipeline;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var std = Shader.Find("Standard");

            Debug.Log($"[SP01DIAG {tag}] rp={(rp == null ? "BuiltIn" : rp.name)}"
                + $" qrp={(qrp == null ? "null" : qrp.name)}"
                + $" urpLit={(lit == null ? "null" : lit.isSupported.ToString())}"
                + $" std={(std == null ? "null" : std.isSupported.ToString())}"
                + $" stageScale={(stage == null ? "no-stage" : stage.lossyScale.ToString("F3"))}"
                + $" rootScale={(root == null ? "no-root" : root.lossyScale.ToString("F3"))}"
                + $" camPos={(cam == null ? "no-cam" : cam.transform.position.ToString("F3"))}"
                + $" fov={(cam == null ? 0f : cam.fieldOfView)}");

            if (root == null) return;

            var renderers = root.GetComponentsInChildren<Renderer>();
            Debug.Log($"[SP01DIAG {tag}] renderers={renderers.Length}");
            foreach (var r in renderers)
            {
                var mat = r.sharedMaterial;
                Debug.Log($"[SP01DIAG {tag}] {r.name} size={r.bounds.size.ToString("F3")}"
                    + $" shader={(mat == null ? "null" : mat.shader.name)}");
            }
        }
    }
}
