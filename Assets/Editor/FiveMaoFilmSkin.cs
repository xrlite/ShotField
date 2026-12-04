#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotField.EditorTools
{
    // Manual animation and arm corrections happen outside the player loop.
    // Bake after posing so the film submission cannot reuse a previous skinning result.
    internal sealed class FiveMaoFilmSkin : IDisposable
    {
        private readonly Entry[] _entries;

        private sealed class Entry
        {
            internal readonly SkinnedMeshRenderer Source;
            internal readonly GameObject Proxy;
            internal readonly Mesh Surface;

            internal Entry(SkinnedMeshRenderer source)
            {
                Source = source;
                Proxy = new GameObject("Film pose: " + source.name) { hideFlags = HideFlags.HideAndDontSave };
                Proxy.layer = source.gameObject.layer;
                Proxy.transform.SetParent(source.transform, false);
                Surface = new Mesh { name = "Film pose mesh", hideFlags = HideFlags.HideAndDontSave };
                Surface.MarkDynamic();
                Proxy.AddComponent<MeshFilter>().sharedMesh = Surface;
                var renderer = Proxy.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                renderer.shadowCastingMode = source.shadowCastingMode;
                renderer.receiveShadows = source.receiveShadows;
                renderer.renderingLayerMask = source.renderingLayerMask;
                Source.enabled = false;
            }
        }

        internal FiveMaoFilmSkin(Transform set)
        {
            _entries = set.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Where(s => s.enabled && s.sharedMesh != null)
                .Select(s => new Entry(s)).ToArray();
        }

        internal void Sample()
        {
            foreach (var entry in _entries)
                entry.Source.BakeMesh(entry.Surface);
        }

        public void Dispose()
        {
            foreach (var entry in _entries)
            {
                if (entry.Source != null) entry.Source.enabled = true;
                if (entry.Proxy != null) Object.DestroyImmediate(entry.Proxy);
                if (entry.Surface != null) Object.DestroyImmediate(entry.Surface);
            }
        }
    }
}
#endif
