// 设备端 TMP 文字兼容：SpatialAdapter 后端要求字体材质为 unlit，
// 否则报 "Expected unlit material" 并在设备端丢字（v57–v61diag 日志持续刷屏）。
// 把 TMP_Text 的 fontSharedMaterial 换成项目自定义 unlit shader "ShotField/UIAtlasText"，
// 同时拷贝字体图集 _MainTex，既满足 unlit 又不丢字形。仅设备端生效，Editor 保持 SDF。
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace ShotField.SP01
{
    public static class Sp01TmpCompat
    {
        static readonly Dictionary<Texture, Material> _cache = new Dictionary<Texture, Material>();
        static Shader _unlit;
        static bool _installed;
        static bool _shaderMissingLogged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoInstall()
        {
            if (!Application.isMobilePlatform || _installed) return;
            _installed = true;
            var go = new GameObject("[Sp01TmpCompat]");
            go.hideFlags = HideFlags.HideInHierarchy;
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
        }

        /// <summary>把单个 TMP_Text 切到 unlit 图集材质（幂等）。动态新建的标签可直接调。</summary>
        public static void Fix(TMP_Text t)
        {
            if (!Application.isMobilePlatform || t == null) return;
            EnsureShader();
            if (_unlit == null) return;
            var mat = t.fontSharedMaterial;
            if (mat == null || mat.shader == _unlit) return;
            var tex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
            if (tex == null) return; // 无图集不换，避免丢字
            if (!_cache.TryGetValue(tex, out var replacement) || replacement == null)
            {
                replacement = new Material(_unlit) { name = "UIAtlasText_" + tex.name };
                replacement.SetTexture("_MainTex", tex);
                if (mat.HasProperty("_FaceColor"))
                    replacement.SetColor("_FaceColor", mat.GetColor("_FaceColor"));
                _cache[tex] = replacement;
            }
            t.fontSharedMaterial = replacement;
        }

        static void EnsureShader()
        {
            if (_unlit == null)
            {
                _unlit = Shader.Find("ShotField/UIAtlasText");
                if (_unlit == null && !_shaderMissingLogged)
                {
                    _shaderMissingLogged = true;
                    Debug.LogWarning("[Sp01TmpCompat] 未找到 ShotField/UIAtlasText，TMP 保持原材质。");
                }
            }
        }

        sealed class Runner : MonoBehaviour
        {
            void Start() => StartCoroutine(Scan());

            IEnumerator Scan()
            {
                // 启动后 10 秒内反复扫描，覆盖延迟生成的面板与标签。
                for (int i = 0; i < 20; i++)
                {
                    var all = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include);
                    for (int j = 0; j < all.Length; j++) Fix(all[j]);
                    yield return new WaitForSeconds(0.5f);
                }
                Destroy(gameObject);
            }
        }
    }
}
