// 确定性短表演：一段可重播、无随机、无帧率依赖的桌面走位。
//
// 表演来源（验收必须照抄这句）：
//   姿态不是录制的动作捕捉，也不是 Animator 采样；是"归一化进度 u → 位置/朝向"的纯函数，
//   再加 0 / 0.5 / 1.0 三个关键帧写进 ActorTake 作为镜头护照里的表演记录。
//   同一 u 在任何机器、任何帧率下都得到同一姿态，因此 A/B 两机拍的是同一段表演。
//
// 为什么先这样做：现有链路只存演员起止关键帧（Sp01Root.StartTake 就是 0 与 end 两帧），
//   在拿到真实姿态录制通道之前，用一个确定性短动作把 A/B 对照闭环跑通，风险最低。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01Performance : MonoBehaviour
    {
        [Tooltip("这段表演的时长（秒）；A/B 两条镜头共用它")]
        public float duration = 3f;

        [Tooltip("主演；留空则找 Stage/SP01Cast/Cast_Red_Protagonist")]
        public Transform lead;

        [Header("主演走位（Cast 本地坐标，桌面 1:1 桌面单位）")]
        public Vector3 leadFrom = new Vector3(-0.32f, 0f, 0.12f);
        public Vector3 leadTo = new Vector3(0.02f, 0f, -0.10f);

        [Tooltip("走位结束后转向的方向（本地）：朝镜头一侧，方便近景看清脸")]
        public Vector3 leadFaceDir = new Vector3(0f, 0f, -1f);

        [Tooltip("主演的走路剪辑；留空则只做整体平移（会像木偶）")]
        public AnimationClip gaitClip;

        Transform m_CastRoot;
        Vector3[] m_HomePos;
        Quaternion[] m_HomeRot;
        bool m_HomeCaptured;
        Sp01CastGait m_Gait;

        public bool IsReady => lead != null;

        void Awake()
        {
            if (lead == null)
            {
                var go = GameObject.Find("Stage/SP01Cast/Cast_Red_Protagonist");
                if (go != null) lead = go.transform;
            }
            if (lead != null) m_CastRoot = lead.parent;
            CaptureHome();
        }

        void CaptureHome()
        {
            if (m_CastRoot == null || m_HomeCaptured) return;
            int n = m_CastRoot.childCount;
            m_HomePos = new Vector3[n];
            m_HomeRot = new Quaternion[n];
            for (int i = 0; i < n; i++)
            {
                m_HomePos[i] = m_CastRoot.GetChild(i).localPosition;
                m_HomeRot[i] = m_CastRoot.GetChild(i).localRotation;
            }
            m_HomeCaptured = true;
        }

        /// <summary>纯函数：进度 u → 主演本地位置与朝向。u 会被夹到 0..1。</summary>
        public void SampleLead(float u, out Vector3 pos, out Quaternion rot)
        {
            u = Mathf.Clamp01(u);
            pos = Vector3.Lerp(leadFrom, leadTo, u);

            // 前 60% 朝走位方向，后 40% 转向 leadFaceDir —— 观众注意力从"走过去"转到"看着你"。
            var walkDir = (leadTo - leadFrom);
            var face = leadFaceDir.sqrMagnitude > 0.0001f ? leadFaceDir.normalized : Vector3.forward;
            var walkRot = walkDir.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(walkDir.normalized, Vector3.up)
                : Quaternion.LookRotation(face, Vector3.up);
            var faceRot = Quaternion.LookRotation(face, Vector3.up);
            rot = u < 0.6f ? walkRot : Quaternion.Slerp(walkRot, faceRot, (u - 0.6f) / 0.4f);
        }

        /// <summary>把整段表演摆到进度 u。其余演员只转头看主演，位置不动。</summary>
        public bool ApplyAt(float u)
        {
            if (lead == null) return false;
            CaptureHome();

            SampleLead(u, out var pos, out var rot);
            lead.localPosition = pos;
            lead.localRotation = rot;
            var gait = Gait();
            if (gait != null) gait.Sample(Stride(u));

            if (m_CastRoot != null)
            {
                for (int i = 0; i < m_CastRoot.childCount; i++)
                {
                    var t = m_CastRoot.GetChild(i);
                    if (t == lead) continue;
                    var dir = pos - t.localPosition;
                    if (dir.sqrMagnitude > 0.0001f)
                        t.localRotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                }
            }
            return true;
        }

        /// <summary>已走距离（米）：步态相位靠它推进，而不是靠时间，所以停住脚就不滑。</summary>
        float Stride(float u)
        {
            var a = new Vector3(leadFrom.x, 0f, leadFrom.z);
            var b = new Vector3(leadTo.x, 0f, leadTo.z);
            return Vector3.Distance(a, b) * Mathf.Clamp01(u);
        }

        /// <summary>懒建/自愈步态采样器：图失效就重建，否则播放会静默停摆（人物变木偶）。</summary>
        Sp01CastGait Gait()
        {
            if (m_Gait != null && m_Gait.IsValid) return m_Gait;
            var anim = lead != null ? lead.GetComponentInChildren<Animator>(true) : null;
            if (anim == null || gaitClip == null) return null;
            m_Gait = new Sp01CastGait(anim, gaitClip);
            return m_Gait;
        }

        /// <summary>恢复全员原位：演出结束必须调用，否则布局会被表演污染。</summary>
        public void Restore()
        {
            if (m_CastRoot == null || !m_HomeCaptured) return;
            for (int i = 0; i < m_CastRoot.childCount && i < m_HomePos.Length; i++)
            {
                var t = m_CastRoot.GetChild(i);
                t.localPosition = m_HomePos[i];
                t.localRotation = m_HomeRot[i];
            }
            var g = Gait();
            if (g != null) g.Sample(0f);
        }

        /// <summary>产出一份可进镜头护照的表演记录：起点 / 中点 / 终点三帧 + 时长。</summary>
        public ActorTake BuildTake()
        {
            var take = new ActorTake
            {
                takeId = "SP01_AB_Perf01",
                actorId = lead != null ? lead.name : "Cast_Red_Protagonist",
                duration = duration
            };

            SampleLead(0f, out var p0, out var r0);
            SampleLead(0.5f, out var p1, out var r1);
            SampleLead(1f, out var p2, out var r2);
            take.AddKeyframe(0f, p0, r0, "perf_start");
            take.AddKeyframe(duration * 0.5f, p1, r1, "perf_mid");
            take.AddKeyframe(duration, p2, r2, "perf_end");
            return take;
        }

        // ── 录制期实拍推进：录制一开始，演员就按时长真的走完这条走位 ──
        // 为什么放在本类：Sp01Root 已 195 行贴着 200 红线，表演推进属于表演自己的职责，
        // 由它自己监听“当前是否在录制”，Sp01Root 一行都不用改。
        bool  m_Live;
        float m_LiveStart;

        /// <summary>录制中为 true；供 HUD / 探针判断表演是否在跑。</summary>
        public bool IsPerforming => m_Live;

        /// <summary>当前推进进度 0..1，非录制期返回 0。</summary>
        public float LiveProgress => m_Live ? Mathf.Clamp01((Time.time - m_LiveStart) / Mathf.Max(0.01f, duration)) : 0f;

        void Update()
        {
            if (!IsReady) return;
            var root = Sp01Root.Instance;
            var rec = root != null ? root.Recorder : null;
            bool recording = rec != null && rec.CurrentState.ToString() == "Recording";
            if (!recording) { m_Live = false; return; }
            if (!m_Live) { m_Live = true; m_LiveStart = Time.time; }
            ApplyAt(LiveProgress);
        }
    }
}
