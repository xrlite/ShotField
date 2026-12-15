// 机位质检汇总：Core 三条硬约束（遮挡 / 越轴 / 构图）+ 既有主体出画判据 → 一段可读提示。
//
// 为什么在运行时建探针：约束是挂在场景里的 MonoBehaviour，而 SP01 没有配规则的表单。
// 这里在 Awake 生成隐藏子物体 Sp01QaProbe，三条约束各挂一份，目标按场景现状自动挑。
// 输出三态 PASS / 违规 / 待判，违规文案直接沿用约束原文，空间 UI 不再二次组织语言。

using System.Collections.Generic;
using System.Text;
using ShotField.Constraints;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01ShotQa : MonoBehaviour
    {
        [Tooltip("留空自动找场景里的 Sp01TakeDirector")]
        public Sp01TakeDirector director;

        [Header("质检目标（留空 = 自动挑场景里第一个匹配对象）")]
        public string hiddenTargetId = "";
        public string axisActorAId = "";
        public string axisActorBId = "";
        public string frameSubjectId = "";

        [Header("构图区间（主体水平视口坐标允许范围）")]
        [Range(0f, 1f)] public float frameMin = 0.12f;
        [Range(0f, 1f)] public float frameMax = 0.88f;

        VisibilityConstraint m_Visibility;
        AxisConstraint m_Axis;
        FramingConstraint m_Framing;
        ShotData m_Previous;

        public VisibilityConstraint Visibility => m_Visibility;
        public AxisConstraint Axis => m_Axis;
        public FramingConstraint Framing => m_Framing;

        public readonly List<ConstraintResult> Results = new List<ConstraintResult>();
        public string QaDigest { get; private set; } = "质检：未跑";
        public int PassCount { get; private set; }
        public int FailCount { get; private set; }
        public int PendingCount { get; private set; }

        void Awake()
        {
            if (director == null) director = FindAnyObjectByType<Sp01TakeDirector>();
            EnsureProbes();
        }

        /// <summary>丢掉「上一镜」。越轴是相对比较，换段落/重开质检时必须先清，否则会跟历史机位比。</summary>
        public void ResetHistory() { m_Previous = null; }

        /// <summary>建或取隐藏探针，并把目标按场景现状填好。重复调用幂等。</summary>
        public void EnsureProbes()
        {
            var host = transform.Find("Sp01QaProbe");
            if (host == null)
            {
                var go = new GameObject("Sp01QaProbe");
                go.transform.SetParent(transform, false);
                host = go.transform;
            }

            if (m_Visibility == null) m_Visibility = host.GetComponent<VisibilityConstraint>();
            if (m_Visibility == null) m_Visibility = host.gameObject.AddComponent<VisibilityConstraint>();
            if (m_Axis == null) m_Axis = host.GetComponent<AxisConstraint>();
            if (m_Axis == null) m_Axis = host.gameObject.AddComponent<AxisConstraint>();
            if (m_Framing == null) m_Framing = host.GetComponent<FramingConstraint>();
            if (m_Framing == null) m_Framing = host.gameObject.AddComponent<FramingConstraint>();

            // ruleName 平时靠 OnValidate 填，运行时新建的组件是空的，这里显式给中文名。
            m_Visibility.ruleName = "关键面不可见";
            m_Axis.ruleName = "不越轴";
            m_Framing.ruleName = "构图区间";

            if (!string.IsNullOrEmpty(hiddenTargetId)) m_Visibility.targetMarkerId = hiddenTargetId;
            else if (string.IsNullOrEmpty(m_Visibility.targetMarkerId)) m_Visibility.targetMarkerId = AutoHiddenTarget();
            m_Axis.actorAId = ResolveId(axisActorAId, SemanticMarker.Kind.ActorPrimary);
            m_Axis.actorBId = string.IsNullOrEmpty(axisActorBId) ? WidestPartner(m_Axis.actorAId)
                : ResolveId(axisActorBId, SemanticMarker.Kind.ActorSecondary, m_Axis.actorAId);
            m_Framing.subjectId = ResolveId(frameSubjectId, SemanticMarker.Kind.ActorPrimary);
            m_Framing.minViewportX = frameMin;
            m_Framing.maxViewportX = frameMax;
        }

        /// <summary>独立质检：不推进 m_Previous 历史，供 Harness 只读评估反复调用。</summary>
        public bool RunIsolatedQa(string cam, out int passed, out int failed, out int pending, out string digest)
        {
            var savedPrev = m_Previous;
            bool ok = RunQa(cam);
            m_Previous = savedPrev;
            passed = PassCount;
            failed = FailCount;
            pending = PendingCount;
            digest = QaDigest;
            return ok;
        }

        /// <summary>对某机位跑一遍质检。返回是否零违规（待判不计失败）。</summary>
        public bool RunQa(string cam = "B")
        {
            if (director == null) director = FindAnyObjectByType<Sp01TakeDirector>();
            var shot = director != null ? director.Snapshot(cam) : null;
            if (shot == null) { QaDigest = "质检：无镜头数据"; return false; }

            EnsureProbes();
            // 约束里的演员/道具位置优先读快照；SP01 的 Snapshot 只带机位，
            // 这里补一份场景快照，越轴与构图才能拿到真实站位（只读，不动场景）。
            if (director != null && director.library != null) shot.snapshot = director.library.CaptureSnapshot();
            // 把探针规则写进镜头声明：入画判据据此只认「本镜声明的主体」，
            // 否则它会退化成「全场所有 ACTIVE 演员都必须入画」，任何机位都会误判出画。
            shot.recordedConstraints = new[] { m_Framing.ToSpec(), m_Axis.ToSpec() };

            Results.Clear();
            Results.Add(m_Visibility.Evaluate(shot, m_Previous));
            Results.Add(m_Axis.Evaluate(shot, m_Previous));
            Results.Add(m_Framing.Evaluate(shot, m_Previous));

            // 走导演的实时取景判定：旧版按 savedRevision 拦成「待判」，可演示中改完机位没人存档，
            // 「出画→调整→通过」就永远停在待判上。
            string verdict = director != null ? director.FrameVerdict() : "";
            if (string.IsNullOrEmpty(verdict)) Results.Add(ConstraintResult.Pending("主体出画", "无导演或影视相机，暂不能判定", ""));
            else if (verdict.StartsWith("在画")) Results.Add(ConstraintResult.Pass("主体出画", verdict, ""));
            else if (verdict.StartsWith("出画")) Results.Add(ConstraintResult.Violation("主体出画", verdict, ""));
            else Results.Add(ConstraintResult.Pending("主体出画", verdict, ""));

            PassCount = 0;
            FailCount = 0;
            PendingCount = 0;
            var sb = new StringBuilder();
            for (int i = 0; i < Results.Count; i++)
            {
                var r = Results[i];
                if (r.status == CheckStatus.Pass) PassCount++;
                else if (r.status == CheckStatus.Violation) FailCount++;
                else PendingCount++;
                sb.Append(LineOf(r)).Append('\n');
            }

            QaDigest = sb.ToString().TrimEnd('\n');
            m_Previous = shot;
            return FailCount == 0;
        }

        static string LineOf(ConstraintResult r)
        {
            string mark = r.status == CheckStatus.Pass ? "PASS"
                : r.status == CheckStatus.Violation ? "违规" : "待判";
            return "[" + mark + "] " + r.ruleName + "：" + r.detail;
        }

        /// <summary>指定 ID 优先；否则取场景里该类型第一个（可排除一个 ID）。</summary>
        static string ResolveId(string wanted, SemanticMarker.Kind kind, string exclude = "")
        {
            if (!string.IsNullOrEmpty(wanted) && SemanticMarker.Find(wanted) != null) return wanted;
            var all = SemanticMarker.All();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].kind != kind || all[i].markerId == exclude) continue;
                return all[i].markerId;
            }
            return wanted;
        }

        /// <summary>
        /// 遮挡目标默认值：先认显式勾了「关键面不可见」的活动标记，其次关键道具、普通道具，
        /// 最后退到任意活动标记（本场景的便利店道具挂在未铺开的 1:1 片场下，只有演员在场）。
        /// 留空不给目标时约束只会返回待判，等于没测。
        /// </summary>
        static string AutoHiddenTarget()
        {
            var all = SemanticMarker.All(FindObjectsInactive.Include);
            string active = "";
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i].gameObject.activeInHierarchy) continue;
                if (all[i].criticalFaceMustStayHidden) return all[i].markerId;
                if (all[i].kind == SemanticMarker.Kind.KeyProp || all[i].kind == SemanticMarker.Kind.Prop)
                    if (active == "") active = all[i].markerId;
            }
            if (!string.IsNullOrEmpty(active)) return active;

            // 只有道具才谈得上「关键面不能露」：旧逻辑退到「任意活动标记」会指到演员，
            // 规则名与判据对不上，演员正面朝机位时必然误报——宁可不给目标，也不指错人。
            for (int i = 0; i < all.Length; i++)
                if (all[i].kind == SemanticMarker.Kind.KeyProp || all[i].kind == SemanticMarker.Kind.Prop) return all[i].markerId;
            return "";
        }

        /// <summary>越轴双人：B 取离 A 最远的其他演员——基线越长侧别判定越稳（挨太近时几厘米抖动就能掀翻叉积符号）。</summary>
        static string WidestPartner(string actorAId)
        {
            var a = SemanticMarker.Find(actorAId);
            if (a == null) return "";
            var all = SemanticMarker.All();
            float best = 0f;
            string id = "";
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].markerId == actorAId) continue;
                if (all[i].kind != SemanticMarker.Kind.ActorPrimary &&
                    all[i].kind != SemanticMarker.Kind.ActorSecondary) continue;
                float d = Vector3.Distance(a.transform.position, all[i].transform.position);
                if (d > best) { best = d; id = all[i].markerId; }
            }
            return id;
        }
    }
}
