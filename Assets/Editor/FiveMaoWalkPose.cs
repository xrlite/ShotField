#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ShotField.EditorTools
{
    internal sealed class FiveMaoWalkPose : IDisposable
    {
        private readonly Transform _actor;
        private readonly Transform _rig;
        private readonly Animator _animator;
        private readonly Vector3 _rigPosition;
        private readonly Quaternion _rigRotation;
        private readonly PlayableGraph _graph;
        private readonly AnimationMixerPlayable _mixer;
        private readonly AnimationClipPlayable _idle, _walk;
        private readonly float _idleLength, _walkLength;
        private readonly AnimatorCullingMode _culling;
        private readonly bool _rootMotion, _fireEvents;
        private readonly Transform _head, _neck, _spine, _leftFoot, _rightFoot;
        private readonly Transform _leftToes, _rightToes;
        private readonly Limb _left, _right;

        private readonly struct Limb
        {
            internal readonly Transform Upper, Lower, Hand;
            internal Limb(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand)
            {
                Upper = animator.GetBoneTransform(upper);
                Lower = animator.GetBoneTransform(lower);
                Hand = animator.GetBoneTransform(hand);
            }
        }

        internal Vector3 Forward => _actor.forward;
        internal Vector3 Right => _actor.right;
        internal Vector3 Head => _head.position;
        internal Vector3 Shoulder => _neck.position;
        internal Vector3 LeftFoot => _leftFoot.position;
        internal Vector3 RightFoot => _rightFoot.position;

        internal FiveMaoWalkPose(Transform actor, AnimationClip idle, AnimationClip walk)
        {
            _actor = actor;
            _rig = actor.Find("Biped");
            _animator = _rig != null ? _rig.GetComponentInChildren<Animator>() : null;
            if (_animator == null || !_animator.isHuman)
                throw new InvalidOperationException(actor.name + " requires a Humanoid Biped.");
            _culling = _animator.cullingMode;
            _rootMotion = _animator.applyRootMotion;
            _fireEvents = _animator.fireEvents;
            _animator.fireEvents = false;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _animator.applyRootMotion = false;
            _rigPosition = _rig.localPosition;
            _rigRotation = _rig.localRotation;
            _head = _animator.GetBoneTransform(HumanBodyBones.Head);
            var neck = _animator.GetBoneTransform(HumanBodyBones.Neck);
            _neck = neck != null ? neck : _head;
            _spine = _animator.GetBoneTransform(HumanBodyBones.Chest);
            _leftFoot = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            _rightFoot = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
            _leftToes = _animator.GetBoneTransform(HumanBodyBones.LeftToes);
            _rightToes = _animator.GetBoneTransform(HumanBodyBones.RightToes);
            _left = new Limb(_animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            _right = new Limb(_animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);

            _idleLength = idle.length;
            _walkLength = walk.length;
            _graph = PlayableGraph.Create("FiveMao: " + actor.name);
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _mixer = AnimationMixerPlayable.Create(_graph, 2);
            _idle = AnimationClipPlayable.Create(_graph, idle);
            _walk = AnimationClipPlayable.Create(_graph, walk);
            _graph.Connect(_idle, 0, _mixer, 0);
            _graph.Connect(_walk, 0, _mixer, 1);
            var output = AnimationPlayableOutput.Create(_graph, "Pose", _animator);
            output.SetSourcePlayable(_mixer);
            _graph.Play();
        }

        internal void Sample(Vector3 position, Vector3 facing, float time, float meters = 0f, float walking = 0f)
        {
            _actor.SetPositionAndRotation(position, Quaternion.LookRotation(facing, Vector3.up));
            _rig.localPosition = _rigPosition;
            _rig.localRotation = _rigRotation;
            _idle.SetTime(Mathf.Repeat(time, _idleLength));
            // The source clip is a double step. Distance ties stride to authored blocking.
            _walk.SetTime(Mathf.Repeat(meters / 1.12f + .12f, 1f) * _walkLength);
            _mixer.SetInputWeight(0, 1f - walking);
            _mixer.SetInputWeight(1, walking);
            _graph.Evaluate();
            _rig.localPosition = _rigPosition;
            _rig.localRotation = _rigRotation;
            float sole = Mathf.Min(Sole(_leftFoot, _leftToes), Sole(_rightFoot, _rightToes));
            _rig.position += Vector3.up * (position.y - sole);
        }

        private static float Sole(Transform foot, Transform toes)
        {
            float sole = foot.position.y - .078f;
            return toes != null ? Mathf.Min(sole, toes.position.y - .022f) : sole;
        }

        internal void LookToward(Vector3 point, float amount)
        {
            Vector3 target = point - _head.position;
            Vector3 direction = Vector3.RotateTowards(_actor.forward, target.normalized, .70f, 0f);
            var turn = Quaternion.FromToRotation(_actor.forward, direction);
            if (_spine != null) _spine.rotation = Quaternion.Slerp(Quaternion.identity, turn, amount * .25f) * _spine.rotation;
            _head.rotation = Quaternion.Slerp(Quaternion.identity, turn, amount * .70f) * _head.rotation;
        }

        internal Vector3 Hand(bool right) => (right ? _right : _left).Hand.position;

        internal void Reach(bool right, Vector3 goal, float amount = 1f)
        {
            var limb = right ? _right : _left;
            if (amount <= 0f) return;
            Vector3 shoulder = limb.Upper.position;
            Vector3 requested = Vector3.Lerp(limb.Hand.position, goal, amount) - shoulder;
            if (requested.sqrMagnitude < .0001f) return;
            float upper = Vector3.Distance(shoulder, limb.Lower.position);
            float lower = Vector3.Distance(limb.Lower.position, limb.Hand.position);
            float reach = Mathf.Clamp(requested.magnitude, Mathf.Abs(upper - lower) + .01f, upper + lower - .012f);
            Vector3 direction = requested.normalized;
            Vector3 hint = Vector3.down + _actor.right * (right ? .42f : -.42f);
            Vector3 bend = Vector3.ProjectOnPlane(hint, direction);
            if (bend.sqrMagnitude < .0001f) bend = Vector3.ProjectOnPlane(_actor.forward, direction);
            bend.Normalize();
            float along = (upper * upper - lower * lower + reach * reach) / (2f * reach);
            Vector3 elbow = shoulder + direction * along + bend * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            TurnBone(limb.Upper, limb.Lower, elbow);
            TurnBone(limb.Lower, limb.Hand, shoulder + direction * reach);
        }

        private static void TurnBone(Transform parent, Transform child, Vector3 target)
        {
            parent.rotation = Quaternion.FromToRotation(child.position - parent.position, target - parent.position) * parent.rotation;
        }

        public void Dispose()
        {
            if (_graph.IsValid()) _graph.Destroy();
            if (_animator != null)
            {
                _animator.applyRootMotion = _rootMotion;
                _animator.fireEvents = _fireEvents;
                _animator.cullingMode = _culling;
            }
        }
    }
}
#endif
