#if UNITY_EDITOR
using Siccity.GLTFUtility;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.EditorTools
{
    /// <summary>
    /// Bind glTF shader overrides during Unity's normal asset import.
    /// </summary>
    internal sealed class GltfUrpImportFix : AssetPostprocessor
    {
        private const string OpaqueShader = "Universal Render Pipeline/Lit";
        private const string TransparentShader = "Universal Render Pipeline/Lit";

        private void OnPreprocessAsset()
        {
            if (!assetImporter.assetPath.EndsWith(".gltf", System.StringComparison.OrdinalIgnoreCase)) return;
            if (!(assetImporter is GLTFImporter importer)) return;

            if (ResolveLitShader() == null) return;

            var settings = importer.importSettings ?? new ImportSettings();
            bool changed = false;
            changed |= SetShader(settings.shaderOverrides, "metallic", OpaqueShader);
            changed |= SetShader(settings.shaderOverrides, "metallicBlend", TransparentShader);
            changed |= SetShader(settings.shaderOverrides, "specular", OpaqueShader);
            changed |= SetShader(settings.shaderOverrides, "specularBlend", TransparentShader);

            if (!changed) return; // 已经绑好，绝不回写 —— 否则无限重导

            settings.shaderOverrides.CacheDefaultShaders();
            importer.importSettings = settings;
        }

        private static Shader ResolveLitShader()
        {
            return Shader.Find(OpaqueShader)
                ?? GraphicsSettings.defaultRenderPipeline?.defaultShader
                ?? Shader.Find("Standard");
        }

        /// <returns>true = 该字段确实被改动了</returns>
        private static bool SetShader(ShaderSettings settings, string field, string shaderName)
        {
            var shader = Shader.Find(shaderName) ?? ResolveLitShader();
            if (shader == null) return false;

            var info = typeof(ShaderSettings).GetField(field,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (info == null)
            {
                Debug.LogWarning($"[GltfUrpImportFix] ShaderSettings 无字段：{field}");
                return false;
            }

            if (ReferenceEquals(info.GetValue(settings) as Shader, shader)) return false;

            info.SetValue(settings, shader);
            return true;
        }
    }
}
#endif
