using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace ShotField.EditorTools
{
    internal static class ShotFieldUiFontBaker
    {
        private const string AssetPath = "Assets/Resources/Fonts/ShotFieldSansSC SDF.asset";
        private const string SourcePath = "Assets/Fonts/ShotFieldSansSC-Regular.otf";

        [MenuItem("ShotField/验证/烘焙界面中文 SDF")]
        private static void Bake()
        {
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath);
            if (asset == null) throw new System.InvalidOperationException("找不到界面字体资产");
            var common = CommonChinese();
            var characters = new HashSet<uint>(common);
            for (uint code = 32; code <= 126; code++) characters.Add(code);
            foreach (char ch in "，。；：？！、—–…《》「」『』（）【】〔〕￥×·←↑→↓□■○●→✓✗≥≤")
                characters.Add(ch);
            foreach (string path in Directory.EnumerateFiles("Assets/Scripts/RuntimeUI", "*.cs", SearchOption.AllDirectories))
                foreach (char ch in File.ReadAllText(path))
                    if (ch >= '\u3400' && ch <= '\u9FFF') characters.Add(ch);

            var ordered = new List<uint>(characters);
            ordered.Sort();
            asset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            asset.isMultiAtlasTexturesEnabled = true;
            asset.TryAddCharacters(ordered.ToArray(), out uint[] missing);
            var missingCommon = new HashSet<uint>(missing ?? System.Array.Empty<uint>());
            missingCommon.IntersectWith(common);
            int covered = common.Count - missingCommon.Count;
            if (covered < 3500)
                throw new System.InvalidOperationException($"常用汉字覆盖不足：{covered}/{common.Count}");

            var atlases = asset.atlasTextures;
            for (int i = 0; i < asset.atlasTextureCount; i++)
            {
                var atlas = atlases[i];
                if (!AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, asset);
                EditorUtility.SetDirty(atlas);
            }
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            // Retain the bundled font solely for the separate fallback used by arbitrary user scripts.
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
            serialized.FindProperty("m_SourceFontFile").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Font>(SourcePath);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            Debug.Log($"[RC2-FONT] mode={asset.atlasPopulationMode} common={covered}/{common.Count} " +
                $"total={asset.characterTable.Count} atlases={asset.atlasTextureCount} missing={(missing?.Length ?? 0)}");
        }

        private static HashSet<uint> CommonChinese()
        {
            var encoding = Encoding.GetEncoding(936);
            var common = new HashSet<uint>();
            var bytes = new byte[2];
            for (int region = 0xB0; region <= 0xD7; region++)
            {
                bytes[0] = (byte)region;
                int end = region == 0xD7 ? 0xF9 : 0xFE;
                for (int point = 0xA1; point <= end; point++)
                {
                    bytes[1] = (byte)point;
                    char ch = encoding.GetString(bytes)[0];
                    if (ch >= '\u3400' && ch <= '\u9FFF') common.Add(ch);
                }
            }
            return common;
        }
    }
}
