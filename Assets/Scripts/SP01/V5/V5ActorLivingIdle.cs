// V6 移动端 XR 零 GC 程序化活人感（Additive Living Idle）：
// 参考 VRChat Avatars 3.0 Additive Idle + Auto-Look 原则：
// - 角色在 LivingIdle 状态（未录制、未播回放、未行走、未被真人认领）时，自动叠加柔和呼吸起伏、
//   自然重心微晃与低频视线微扫视（支持有骨骼与无骨骼角色），消除“塑料雕塑感”；
// - 一旦进入真人接管 / 录制 / 回放 / 自动寻路，平滑归零偏移让出 100% 控制权，绝不拉偏脚底贴地。
// 严格遵循 SpatialAdapter 6.3：不在 Awake 实例化物体，不碰 MaterialPropertyBlock，零每帧 GC。

using UnityEngine;

namespace ShotField.SP01.V5
{
    [DefaultExecutionOrder(470)]
    [DisallowMultipleComponent]
    public sealed class V5ActorLivingIdle : MonoBehaviour
    {
        const float kBreathFreq = 0.24f;      // ~14.4 次/分钟自然呼吸节律
        const float kSwayFreq = 0.13f;        // 缓慢自然重心切换
        const float kMaxBreathScale = 0.011f; // 极克制 1.1% 胸腔起伏，防失真
        const float kMaxSwayDeg = 1.35f;      // 重心微晃角度
        const float kMaxLookYaw = 8.5f;       // 头部自然微扫视最大水平角
        const float kMaxLookPitch = 3.2f;     // 头部自然微扫视俯仰角

        string m_ActorId = "";
        Transform m_Head;
        Vector3 m_BaseScale = Vector3.one;
        Quaternion m_BaseHeadRot = Quaternion.identity;
        Quaternion m_AppliedRootDelta = Quaternion.identity;
        bool m_CapturedBase;
        float m_Phase;
        float m_Weight;
        float m_NextGlanceTime;
        float m_TargetYaw;
        float m_TargetPitch;
        float m_CurrentYaw;
        float m_CurrentPitch;

        public float ActiveWeight => m_Weight;
        public float CurrentLookYaw => m_CurrentYaw;
        public bool IsYielding { get; private set; }

        public static V5ActorLivingIdle Attach(Transform actorRoot, string actorId = null)
        {
            if (actorRoot == null) return null;
            if (!actorRoot.TryGetComponent<V5ActorLivingIdle>(out var idle))
                idle = actorRoot.gameObject.AddComponent<V5ActorLivingIdle>();
            if (!string.IsNullOrEmpty(actorId)) idle.m_ActorId = actorId;
            idle.CaptureReferences();
            return idle;
        }

        public static int AttachAllInStage()
        {
            int count = 0;
            var items = FindObjectsByType<Sp01WorldItem>();
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                if (it == null || !it.Actor || !it.gameObject.activeInHierarchy) continue;
                Attach(it.transform, it.Id);
                V5ElasticCrewRoster.Shared.EnsureActorSlot(it.Id, it.name);
                count++;
            }
            return count;
        }

        void Start()
        {
            CaptureReferences();
        }

        void CaptureReferences()
        {
            if (string.IsNullOrEmpty(m_ActorId))
            {
                var item = GetComponent<Sp01WorldItem>();
                if (item != null) m_ActorId = item.Id;
                else if (TryGetComponent<Sp01Piece>(out var piece)) m_ActorId = piece.pieceId;
                else m_ActorId = name;
            }
            if (!m_CapturedBase)
            {
                m_BaseScale = transform.localScale;
                m_Phase = (Mathf.Abs(m_ActorId.GetHashCode()) % 1000) * 0.00628f;
                m_NextGlanceTime = Time.time + 1.5f + (Mathf.Abs(m_ActorId.GetHashCode()) % 25) * 0.1f;
                m_CapturedBase = true;
            }
            ResolveHead();
        }

        void ResolveHead()
        {
            if (m_Head != null) return;
            if (TryGetComponent<V5CharacterSwapper>(out var swapper) && swapper.Head != null)
            {
                m_Head = swapper.Head;
                m_BaseHeadRot = m_Head.localRotation;
                return;
            }
            var anim = GetComponentInChildren<Animator>();
            if (anim != null && anim.isHuman)
            {
                var bone = anim.GetBoneTransform(HumanBodyBones.Head);
                if (bone != null)
                {
                    m_Head = bone;
                    m_BaseHeadRot = m_Head.localRotation;
                }
            }
        }

