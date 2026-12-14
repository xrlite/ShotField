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
            if (!Debug.isDebugBuild) return;
            var go = new GameObject("Sp01Diag");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Sp01DiagRunner>();
        }
    }

    public sealed partial class Sp01DiagRunner : MonoBehaviour
    {
        int m_Frames;

        void Start() => Dump("start");

        void Update()
        {
            if (++m_Frames == 150) Dump("f150");
            else if (m_Frames == 300) DumpUi("f300");
            else if (m_Frames == 600) DumpUi("f600");
        }

        void Dump(string tag)
        {
            var world = Object.FindAnyObjectByType<Sp01World>();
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

            if (cam != null)
                Debug.Log($"[SP01DIAG {tag}] main mask=0x{cam.cullingMask:X8} clear={cam.clearFlags}"
                    + $" bg={cam.backgroundColor} enabled={cam.enabled} active={cam.gameObject.activeInHierarchy}"
                    + $" target={(cam.targetTexture == null ? "screen" : cam.targetTexture.name)}"
                    + $" near={cam.nearClipPlane:F3} far={cam.farClipPlane:F1} hdr={cam.allowHDR} msaa={cam.allowMSAA}");
            var cameras = Object.FindObjectsByType<UnityEngine.Camera>(FindObjectsInactive.Include);
            foreach (var c in cameras)
                Debug.Log($"[SP01DIAG {tag}] camera={c.name} mask=0x{c.cullingMask:X8} clear={c.clearFlags}"
                    + $" enabled={c.enabled} active={c.gameObject.activeInHierarchy} depth={c.depth}"
                    + $" target={(c.targetTexture == null ? "screen" : c.targetTexture.name)} pos={c.transform.position:F3}");

            if (stage != null)
                foreach (var light in stage.GetComponentsInChildren<Light>(true))
                    Debug.Log($"[SP01DIAG {tag}] light={light.name} type={light.type} enabled={light.enabled}"
                        + $" active={light.gameObject.activeInHierarchy} intensity={light.intensity:F3} range={light.range:F3}");

            if (root == null) return;

            // 死白取证：店面（Stage/Set_FiveMao）到底是「被打爆」还是「材质本来就是白的」。
            // 只读：颜色、贴图有无、自发光关键字，加上环境光口径。
            var set = stage != null ? stage.Find("Set_FiveMao") : null;
            if (set != null)
            {
                Debug.Log($"[SP01DIAG {tag}] env ambient={RenderSettings.ambientLight} intensity={RenderSettings.ambientIntensity}"
                    + $" mode={RenderSettings.ambientMode} fog={RenderSettings.fog}");
                int shown = 0;
                foreach (var r in set.GetComponentsInChildren<Renderer>())
                {
                    if (r == null || !r.enabled) continue;
                    var m = r.sharedMaterial;
                    string col = "?";
                    bool tex = false, emissive = false;
                    if (m != null)
                    {
                        if (m.HasProperty("_BaseColor")) col = m.GetColor("_BaseColor").ToString("F2");
                        else if (m.HasProperty("_Color")) col = m.GetColor("_Color").ToString("F2");
                        if (m.HasProperty("_BaseMap")) tex = m.GetTexture("_BaseMap") != null;
                        else if (m.HasProperty("_MainTex")) tex = m.GetTexture("_MainTex") != null;
                        emissive = m.IsKeywordEnabled("_EMISSION");
                    }
                    Debug.Log($"[SP01DIAG {tag}] set {r.name} shader={(m == null ? "null" : m.shader.name)}"
                        + $" color={col} tex={tex} emissive={emissive}");
                    if (++shown >= 8) break;
                }
            }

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
