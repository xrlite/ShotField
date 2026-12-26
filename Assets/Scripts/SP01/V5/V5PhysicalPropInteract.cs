using System.Collections.Generic;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;
using UnityEngine.XR;

namespace ShotField.SP01.V5
{
    [DefaultExecutionOrder(520), DisallowMultipleComponent]
    public sealed class V5PhysicalPropInteract : MonoBehaviour
    {
        public enum Phase { GroundedStatic, HeldByActor, PhysicsFalling }
        public Phase State { get; private set; }
        public V5CharacterSwapper Holder { get; private set; }
        public bool LeftHand { get; private set; }
        public const float StableGrip = .55f;
        Rigidbody body;
        BoxCollider hull;
        readonly List<Collider> muted = new();
        readonly List<Collider> ignored = new();
        PropPose before;
        string id, project;
        float stableTime;
        bool followGrip;
        Transform Socket => !Holder ? null : LeftHand ? Holder.Left : Holder.Right;

        public static V5PhysicalPropInteract For(Sp01Piece piece)
        {
            if (!piece) return null;
            if (piece.TryGetComponent<V5PhysicalPropInteract>(out var p)) return p;
            if (piece.pieceId?.StartsWith("user.prop.") != true) return null;
            var item = piece.GetComponent<Sp01WorldItem>();
            if (item && (item.Source == "ground" || item.Source == "camera")) return null;
            return piece.gameObject.AddComponent<V5PhysicalPropInteract>();
        }

        void Prepare()
        {
            if (!hull) hull = gameObject.AddComponent<BoxCollider>();
            foreach (var c in GetComponentsInChildren<Collider>())
            {
                if (c == hull || !c.enabled || c.isTrigger) continue;
                muted.Add(c);
                c.enabled = false;
            }
            var bounds = RuntimeGltfImporter.GetLocalBounds(gameObject);
            hull.center = bounds.center;
            hull.size = Vector3.Max(bounds.size, Vector3.one * .004f);
            hull.enabled = true;
            hull.isTrigger = true;
            if (!body && !TryGetComponent(out body)) body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = true;
        }

        public bool Grab(V5CharacterSwapper actor, bool left, float strength = 1f, bool controller = false)
        {
            if (State != Phase.GroundedStatic || !actor || !TryGetComponent<Sp01Piece>(out var piece)) return false;
            id = piece.pieceId;
            if (string.IsNullOrEmpty(id) || V5CharacterSwapper.Locked(id)) return false;
            foreach (var other in FindObjectsByType<V5PhysicalPropInteract>())
                if (other.Holder == actor && other.LeftHand == left) return false;
            if (!FindAnyObjectByType<Sp01PropStage>())
            {
                var root = Sp01Root.Instance;
                if (root) root.gameObject.AddComponent<Sp01PropStage>();
            }
            project = Sp01Root.SaveDirOverride;
            before = new PropPose(id, transform.position, transform.rotation);
            Prepare();
            Holder = actor;
            LeftHand = left;
            followGrip = controller;
            State = Phase.HeldByActor;
            Follow();
            return UpdateGrip(strength);
        }

        public bool Handover(V5CharacterSwapper receiver, bool left, float strength = 1f)
        {
            if (State != Phase.HeldByActor || !receiver || V5CharacterSwapper.Locked(id)) return false;
            foreach (var other in FindObjectsByType<V5PhysicalPropInteract>())
                if (other != this && other.Holder == receiver && other.LeftHand == left) return false;
            Holder = receiver;
            LeftHand = left;
            followGrip = false;
            Follow();
            return UpdateGrip(strength);
        }

        public bool UpdateGrip(float strength)
        {
            if (State != Phase.HeldByActor) return false;
            if (float.IsFinite(strength) && strength >= StableGrip && Socket) return true;
            Drop();
            return false;
        }

        internal void Follow()
        {
            if (State != Phase.HeldByActor) return;
            var hand = Socket;
            if (!hand || !hand.gameObject.activeInHierarchy) { Drop(); return; }
            transform.rotation = hand.rotation;
            transform.position = hand.position - transform.TransformVector(hull.center);
        }

        void LateUpdate()
        {
            if (State != Phase.HeldByActor) return;
            Follow();
            if (!followGrip) return;
            var input = InputDevices.GetDeviceAtXRNode(LeftHand ? XRNode.LeftHand : XRNode.RightHand);
            UpdateGrip(input.TryGetFeatureValue(CommonUsages.grip, out float value) ? value : 0f);
        }

        public void Drop()
        {
            if (State != Phase.HeldByActor) return;
            var stage = Sp01EntityRegistry.Stage;
            // Catch props beyond the deck edge without interfering with pointer raycasts.
            if (stage && !stage.Find("V5PropFloor"))
            {
                var floor = new GameObject("V5PropFloor") { layer = 2 };
                floor.transform.SetParent(stage, false);
                floor.transform.localPosition = new Vector3(0, -.01f, 0);
                floor.AddComponent<BoxCollider>().size = new Vector3(32, .02f, 32);
            }
            if (Holder)
                foreach (var c in Holder.GetComponentsInChildren<Collider>())
                    if (c.enabled && !Physics.GetIgnoreCollision(hull, c))
                    {
                        ignored.Add(c);
                        Physics.IgnoreCollision(hull, c);
                    }
            Holder = null;
            State = Phase.PhysicsFalling;
            stableTime = 0;
            hull.isTrigger = false;
            body.position = transform.position;
            body.rotation = transform.rotation;
            body.isKinematic = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.useGravity = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }

        bool supported;
        void OnCollisionEnter(Collision c) => OnCollisionStay(c);
        void OnCollisionStay(Collision c)
        {
            for (int i = 0; i < c.contactCount; i++)
                if (c.GetContact(i).normal.y > .45f) supported = true;
        }

        void FixedUpdate()
        {
            if (State != Phase.PhysicsFalling) return;
            bool settled = body.IsSleeping() || (supported && body.linearVelocity.sqrMagnitude < .0004f
                && body.angularVelocity.sqrMagnitude < .01f);
            supported = false;
            stableTime = settled ? stableTime + Time.fixedDeltaTime : 0;
            if (stableTime < .22f) return;
            Freeze();
            if (project != Sp01Root.SaveDirOverride || Sp01Projects.Home) return;
            var after = new PropPose(id, transform.position, transform.rotation);
            var record = new PropMoveRecord(before, after);
            if (record.IsMeaningful(.0001f))
            {
                ScenePropGrab.History.Push(record);
                EditHistory.Push(EditKind.Prop);
            }
            Sp01ProjectDocument.SaveFromScene();
        }

        void Freeze()
        {
            State = Phase.GroundedStatic;
            Holder = null;
            if (body)
            {
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
                body.useGravity = false;
            }
            foreach (var c in ignored) if (c && hull) Physics.IgnoreCollision(hull, c, false);
            foreach (var c in muted) if (c) c.enabled = true;
            if (hull && muted.Count > 0) hull.enabled = false;
            muted.Clear();
            ignored.Clear();
        }

        public bool CancelHold()
        {
            if (State == Phase.GroundedStatic) return false;
            Freeze();
            transform.SetPositionAndRotation(before.position, before.rotation);
            return true;
        }

        void OnDisable() => CancelHold();
    }
}
