using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 把一张空间卡整棵子树里的 UI 图元切到「始终在最前」的材质。
    /// 依据：visionOS 里窗口永远绘制在场景之上，不会被道具/墙体穿模切开；本项目此前用的是
    /// 普通 UI/Default（ZTest LEqual），于是暖厅拱环、桌面道具直接压在卡片上，表现为「上下遮挡」。
    /// 只替换默认材质，已经是 ShotField/SpatialGlass 等自定义材质的图元保持原样。
    /// </summary>
    public static partial class SpatialUiKit
    {
        static Material _onTopImage;
        static Material _onTopText;
        static Material _onTopTmp;
        static bool _shaderMissingLogged;

        public static void ForceOnTop(GameObject root)
        {
            if (root == null) return;
            EnsureMaterials();
            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
            {
                if (g == null) continue;
                string current = g.material != null && g.material.shader != null
                    ? g.material.shader.name : string.Empty;

                // 注意：TMP / Legacy Text 未显式赋材质时，Graphic.material 的 getter 会回落到
                // UI/Default（不是 TextMeshPro/*），所以这里的判定必须把 UI/Default 也算作「未定制」。
                if (g is TMP_Text)
                {
                    if (_onTopTmp != null && IsDefaultLike(current)) g.material = _onTopTmp;
                }
                else if (g is Text)
                {
                    if (_onTopText != null && (IsDefaultLike(current) || current == "GUI/Text Shader"))
                        g.material = _onTopText;
                }
                else
                {
                    if (_onTopImage != null && IsDefaultLike(current)) g.material = _onTopImage;
                }
            }
        }

        static bool IsDefaultLike(string shaderName) =>
            shaderName.Length == 0 || shaderName == "UI/Default" || shaderName == "Sprites/Default";

        static void EnsureMaterials()
        {
            if (_onTopImage == null) _onTopImage = Make("ShotField/UiAlwaysOnTop");
            if (_onTopText == null) _onTopText = Make("ShotField/UIAtlasText");
            if (_onTopTmp == null) _onTopTmp = Make("TextMeshPro/Distance Field Overlay");
        }

        static Material Make(string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                if (!_shaderMissingLogged)
                {
                    _shaderMissingLogged = true;
                    Debug.LogWarning($"[SpatialUiKit] 未找到 shader {shaderName}，相关图元保持默认材质。");
                }
                return null;
            }
            return new Material(shader) { hideFlags = HideFlags.DontSave, name = shaderName };
        }
    }
}
