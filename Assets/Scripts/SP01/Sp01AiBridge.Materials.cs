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
                ex => Cite("[SP01AI] GLB 导入失败：" + ex.GetType().Name + " " + ex.Message),
                height, "sp01_ai");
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