        bool ShouldYield()
        {
            if (Sp01ToolRail.Recording || Sp01Session.Playing || Sp01ExportBridge.FilmBusy) return true;
            if (Sp01ActorWalk.IsMoving(transform)) return true;
            var rec = V5ActorPerformanceRecorder.Instance;
            if (rec != null && rec.Recording && string.Equals(rec.ActiveId, m_ActorId, System.StringComparison.OrdinalIgnoreCase))
                return true;
            var driver = V5ElasticCrewRoster.Shared.DriverOf(m_ActorId);
            return driver != CrewSlotDriver.LivingIdle;
        }

        void OnDisable()
        {
            RestoreNeutral();
        }

        void RestoreNeutral()
        {
            if (!m_CapturedBase) return;
            // 剥离上一帧施加的增量旋转，绝不覆盖外部对角色朝向的修改
            transform.localRotation = transform.localRotation * Quaternion.Inverse(m_AppliedRootDelta);
            m_AppliedRootDelta = Quaternion.identity;
            transform.localScale = m_BaseScale;
            if (m_Head != null) m_Head.localRotation = m_BaseHeadRot;
            m_Weight = 0f;
            m_CurrentYaw = 0f;
            m_CurrentPitch = 0f;
        }

        void LateUpdate()
        {
            if (!m_CapturedBase) CaptureReferences();
            ResolveHead();

            // 先撤销上一帧施加的增量微晃，保证外部系统看到的永远是干净姿态
            if (m_AppliedRootDelta != Quaternion.identity)
            {
                transform.localRotation = transform.localRotation * Quaternion.Inverse(m_AppliedRootDelta);
                m_AppliedRootDelta = Quaternion.identity;
            }

            IsYielding = ShouldYield();
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float targetWeight = IsYielding ? 0f : 1f;
            m_Weight = Mathf.MoveTowards(m_Weight, targetWeight, dt * (IsYielding ? 10f : 3f));

            if (m_Weight <= 0.001f)
            {
                if (transform.localScale != m_BaseScale) transform.localScale = m_BaseScale;
                if (m_Head != null) m_Head.localRotation = m_BaseHeadRot;
                m_CurrentYaw = 0f;
                m_CurrentPitch = 0f;
                return;
            }

            float t = Time.time + m_Phase;
            // 1. 自然呼吸起伏（保持脚底贴地，不改变 localPosition.y）
            float breath = Mathf.Sin(t * kBreathFreq * Mathf.PI * 2f) * kMaxBreathScale * m_Weight;
            transform.localScale = new Vector3(
                m_BaseScale.x * (1f + breath * 0.35f),
                m_BaseScale.y * (1f + breath),
                m_BaseScale.z * (1f + breath * 0.35f));

            // 2. 极轻重心微晃（仅施加增量并在下一帧剥离）
            float sway = Mathf.Sin(t * kSwayFreq * Mathf.PI * 2f) * kMaxSwayDeg * m_Weight;
            m_AppliedRootDelta = Quaternion.Euler(0f, sway * 0.4f, sway);
            transform.localRotation = transform.localRotation * m_AppliedRootDelta;

            // 3. 自发微扫视 / 偶发看向导演或邻近演员
            if (Time.time >= m_NextGlanceTime)
            {
                m_NextGlanceTime = Time.time + 2.4f + Mathf.Abs(Mathf.Sin(t * 3.7f)) * 2.2f;
                m_TargetYaw = Mathf.Sin(t * 5.3f) * kMaxLookYaw;
                m_TargetPitch = Mathf.Cos(t * 4.1f) * kMaxLookPitch;
            }
            m_CurrentYaw = Mathf.Lerp(m_CurrentYaw, m_TargetYaw * m_Weight, dt * 3.5f);
            m_CurrentPitch = Mathf.Lerp(m_CurrentPitch, m_TargetPitch * m_Weight, dt * 3.5f);
            if (m_Head != null)
                m_Head.localRotation = m_BaseHeadRot * Quaternion.Euler(m_CurrentPitch, m_CurrentYaw, 0f);
        }
    }
}
