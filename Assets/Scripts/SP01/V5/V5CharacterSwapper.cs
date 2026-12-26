using System;
using System.IO;
using System.Linq;
using ShotField.Core;
using ShotField.RuntimeUI;
using ShotField.SP01.V5.Architecture;
using UnityEngine;
using UnityEngine.XR;

namespace ShotField.SP01.V5
{
    // The actor root is never replaced. Only the active visual owns bones.
    [DisallowMultipleComponent]
    public sealed class V5CharacterSwapper : MonoBehaviour, IProgressiveAssetSlot
    {
        public Transform Head { get; private set; }
        public Transform Left { get; private set; }
        public Transform Right { get; private set; }
        public Animator Rig { get; private set; }
        public string Id { get; private set; }
        public ProgressiveAssetDescriptor Current { get; private set; }
        public string Status { get; private set; }
        HumanoidThreePointIkDriver ik;
        Transform sockets;
        string pending;
        AssetFidelityTier nextTier;
        float height;
        internal static bool Locked(string id) => V5HarnessKernel.Shared.State.IsEntityLocked(id);

        public static V5CharacterSwapper Bind(Transform actor, string id)
        {
            if (!actor || string.IsNullOrEmpty(id)) return null;
            if (!actor.TryGetComponent<V5CharacterSwapper>(out var a))
                a = actor.gameObject.AddComponent<V5CharacterSwapper>();
            a.Id = id;
            if (!a.Head || !a.Left || !a.Right) a.TryEnsureVirtualSockets();
            return a;
        }

        public static string SwapActorRepresentation(string actorId, string modelSource)
        {
            var entity = Sp01EntityRegistry.Resolve(actorId);
            if (entity == null || entity.kind != Sp01EntityKind.Actor || !entity.Anchor ||
                !entity.Anchor.TryGetComponent<Sp01WorldItem>(out var item) || !item.Actor)
                return "请先选中从素材库加入的演员";
            if (Locked(item.Id)) return "演员已锁定";
            if (string.IsNullOrWhiteSpace(modelSource)) return "请选择人物模型";
            string path = modelSource.Trim().Trim('"');
            bool glb = path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase);
            if (glb && !File.Exists(path)) return "找不到本机 GLB 文件";
            if (!glb && path != "actor" && path != "extra" && Sp01AssetCatalog.Find(path)?.rigged != true)
                return "请选择人物或 GLB 文件";
            var actor = Bind(item.transform, item.Id);
            actor.pending = path;
            actor.Status = "正在载入，原演员保留到导入成功";
            if (!item.Use(path)) { actor.pending = null; return "换人失败，保留原模型"; }
            return actor.Status;
        }

        // Asynchronous imports only advance Current after the visual has committed.
        public ProgressiveAssetDescriptor UpgradeTierPreservePose(string entityId,
            AssetFidelityTier targetTier, string newModelRef)
        {
            if (entityId != Id || Locked(Id) || pending != null || Current == null ||
                Current.projectId != V5HarnessKernel.Shared.ActiveProjectId() || (int)targetTier < (int)Current.tier) return Current;
            nextTier = targetTier;
            SwapActorRepresentation(Id, newModelRef);
            return Current;
        }

        internal void Failed(string source)
        {
            if (pending != source) return;
            pending = null;
            Status = "人物导入失败，保留原模型";
        }

        internal void Rebind(string source)
        {
            if (ik) ik.ikActive = false;
            TryEnsureVirtualSockets();
            var perf = FindAnyObjectByType<Sp01Performance>();
            if (perf) perf.RebindActor(transform);
            var p = V5HarnessKernel.Shared.ActiveProjectId();
            Current = new ProgressiveAssetDescriptor {
                entityId = Id, projectId = p, modelRef = source,
                tier = pending == source ? nextTier : AssetFidelityTier.Whitebox,
                worldPosition = transform.position, worldRotation = transform.rotation,
                worldScale = transform.lossyScale, animationBindingId = Id, historyRef = Id,
                cameraIds = FindObjectsByType<Sp01ShotRig>().Where(r => r.lookTarget == transform)
                    .Select(r => r.ActiveCamera).ToArray()
            };
            if (pending != source) return;
            pending = null;
            nextTier = default;
            Status = "换人完成 · " + (Rig ? "骨骼" : "虚拟挂点");
            try { if (string.IsNullOrEmpty(Sp01ProjectDocument.SaveFromScene())) Status += " · 未保存"; }
            catch (Exception) { Status += " · 未保存"; }
        }

