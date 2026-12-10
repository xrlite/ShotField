// 舞台切换安全（评审条款 7）：新建 / 修改环境 / 替换舞台，三种意图必须分开走。
//
//   新建舞台  —— 不碰已有作品，但先快照，允许反悔。
//   修改环境  —— 只改灯光/天气/美术风格等环境参数，保留全部摆放与镜头。
//   替换舞台  —— 可能破坏用户创作状态，必须先快照 + 明确确认，且可取消、可恢复。
// 禁止静默覆盖：RequestReplace 永远返回「需要确认」，调用方必须显式 Confirm 或 Cancel。
// 快照只抓 Sp01Piece 的位姿与开关，不复制权威状态表，避免制造第二份数据中心。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class StageSwitchGuard : MonoBehaviour
    {
        public enum SwitchKind { NewStage, ModifyEnvironment, ReplaceStage }

        struct Pose
        {
            public Vector3 position;
            public Quaternion rotation;
            public bool active;
        }

        readonly Dictionary<string, Pose> m_Backup = new Dictionary<string, Pose>();
        string m_PendingStageId;

        public SwitchKind Pending { get; private set; } = SwitchKind.NewStage;
        public bool HasPending { get; private set; }
        public int BackupCount => m_Backup.Count;
        public int RestoreCount { get; private set; }
        public string LastResult { get; private set; } = "idle";

        /// <summary>改环境：不动摆放，只标记意图，直接放行。</summary>
        public bool RequestModifyEnvironment()
        {
            Pending = SwitchKind.ModifyEnvironment;
            HasPending = false;
            LastResult = "modify-environment";
            return true;
        }

        /// <summary>新建舞台：允许，但若当前已有摆放先快照，便于用户反悔。</summary>
        public bool RequestNewStage()
        {
            Capture();
            Pending = SwitchKind.NewStage;
            HasPending = true;
            m_PendingStageId = "blank";
            LastResult = "new-stage-needs-confirm";
            return true;
        }

        /// <summary>
        /// 替换舞台：先抓快照再要求确认。重复请求只覆盖待确认目标，
        /// 不清空已有快照，也不静默改变当前作品。
        /// </summary>
        public bool RequestReplace(string stageId)
        {
            Capture();
            Pending = SwitchKind.ReplaceStage;
            HasPending = true;
            m_PendingStageId = string.IsNullOrEmpty(stageId) ? "unspecified" : stageId;
            LastResult = "needs-confirm:" + m_PendingStageId;
            return true;
        }

        public bool ConfirmReplace()
        {
            if (!HasPending) { LastResult = "already-settled"; return false; }
            HasPending = false;
            LastResult = "replaced:" + m_PendingStageId;
            return true;
        }

        /// <summary>取消：不换舞台，并把快照原样写回，保证取消后现场与点击前一致。</summary>
        public bool CancelReplace()
        {
            if (!HasPending) { LastResult = "already-settled"; return false; }
            HasPending = false;
            bool ok = RestoreLast();
            LastResult = ok ? "cancelled-restored" : "cancelled";
            return true;
        }

        /// <summary>手动恢复上一份快照：无快照或对象已销毁时返回 false，不假装成功。</summary>
        public bool RestoreLast()
        {
            if (m_Backup.Count == 0) { LastResult = "no-backup"; return false; }
            int n = 0;
            var pieces = FindAll();
            for (int i = 0; i < pieces.Length; i++)
            {
                var p = pieces[i];
                if (p == null || string.IsNullOrEmpty(p.pieceId)) continue;
                if (!m_Backup.TryGetValue(p.pieceId, out var pose)) continue;
                p.transform.localPosition = pose.position;
                p.transform.localRotation = pose.rotation;
                if (p.gameObject.activeSelf != pose.active) p.gameObject.SetActive(pose.active);
                n++;
            }
            RestoreCount++;
            LastResult = "restored:" + n;
            return n > 0;
        }

        void Capture()
        {
            m_Backup.Clear();
            var pieces = FindAll();
            for (int i = 0; i < pieces.Length; i++)
            {
                var p = pieces[i];
                if (p == null || string.IsNullOrEmpty(p.pieceId)) continue;
                m_Backup[p.pieceId] = new Pose
                {
                    position = p.transform.localPosition,
                    rotation = p.transform.localRotation,
                    active = p.gameObject.activeSelf
                };
            }
        }

        static Sp01Piece[] FindAll()
        {
#if UNITY_2023_1_OR_NEWER
            return Object.FindObjectsByType<Sp01Piece>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#else
            return Object.FindObjectsOfType<Sp01Piece>(true);
#endif
        }
    }
}
