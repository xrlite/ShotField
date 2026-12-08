// Build-time guard: UnityGLTF's CanvasRendererExporter dereferences RawImage.m_Texture.name
// and throws UnassignedReferenceException when a RawImage has no texture assigned.
// SC01_Main.unity currently holds 5 such RawImages. That scene is frozen (read-only),
// so instead of editing it we assign Unity's built-in white texture for the duration of
// the build and restore the original (null) state afterwards.
//
// Result is visually identical: a RawImage with a null texture already renders white.

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.EditorTools
{
    public sealed class RawImageTextureGuard : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        struct Patch
        {
            public RawImage Target;
            public Texture Previous;
        }

        static readonly List<Patch> s_Patches = new List<Patch>();

        public int callbackOrder => -10000;

        public void OnPreprocessBuild(BuildReport report)
        {
            Apply();
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            Restore();
        }

        /// <summary>Assigns the built-in white texture to every RawImage that has none.</summary>
        public static int Apply()
        {
            Restore();
            int count = 0;
            foreach (var rawImage in Resources.FindObjectsOfTypeAll<RawImage>())
            {
                if (rawImage == null || EditorUtility.IsPersistent(rawImage)) continue;
                if (!rawImage.gameObject.scene.IsValid()) continue;
                if (rawImage.texture != null) continue;
                s_Patches.Add(new Patch { Target = rawImage, Previous = null });
                rawImage.texture = Texture2D.whiteTexture;
                count++;
            }
            if (count > 0)
            {
                Debug.Log("[RawImageTextureGuard] patched " + count + " RawImage(s) with the built-in white texture for export.");
            }
            return count;
        }

        /// <summary>Puts every patched RawImage back to its original (unassigned) state.</summary>
        public static void Restore()
        {
            if (s_Patches.Count == 0) return;
            foreach (var patch in s_Patches)
            {
                if (patch.Target != null) patch.Target.texture = patch.Previous;
            }
            Debug.Log("[RawImageTextureGuard] restored " + s_Patches.Count + " RawImage(s).");
            s_Patches.Clear();
        }
    }
}