        public bool TryEnsureVirtualSockets()
        {
            if (!sockets)
            {
                sockets = new GameObject("Root").transform;
                sockets.SetParent(transform, false);
            }
            Rig = GetComponentInChildren<Animator>();
            bool human = Rig && Rig.avatar && Rig.avatar.isValid && Rig.isHuman;
            ik = null;
            if (human && !Rig.TryGetComponent(out ik))
                ik = Rig.gameObject.AddComponent<HumanoidThreePointIkDriver>();
            var bounds = RuntimeGltfImporter.GetLocalBounds(gameObject);
            height = Mathf.Max(.01f, bounds.size.y);
            var joints = GetComponentsInChildren<Transform>();
            Transform Socket(HumanBodyBones bone, string name, string alias, float x, float y)
            {
                var real = human ? Rig.GetBoneTransform(bone) : null;
                if (!real) real = joints.FirstOrDefault(t => !t.IsChildOf(sockets) &&
                    (t.name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                     t.name.EndsWith(alias, StringComparison.OrdinalIgnoreCase)));
                if (real) return real;
                var point = sockets.Find(name);
                if (!point) { point = new GameObject(name).transform; point.SetParent(sockets, false); }
                point.localPosition = new Vector3(bounds.center.x + x * height, bounds.min.y + y * height,
                    bounds.center.z + (x == 0 ? 0 : height * .09f));
                point.localRotation = Quaternion.identity;
                return point;
            }
            Head = Socket(HumanBodyBones.Head, "Head", "Head", 0, .91f);
            Left = Socket(HumanBodyBones.LeftHand, "Hand_L", "LeftHand", -.21f, .54f);
            Right = Socket(HumanBodyBones.RightHand, "Hand_R", "RightHand", .21f, .54f);
            return Head && Left && Right;
        }

        public PerformancePoseFrame Sample(float time)
        {
            var inv = Quaternion.Inverse(transform.rotation);
            return new PerformancePoseFrame {
                time = time, rootPosition = transform.localPosition, rootRotation = transform.localRotation,
                headPosition = transform.InverseTransformPoint(Head.position), headRotation = inv * Head.rotation,
                leftHandPosition = transform.InverseTransformPoint(Left.position), leftHandRotation = inv * Left.rotation,
                rightHandPosition = transform.InverseTransformPoint(Right.position), rightHandRotation = inv * Right.rotation,
                hasExplicitTargets = true, trackedTargets = PerformanceTargets.All
            };
        }

        public void Pose(PerformancePoseFrame f)
        {
            transform.SetLocalPositionAndRotation(f.rootPosition, f.rootRotation);
            void Set(Transform joint, Vector3 pos, Quaternion rot) =>
                joint.SetPositionAndRotation(transform.TransformPoint(pos), transform.rotation * rot);
            if (ik) ik.SetPoseDirect(transform.TransformPoint(f.headPosition + f.headRotation * Vector3.forward),
                transform.TransformPoint(f.leftHandPosition), transform.rotation * f.leftHandRotation,
                transform.TransformPoint(f.rightHandPosition), transform.rotation * f.rightHandRotation);
            // Explicit placement also works with imported rigs lacking an Animator IK pass.
            Set(Head, f.headPosition, f.headRotation);
            Set(Left, f.leftHandPosition, f.leftHandRotation);
            Set(Right, f.rightHandPosition, f.rightHandRotation);
        }

        public void EndPose() { if (ik) ik.ikActive = false; }

        public void ApplyProxy(PerformancePoseFrame rest, Quaternion initialView)
        {
            var frame = Sample(0);
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            bool tracked = head.TryGetFeatureValue(CommonUsages.devicePosition, out var eye);
            var cam = UnityEngine.Camera.main;
            var delta = cam ? Quaternion.Inverse(initialView) * cam.transform.rotation : Quaternion.identity;
            frame.headRotation = rest.headRotation * delta;
            if (!head.TryGetFeatureValue(CommonUsages.deviceRotation, out var view)) view = Quaternion.identity;
            void Hand(XRNode node, Vector3 origin, Quaternion rotation, ref Vector3 pos, ref Quaternion rot)
            {
                var input = InputDevices.GetDeviceAtXRNode(node);
                if (tracked && input.TryGetFeatureValue(CommonUsages.devicePosition, out var point))
                {
                    var inv = Quaternion.Inverse(view);
                    pos = rest.headPosition + delta * inv * (point - eye) * (height / 1.72f);
                    if (input.TryGetFeatureValue(CommonUsages.deviceRotation, out var q)) rot = delta * inv * q;
                }
                else if (!Rig)
                {
                    pos = rest.headPosition + delta * (origin - rest.headPosition);
                    rot = delta * rotation;
                }
            }
            Hand(XRNode.LeftHand, rest.leftHandPosition, rest.leftHandRotation, ref frame.leftHandPosition, ref frame.leftHandRotation);
            Hand(XRNode.RightHand, rest.rightHandPosition, rest.rightHandRotation, ref frame.rightHandPosition, ref frame.rightHandRotation);
            Pose(frame);
        }
    }
}
