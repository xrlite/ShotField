// Sp01AiBridge 的外部资产材质闸门（partial）：Tripo / 外部 GLB 导入后必须过这一关。
//
// 为什么必须有：GLTF 导出链只认白名单材质（URP/Unlit，或带 _MainTex 的 Standard）。
// 不在白名单的 shader 在 SpatialAdapter 导出时会被判成空材质，设备端直接变黑。
// 所以导入后统一把材质换成 URP/Unlit，并把贴图与颜色搬过去；贴图优先 _BaseMap，兼容 _MainTex。
//
// 只读判断不修改：AuditAiMaterials 只报账；NormalizeAiMaterials 才改。

using System.Collections.Generic;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01AiBridge
    {
        [Header("材质闸门")]
        [Tooltip("色彩空间不同带来的亮度差；导入后过一遍闸门，避免真机变黑")]
        public bool normalizeOnImport = true;

        /// <summary>白名单判定：URP/Unlit 无条件通过；URP/Lit 与 Standard 必须带非空贴图。</summary>
        public static bool IsSpatialMaterial(Material m, out string reason)
        {
            if (m == null) { reason = "空材质"; return false; }
            string shader = m.shader != null ? m.shader.name : "";
            if (shader.Contains("Universal Render Pipeline/Unlit")) { reason = "URP/Unlit"; return true; }
            if (shader.Contains("Universal Render Pipeline/Lit"))
            {
                bool hasMap = PickTexture(m) != null;
                reason = hasMap ? "URP/Lit+贴图" : "URP/Lit 无贴图";
                return hasMap;
            }
            if (shader == "Standard" || shader.StartsWith("Standard "))
            {
                bool hasMain = m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null;
                reason = hasMain ? "Standard+_MainTex" : "Standard 无 _MainTex";
                return hasMain;
            }
            reason = "shader=" + (string.IsNullOrEmpty(shader) ? "?" : shader);
            return false;
        }

        /// <summary>把整棵树的材质换成 URP/Unlit，贴图与颜色原样搬过去；返回改动数。</summary>
        public int NormalizeAiMaterials(GameObject root)
        {
            if (root == null) return 0;
            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            if (unlit == null)
            {
                Cite("[SP01AI] 材质闸门｜找不到 URP/Unlit，跳过规范化");
                return 0;
            }

            int changed = 0;
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var mats = renderers[i].sharedMaterials;
                int touched = 0;
                for (int j = 0; j < mats.Length; j++)
                {
                    if (IsSpatialMaterial(mats[j], out _)) continue;
                    mats[j] = ConvertToUnlit(mats[j], unlit);
                    touched++;
                }
                if (touched > 0)
                {
                    renderers[i].sharedMaterials = mats;
                    changed += touched;
                }
            }
            Cite("[SP01AI] 材质闸门｜" + root.name + " 渲染器=" + renderers.Length + " 规范化=" + changed);
            return changed;
        }

        /// <summary>只读对账：报多少个渲染器、多少份材质不合规、分别是什么 shader。</summary>
        public void AuditAiMaterials(GameObject root = null)
        {
            var target = root != null ? root : gameObject;
            var renderers = target.GetComponentsInChildren<Renderer>(true);
            int total = 0, bad = 0;
            var shaders = new List<string>();
            for (int i = 0; i < renderers.Length; i++)
            {
                var mats = renderers[i].sharedMaterials;
                for (int j = 0; j < mats.Length; j++)
                {
                    total++;
                    if (IsSpatialMaterial(mats[j], out string why)) continue;
                    bad++;
                    if (shaders.Count < 6 && !shaders.Contains(why)) shaders.Add(why);
                }
            }
            Cite("[SP01AI] 材质对账｜" + target.name + " 渲染器=" + renderers.Length
                 + " 材质=" + total + " 不合规=" + bad
                 + (bad > 0 ? "（" + string.Join(" / ", shaders) + "）" : ""));
        }

        /// <summary>外部 GLB 导入入口：先过材质闸门再报账，不留下会变黑的资产。</summary>
        public void AdoptGeneratedGlb(string glbPath, float height = 1.2f)
        {
            LastReport.Clear();
            BindOwners();
            if (string.IsNullOrEmpty(glbPath) || !System.IO.File.Exists(glbPath))
            {
                Cite("[SP01AI] GLB 导入｜文件不存在：" + (glbPath ?? "null"));
                return;
            }

            Cite("[SP01AI] GLB 导入开始｜" + glbPath + " bytes=" + new System.IO.FileInfo(glbPath).Length);
            var anchor = transform.position + transform.forward * 0.30f;

            // 缺贴图 GLB 在 GltfUtility 异步解析里会挂死（无成功也无失败回调，实测 30s+ 无响应）。
            // 所以贴图闸门提到导入之前：先读 GLB 头判定 textures/images，缺就直接拦下并落占位件。
            if (!GlbHasTexture(glbPath))
            {
                Cite("[SP01AI] 材质闸门拦截｜GLB 无 textures/images：" + System.IO.Path.GetFileName(glbPath));
                var blocked = BuildPlaceholder(glbPath, anchor, height);
                if (normalizeOnImport) NormalizeAiMaterials(blocked);
                AuditAiMaterials(blocked);
                Cite("[SP01AI] 已降级为占位件｜" + blocked.name + " 位置=" + anchor.ToString("F2"));
                return;
            }

            RuntimeGltfImporter.ImportAsync(glbPath, transform, anchor,
                model =>
                {
                    try
                    {
                        if (normalizeOnImport) NormalizeAiMaterials(model);
                        AuditAiMaterials(model);
                        Cite("[SP01AI] GLB 导入完成｜" + model.name + " 位置=" + anchor.ToString("F2"));
                    }
                    catch (System.Exception ex)
                    {
                        Cite("[SP01AI] GLB 导入后处理失败：" + ex.GetType().Name + " " + ex.Message);
                    }
                },
                ex =>
                {
                    // 导入层直接崩（缺贴图 GLB 走 GltfUtility 会 NRE）时不留空洞：落一枚占位件，
                    // 明确标注“缺贴图/导入失败”，让导演仍能摆位走流程，材质闸门照常对账。
                    Cite("[SP01AI] GLB 导入失败：" + ex.GetType().Name + " " + ex.Message);
                    var ph = BuildPlaceholder(glbPath, anchor, height);
                    if (normalizeOnImport) NormalizeAiMaterials(ph);
                    AuditAiMaterials(ph);
                    Cite("[SP01AI] 已降级为占位件｜" + ph.name + " 位置=" + anchor.ToString("F2"));
                },
                height, "sp01_ai");
        }

        /// <summary>导入失败兜底：灰色方块占位，命名与文案都写清“缺贴图”，不进业务资产区。</summary>
        GameObject BuildPlaceholder(string glbPath, Vector3 anchor, float height)
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(glbPath ?? "ai");
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "AI缺失贴图占位_" + name;
            go.transform.SetParent(transform, false);
            go.transform.position = anchor;
            float h = Mathf.Max(0.2f, height);
            go.transform.localScale = new Vector3(h * 0.45f, h, h * 0.45f);
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            if (unlit != null)
            {
                var mat = new Material(unlit) { name = "ai_missing_texture_warn" };
                var c = new Color(0.62f, 0.30f, 0.28f, 1f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
                go.GetComponent<Renderer>().sharedMaterial = mat;
            }
            return go;
        }

        /// <summary>读 GLB 头判贴图：JSON chunk 里出现 textures / images 才算带贴图，读不出就放行交给导入层。</summary>
        static bool GlbHasTexture(string path)
        {
            try
            {
                using (var fs = System.IO.File.OpenRead(path))
                {
                    var head = new byte[12];
                    if (fs.Read(head, 0, 12) != 12) return true;
                    if (head[0] != (byte)'g' || head[1] != (byte)'l' || head[2] != (byte)'T') return true;
                    var lenBuf = new byte[4];
                    if (fs.Read(lenBuf, 0, 4) != 4) return true;
                    int jsonLen = System.BitConverter.ToInt32(lenBuf, 0);
                    if (jsonLen <= 0 || jsonLen > 8 * 1024 * 1024) return true;
                    var json = new byte[jsonLen];
                    int read = 0;
                    while (read < jsonLen)
                    {
                        int n = fs.Read(json, read, jsonLen - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    var text = System.Text.Encoding.UTF8.GetString(json, 0, read);
                    return text.Contains("\"textures\"") || text.Contains("\"images\"");
                }
            }
            catch { return true; }
        }

        static Material ConvertToUnlit(Material source, Shader unlit)
        {
            var mat = new Material(unlit) { name = (source != null ? source.name : "ai") + "_spatial" };
            var tex = PickTexture(source);
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                mat.mainTexture = tex;
            }
            var color = PickColor(source);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            return mat;
        }

        static Texture PickTexture(Material m)
        {
            if (m == null) return null;
            if (m.HasProperty("_BaseMap"))
            {
                var t = m.GetTexture("_BaseMap");
                if (t != null) return t;
            }
            if (m.HasProperty("_MainTex")) return m.GetTexture("_MainTex");
            return null;
        }

        static Color PickColor(Material m)
        {
            if (m == null) return Color.white;
            if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
            if (m.HasProperty("_Color")) return m.GetColor("_Color");
            return Color.white;
        }
    }
}
