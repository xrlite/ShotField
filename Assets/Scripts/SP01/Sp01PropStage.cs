// 道具与舞台底座：读 Core 的道具库 / 舞台预设，并给道具一条自己的撤销栈。
//
// 分栈是硬约定：道具位姿进 PropMoveHistory（ScenePropGrab.History，全场一条），
// 镜头快照进 ShotLibrary.UndoStack，两者互不挪用——混在一起会把对方的可撤历史挤掉
// （PropMoveHistory 的注释也是这个口径）。ShotUndoDepth / PropUndoDepth 两个读数
// 就是分栈的现场证据：动道具时镜头栈不动，反之亦然。
//
// 所有落位都走 PropPlacement.Move（工程唯一写入口），不直接改 transform，
// 这样权威项目状态、场景修订号与沙盘镜像都不会漏。

using System.Text;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01PropStage : MonoBehaviour
    {
        [Tooltip("留空自动找场景里的 Sp01TakeDirector")]
        public Sp01TakeDirector director;

        [Tooltip("默认操作道具；留空 = 场景里第一个普通道具")]
        public string propId = "";

        public string CatalogDigest { get; private set; } = "道具库：未读";
        public string StageDigest { get; private set; } = "舞台预设：未读";
        public string LastNote { get; private set; } = "道具：待命";

        public int PropUndoDepth => ScenePropGrab.History.UndoCount;
        public int PropRedoDepth => ScenePropGrab.History.RedoCount;
        public int ShotUndoDepth => director != null ? director.UndoDepth : 0;

        void Awake()
        {
            // 统一撤销入口登记：道具这一支落到本类，镜头支由 Sp01TakeDirector 登记。
            EditRouter.PropUndo = RecallProp;
            EditRouter.PropRedo = ReapplyProp;

            if (director == null) director = FindAnyObjectByType<Sp01TakeDirector>();
            if (string.IsNullOrEmpty(propId)) propId = AutoPropId();
        }

        /// <summary>读 Core 道具库清单，落成一段人可读的目录文本。</summary>
        public bool ReadCatalog()
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Format("道具库 {0} 件 · {1} 个非空分类 · {2} 件带预制体",
                PropLibrary.Count, PropLibrary.NonEmptyCategoryCount(), PropLibrary.CountWithPrefab()));

            var all = PropLibrary.All;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                sb.AppendLine(string.Format("  {0:00} {1} / {2} · {3}{4}",
                    i + 1, e.id, e.displayName, e.category,
                    string.IsNullOrEmpty(e.prefabPath) ? "（程序生成）" : ""));
            }

            string auto = AutoPropId();
            if (!string.IsNullOrEmpty(auto)) sb.Append("场景内可动道具：").Append(auto);

            CatalogDigest = sb.ToString().TrimEnd('\n');
            if (string.IsNullOrEmpty(propId)) propId = auto;
            return PropLibrary.Count > 0;
        }

        /// <summary>读 Core 舞台预设目录与当前生效项。</summary>
        public bool ReadStage()
        {
            var sb = new StringBuilder();
            var all = StagePresetCatalog.All;
            var cur = StagePresetCatalog.Current;
            if (cur != null)
            {
                sb.AppendLine(string.Format("当前舞台：{0} · {1} · 软边界 {2:F1}m · 环境 {3} · 天空 {4}",
                    cur.presetId, cur.displayName, cur.softBoundaryRadius, cur.environmentMode, cur.skyColor));
            }

            for (int i = 0; i < all.Count; i++)
            {
                var s = all[i];
                sb.AppendLine(string.Format("  {0} / {1} · {2}", s.presetId, s.displayName, s.resourcePath));
            }

            StageDigest = sb.ToString().TrimEnd('\n');
            return all.Count > 0;
        }

        public PropPose PoseOf(string id)
        {
            var marker = ResolveMarker(id);
            if (marker == null) return default;
            return new PropPose(marker.markerId, marker.transform.position, marker.transform.rotation);
        }

        /// <summary>把道具平移一格并压一条道具历史。镜头栈完全不动（分栈）。</summary>
        public bool ShiftProp(string id, Vector3 delta)
        {
            var marker = ResolveMarker(id);
            if (marker == null) { LastNote = "道具：找不到 " + id; return false; }

            var go = marker.gameObject;
            var before = new PropPose(marker.markerId, go.transform.position, go.transform.rotation);
            var after = new PropPose(marker.markerId, before.position + delta, before.rotation);

            PropPlacement.Move(go, after.position, after.rotation, "prop-nudge");
            var record = new PropMoveRecord(before, after);
            if (record.IsMeaningful(0.001f))
            {
                ScenePropGrab.History.Push(record);
                EditHistory.Push(EditKind.Prop);
            }

            LastNote = string.Format("道具 {0} → {1} · 道具栈={2} 镜头栈={3}",
                marker.markerId, after.position.ToString("F3"), PropUndoDepth, ShotUndoDepth);
            return true;
        }

        /// <summary>撤一步道具位姿。只动道具栈，返回 false 表示栈空。</summary>
        public bool RecallProp()
        {
            var record = ScenePropGrab.History.Undo();
            if (record == null) { LastNote = "道具栈：无可撤"; return false; }
            bool ok = PoseTo(record.before, "prop-undo");
            LastNote = string.Format("道具撤销 → {0} {1} · 道具栈={2} 镜头栈={3}",
                record.before.propId, record.before.position.ToString("F3"), PropUndoDepth, ShotUndoDepth);
            return ok;
        }

        /// <summary>重做一步道具位姿。</summary>
        public bool ReapplyProp()
        {
            var record = ScenePropGrab.History.Redo();
            if (record == null) { LastNote = "道具栈：无可重做"; return false; }
            bool ok = PoseTo(record.after, "prop-redo");
            LastNote = string.Format("道具重做 → {0} {1} · 道具栈={2} 镜头栈={3}",
                record.after.propId, record.after.position.ToString("F3"), PropUndoDepth, ShotUndoDepth);
            return ok;
        }

        bool PoseTo(PropPose pose, string reason)
        {
            string id = string.IsNullOrEmpty(pose.propId) ? propId : pose.propId;
            if (id != null && (id.StartsWith("coastal.") || id.StartsWith("atoll.")))
            {
                foreach (var p in FindObjectsByType<Sp01Piece>(FindObjectsInactive.Include))
                {
                    if (p == null || p.pieceId != id) continue;
                    p.transform.SetPositionAndRotation(pose.position, pose.rotation);
                    return true;
                }
                LastNote = "道具：找不到 " + id;
                return false;
            }
            if (id != null && id.StartsWith("user.prop."))
            {
                var target = Sp01EntityRegistry.Resolve(id)?.Anchor;
                if (target && target.TryGetComponent<V5.V5PhysicalPropInteract>(out var physical))
                {
                    physical.CancelHold();
                    target.SetPositionAndRotation(pose.position, pose.rotation);
                    Sp01ProjectDocument.SaveFromScene();
                    return true;
                }
            }
            var marker = ResolveMarker(id);
            if (marker != null) return PropPlacement.Move(marker.gameObject, pose.position, pose.rotation, reason);
            if (!Sp01EntityRegistry.ApplyBasePose(id, Sp01EntityRegistry.ToBase(pose.position), pose.rotation.eulerAngles.y)) return false;
            Sp01ProjectDocument.SaveFromScene();
            return true;
        }

        /// <summary>给 ID 就只认这个 ID（找不到即失败）；没给才退回场景默认道具。</summary>
        SemanticMarker ResolveMarker(string id)
        {
            if (!string.IsNullOrEmpty(id)) return FindAnyway(id);
            string auto = AutoPropId();
            return string.IsNullOrEmpty(auto) ? null : FindAnyway(auto);
        }

        /// <summary>
        /// 先用 Core 的 Find（只认活动对象）；道具在沙盘里可能挂在未铺开的 1:1 片场下，
        /// 这时按 ID 扫一遍含隐藏对象，位姿历史是数据层的事，不要求它在渲染。
        /// </summary>
        static SemanticMarker FindAnyway(string id)
        {
            var m = SemanticMarker.Find(id);
            if (m != null) return m;
            var all = SemanticMarker.All(FindObjectsInactive.Include);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].markerId == id) return all[i];
            }
            return null;
        }

        /// <summary>场景里第一个「不是演员、不是环境」的标记。优先活动对象，其次隐藏待摆的。</summary>
        static string AutoPropId()
        {
            var all = SemanticMarker.All(FindObjectsInactive.Include);
            string hidden = "";
            for (int i = 0; i < all.Length; i++)
            {
                var k = all[i].kind;
                if (k == SemanticMarker.Kind.ActorPrimary || k == SemanticMarker.Kind.ActorSecondary) continue;
                if (k == SemanticMarker.Kind.Environment) continue;
                if (string.IsNullOrEmpty(hidden)) hidden = all[i].markerId;
                if (all[i].gameObject.activeInHierarchy) return all[i].markerId;
            }
            return hidden;
        }
    }
}
