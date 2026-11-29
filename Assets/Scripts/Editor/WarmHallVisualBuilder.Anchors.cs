#if UNITY_EDITOR
using ShotField.RuntimeUI;
using UnityEditor;
using UnityEngine;
using Unity.XR.CoreUtils;
using Object = UnityEngine.Object;

namespace ShotField.EditorTools
{
    /// <summary>
    /// B0-4：把 builder 里"改 anchor / origin / virtualDistance"的副作用从常规菜单剥离。
    /// 只有首次建厅（[WarmHall] 不存在）才由 Build() 调用 SeedAnchorsOnce；
    /// 已有工程需要刻意重置时，走独立菜单 Reset Anchors (DANGEROUS)。
    /// </summary>
    internal static partial class WarmHallVisualBuilder
    {
        private static void SeedAnchorsOnce(Transform anchor)
        {
            anchor.position = new Vector3(0f, 0.90f, 1.20f);
            var origin = Object.FindAnyObjectByType<XROrigin>();
            if (origin != null) origin.transform.position = new Vector3(0f, 0f, -0.90f);
            var mr = Object.FindAnyObjectByType<MrTabletopBootstrap>();
            if (mr != null) { mr.virtualDistance = 2.10f; mr.virtualHeight = 0.90f; }
        }

        [MenuItem("ShotField/Warm Hall/Reset Anchors (DANGEROUS)")]
        public static void ResetAnchors()
        {
            var director = Object.FindAnyObjectByType<TabletopDirector>();
            var anchor = director != null ? director.TabletopAnchor : null;
            if (anchor == null)
            {
                Debug.LogError("[WarmHall] RESET-ANCHORS=FAIL 找不到 TabletopDirector.TabletopAnchor");
                return;
            }
            SeedAnchorsOnce(anchor);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(anchor.gameObject.scene);
            Debug.LogWarning("[WarmHall] RESET-ANCHORS=DONE " +
                             "anchor=(0,0.90,1.20) origin=(0,0,-0.90) virtual=(2.10,0.90)。" +
                             "此操作会覆盖 R1 眼高修复，仅在明确需要时执行；未自动保存场景。");
        }
    }
}
#endif
