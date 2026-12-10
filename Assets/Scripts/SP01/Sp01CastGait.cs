// 演员骨骼步态：把"整个人平移"换成"骨骼动画按步幅推进"。
//
// 为什么单独一个文件：Sp01Performance 已 138 行，塞进来会顶到 200 红线。
// 做法与老的 Editor 版 FiveMaoWalkPose 同源：walk 剪辑的播放时间由【已走距离】决定，
// 站立相位固定在 0.12（剪辑里双脚落地那一段），所以站住时不会变成 T-pose。
//
// 边界：只驱动传入的这一个 Animator，不改父级变换、不改场景其他演员。

using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ShotField.SP01
{
    public sealed class Sp01CastGait : System.IDisposable
    {
        /// <summary>一个剪辑循环对应的位移（米）。调小 = 步频变快。</summary>
        public const float StepLength = 0.72f;
        /// <summary>站立相位：剪辑里双脚着地的那一帧。</summary>
        const float StandPhase = 0.12f;

        readonly Animator m_Anim;
        readonly Transform m_Rig;
        readonly AnimationClipPlayable m_Walk;
        readonly PlayableGraph m_Graph;
        readonly float m_Length;
        readonly AnimatorCullingMode m_Culling;

        public bool IsValid => m_Graph.IsValid();

        public Sp01CastGait(Animator anim, AnimationClip walk)
        {
            m_Anim = anim;
            m_Length = Mathf.Max(0.01f, walk != null ? walk.length : 1f);
            m_Rig = anim.transform;
            m_Culling = anim.cullingMode;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.applyRootMotion = false;

            m_Graph = PlayableGraph.Create("Sp01Gait:" + anim.name);
            m_Graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            m_Walk = AnimationClipPlayable.Create(m_Graph, walk);
            var output = AnimationPlayableOutput.Create(m_Graph, "Pose", anim);
            output.SetSourcePlayable(m_Walk);
            m_Graph.Play();
        }

        /// <summary>meters = 已走距离（米）。停住传 0，回到站立相位。</summary>
        public void Sample(float meters)
        {
            if (!m_Graph.IsValid()) return;
            // 保留调用方刚设好的位置/朝向（走位由 Sp01Performance 管，这里只负责骨骼）。
            var keepPos = m_Rig.localPosition;
            var keepRot = m_Rig.localRotation;
            m_Walk.SetTime(Mathf.Repeat(meters / StepLength + StandPhase, 1f) * m_Length);
            m_Graph.Evaluate();
            // 剪辑里的 hips 位移仍可能把整体带偏，压回调用前的值。
            m_Rig.localPosition = keepPos;
            m_Rig.localRotation = keepRot;
        }

        public void Dispose()
        {
            if (m_Graph.IsValid()) m_Graph.Destroy();
            if (m_Anim != null) m_Anim.cullingMode = m_Culling;
        }
    }
}
