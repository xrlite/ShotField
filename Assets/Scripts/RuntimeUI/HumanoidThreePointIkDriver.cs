using System;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// Humanoid 3 点 VR IK 驱动器：通过 Unity 原生 OnAnimatorIK 驱动头部注视与双手 IK。
    /// 下肢由水平位移速度自动驱动 SC01_ActorMotion 的 Idle/Walk 融合，避免滑步。
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class HumanoidThreePointIkDriver : MonoBehaviour
    {
        [Header("IK 状态开关")]
        public bool ikActive = false;
        [Range(0f, 1f)] public float lookAtWeight = 1.0f;
        [Range(0f, 1f)] public float leftHandWeight = 1.0f;
        [Range(0f, 1f)] public float rightHandWeight = 1.0f;

        [Header("实时空间位姿（世界坐标）")]
        public Vector3 headPosition;
        public Vector3 leftHandPosition;
        public Quaternion leftHandRotation = Quaternion.identity;
        public Vector3 rightHandPosition;
        public Quaternion rightHandRotation = Quaternion.identity;

        private Animator _animator;
        private Transform _actorRoot;
        private Quaternion _headRotation = Quaternion.identity;
        private PerformanceTargets _targets = PerformanceTargets.All;
        private bool _headUsesRotation;
        private Vector3 _lastRootPos;

        /// <summary>本帧水平位移速度（m/s），仅供调试读取；动画参数由 ActorLocomotionAnimator 写入。</summary>
        public float CurrentPlanarSpeed { get; private set; }

        public Animator Animator => _animator;

        internal static HumanoidThreePointIkDriver ForActor(Transform root)
        {
            if (root == null) return null;
            var nav = root.GetComponent<ActorNavigator>();
            var animator = nav != null ? nav.animator : root.GetComponent<Animator>();
            if (!CanDrive(animator))
                foreach (var child in root.GetComponentsInChildren<Animator>(true))
                    if (CanDrive(child)) { animator = child; break; }
            if (!CanDrive(animator)) return null;

            var driver = animator.GetComponent<HumanoidThreePointIkDriver>();
            if (driver == null) driver = animator.gameObject.AddComponent<HumanoidThreePointIkDriver>();
            driver._actorRoot = root;
            return driver;
        }

        private static bool CanDrive(Animator animator) => animator != null && animator.isHuman &&
            animator.avatar != null && animator.avatar.isValid && animator.runtimeAnimatorController != null;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _lastRootPos = transform.position;
        }

        private void Update()
        {
            if (_animator == null) return;
            float dt = Time.deltaTime;
            if (dt > 0.0001f)
            {
                var delta = transform.position - _lastRootPos;
                delta.y = 0f;
                float speed = delta.magnitude / dt;
                // 注意：本工程控制器参数名是 Walking/Running，没有 Speed。
                // 直接 SetFloat("Speed") 只会刷 warning 且动画永远停在 Idle（人物滑着走）。
                // 移动动画统一交给 ActorLocomotionAnimator 驱动，这里仅保留读数。
                CurrentPlanarSpeed = speed;
            }
            _lastRootPos = transform.position;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (_animator == null || !ikActive) return;

            bool look = (_targets & PerformanceTargets.Head) != 0 && lookAtWeight > 0.001f;
            _animator.SetLookAtWeight(look ? lookAtWeight : 0f, 0.3f, 0.8f, 0.5f, 0.5f);
            if (look)
            {
                var head = _animator.GetBoneTransform(HumanBodyBones.Head);
                var target = _headUsesRotation && head != null
                    ? head.position + _headRotation * Vector3.forward * 2f : headPosition;
                _animator.SetLookAtPosition(target);
            }
            ApplyHand(AvatarIKGoal.LeftHand, PerformanceTargets.LeftHand, leftHandWeight, leftHandPosition, leftHandRotation);
            ApplyHand(AvatarIKGoal.RightHand, PerformanceTargets.RightHand, rightHandWeight, rightHandPosition, rightHandRotation);
        }

        private void ApplyHand(AvatarIKGoal hand, PerformanceTargets channel, float weight, Vector3 position, Quaternion rotation)
        {
            if ((_targets & channel) == 0) weight = 0f;
            _animator.SetIKPositionWeight(hand, weight);
            _animator.SetIKRotationWeight(hand, weight);
            if (weight <= 0.001f) return;
            _animator.SetIKPosition(hand, position);
            _animator.SetIKRotation(hand, rotation);
        }

        /// <summary>
        /// 从录制关键帧还原 1:1 表演。
        /// </summary>
        public void ApplyFrame(PerformancePoseFrame frame)
        {
            var root = _actorRoot != null ? _actorRoot : transform;
            root.SetPositionAndRotation(frame.rootPosition, frame.rootRotation);
            ApplyGoals(frame);
        }

        internal void ApplyGoals(PerformancePoseFrame frame)
        {
            _targets = frame.Targets;
            _headUsesRotation = frame.hasExplicitTargets;
            _headRotation = frame.headRotation;
            headPosition = frame.headPosition;
            leftHandPosition = frame.leftHandPosition;
            leftHandRotation = frame.leftHandRotation;
            rightHandPosition = frame.rightHandPosition;
            rightHandRotation = frame.rightHandRotation;

            ikActive = _targets != PerformanceTargets.None;
        }

        internal PerformancePoseFrame ReadGoals() => new PerformancePoseFrame
        {
            headPosition = headPosition, headRotation = _headRotation,
            leftHandPosition = leftHandPosition, leftHandRotation = leftHandRotation,
            rightHandPosition = rightHandPosition, rightHandRotation = rightHandRotation,
            trackedTargets = _targets, hasExplicitTargets = _headUsesRotation
        };

        internal void EvaluateForCapture(float deltaTime)
        {
            if (_animator == null || !_animator.isActiveAndEnabled || !_animator.isInitialized) return;
            var culling = _animator.cullingMode;
            var root = _actorRoot != null ? _actorRoot : transform;
            var pose = new Pose(root.position, root.rotation);
            try
            {
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _animator.Update(deltaTime);
            }
            finally
            {
                root.SetPositionAndRotation(pose.position, pose.rotation);
                _animator.cullingMode = culling;
            }
        }

        /// <summary>
        /// 便捷配置：以当前 Transform 与相对偏移初始化默认测试机位。
        /// </summary>
        public void SetPoseDirect(Vector3 head, Vector3 lHand, Quaternion lRot, Vector3 rHand, Quaternion rRot)
        {
            _targets = PerformanceTargets.All;
            _headUsesRotation = false;
            headPosition = head;
            leftHandPosition = lHand;
            leftHandRotation = lRot;
            rightHandPosition = rHand;
            rightHandRotation = rRot;
            ikActive = true;
        }
    }
}
