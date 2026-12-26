using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    // Runtime view only. The project document owns saved identity and pose.
    public sealed partial class Sp01WorldItem : MonoBehaviour
    {
        static readonly string[] SurfaceTemplates =
            { "UI/ModelBlockF9E6BC", "UI/ModelPrimitive10206", "UI/ModelPrimitive10207" };

        static GameObject SurfaceTemplate(Mesh mesh)
        {
            if (!Application.isMobilePlatform) return null;
            foreach (var path in SurfaceTemplates)
            {
                var prefab = Resources.Load<GameObject>(path);
                if (prefab && prefab.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh == mesh)
                    return prefab;
            }
            return null;
        }

        // Only copy rendering components. Never duplicate scene scripts, lights or semantic IDs.
        static void CopySurfaces(Transform src, Transform dst)
        {
            foreach (var filter in src.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = filter.GetComponent<MeshRenderer>();
                if (!filter.sharedMesh || !mr || !mr.enabled || !mr.sharedMaterial) continue;
                var template = SurfaceTemplate(filter.sharedMesh);
                var part = template ? Instantiate(template, dst, false).transform : new GameObject(filter.name).transform;
                if (!template) part.SetParent(dst, false);
                else
                {
                    part.name = filter.name;
                    if (part.TryGetComponent<Collider>(out var collider)) Destroy(collider);
                }
                var m = src.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                part.localPosition = m.GetColumn(3);
                part.localRotation = m.rotation;
                part.localScale = Vector3.Scale(m.lossyScale, src.localScale);
                part.localPosition = Vector3.Scale(part.localPosition, src.localScale);
                if (template)
                    part.GetComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
                else
                {
                    part.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
                    Sp01DeviceMesh.Attach(part.gameObject);
                }
            }
        }

        static void CopyActor(Transform src, Transform dst, bool extra)
        {
            var map = new Dictionary<Transform, Transform>();
            Transform Bone(Transform bone)
            {
                if (!bone || bone == src || !bone.IsChildOf(src)) return dst;
                if (map.TryGetValue(bone, out var found)) return found;
                var copy = new GameObject(bone.name).transform;
                copy.SetParent(Bone(bone.parent), false);
                copy.SetLocalPositionAndRotation(bone.localPosition, bone.localRotation);
                copy.localScale = bone.localScale;
                map.Add(bone, copy);
                return copy;
            }
            foreach (var r in src.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.enabled || !r.sharedMesh || !r.sharedMaterial) continue;
                var part = Bone(r.transform).gameObject;
                var skin = part.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = r.sharedMesh;
                skin.sharedMaterials = r.sharedMaterials;
                skin.bones = System.Array.ConvertAll(r.bones, Bone);
                skin.rootBone = Bone(r.rootBone);
                skin.localBounds = r.localBounds;
            }
            if (dst.GetComponentInChildren<Renderer>(true) == null) CopySurfaces(src, dst);
            var originalAnimator = src.GetComponentInChildren<Animator>(true);
            if (originalAnimator && originalAnimator.avatar && originalAnimator.avatar.isValid)
            {
                var root = Bone(originalAnimator.transform);
                foreach (var joint in originalAnimator.GetComponentsInChildren<Transform>(true)) Bone(joint);
                var animator = root.gameObject.AddComponent<Animator>();
                animator.avatar = originalAnimator.avatar;
                animator.applyRootMotion = false;
                animator.Rebind();
            }
        }

        static bool Fit(Transform view, string source)
        {
            var bounds = new Bounds();
            bool any = false;
            foreach (var r in view.GetComponentsInChildren<Renderer>(true))
            {
                var m = view.worldToLocalMatrix * r.localToWorldMatrix;
                // Imported animation bounds cover many poses. Measure the copied pose once,
                // in the visual root's space, so picking and landing use the same geometry.
                if (r is SkinnedMeshRenderer skin && skin.sharedMesh)
                {
                    var pose = new Mesh();
                    try
                    {
                        skin.BakeMesh(pose, true);
                        foreach (var vertex in pose.vertices)
                        {
                            var point = m.MultiplyPoint3x4(vertex);
                            if (!any) bounds = new Bounds(point, Vector3.zero);
                            bounds.Encapsulate(point);
                            any = true;
                        }
                    }
                    finally { Destroy(pose); }
                    continue;
                }
                var b = r.localBounds;
                for (int n=0;n<8;n++)
                {
                    var p = m.MultiplyPoint3x4(new Vector3((n&1)==0?b.min.x:b.max.x,
                        (n&2)==0?b.min.y:b.max.y,(n&4)==0?b.min.z:b.max.z));
                    if (!any) bounds = new Bounds(p, Vector3.zero);
                    bounds.Encapsulate(p);
                    any = true;
                }
            }
            var entry = Sp01AssetCatalog.Find(source);
            float height = entry != null && entry.sandboxHeight > 0f ? entry.sandboxHeight
                : source switch { "shop"=>.38f,"ground"=>.012f,"phone"=>.07f,
                    "actor"=>.178f,"extra"=>.17f,"umbrella"=>.19f,_=>.085f };
            if (Sp01Projects.Atoll && (source == "actor" || source == "extra"))
                height = V5.V5AtollJellyCase.ActorSandboxHeight;
            if (!any || bounds.size.y < .00001f) return false;
            float scale = height / bounds.size.y;
            if (source == "ground" || source == "phone")
                scale = (source == "ground" ? .7f : .09f) / Mathf.Max(bounds.size.x,bounds.size.z,.001f);
            view.localScale = Vector3.one * scale;
            view.localPosition = -scale * new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            var box = view.gameObject.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            return true;
        }
    }
}
