// Sp01SpatialChannel 的动作层（partial）：设备上点中 ACT_* 热区后到底发生什么。
//
// 七个按钮对应导演真会做的七件事：
//   拍 / 停 / 回看 / 保存 / 切 A / 切 B / 推近一格（改镜头）/ 撤销
// 其中「推近一格」与「撤销」是本轮新增：改 B 只压 B 的快照进 ShotLibrary.UndoStack，
// 所以撤 B 不会动 A；改完立刻判一次主体出画，把结果写回反馈行。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01SpatialChannel
    {
        Sp01TakeDirector m_Director;

        public Sp01TakeDirector Director
        {
            get
            {
                if (m_Director == null) m_Director = FindAnyObjectByType<Sp01TakeDirector>();
                return m_Director;
            }
        }

        /// <summary>冷启动把 A/B 两条机位从护照读回来，接着上一次继续编。</summary>
        public int RestoreCamerasOnStart()
        {
            var d = Director;
            if (d == null) return 0;
            int n = d.RestoreOnStart();
            if (n > 0) FeedbackText = $"续编：读回 {n}/2 机位";
            return n;
        }

        public bool RetrySave()
        {
            var root = Sp01Root.Instance;
            if (root == null || root.ActiveShot == null) return false;
            string folder = Sp01Root.SaveDirOverride;
            if (string.IsNullOrEmpty(folder)) folder = System.Environment.GetEnvironmentVariable("SHOTFIELD_SAVE_DIR");
            if (string.IsNullOrEmpty(folder)) return false;
            try
            {
                ShotPassportStore.SaveNextRevision(
                    ShotPassportMapper.FromShot(root.ActiveShot, "SC01", null, root.ActiveShot.cameraId), folder);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[SP01CH] retry save failed: {e.GetType().Name}");
                return false;
            }
        }

        public void HandleActionTap(string pieceId)
        {
            var root = Sp01Root.Instance;
            var feed = FindAnyObjectByType<Sp01MonitorFeed>();
            var dir = Director;

            switch (pieceId)
            {
                case "ACT_START":
                    // 主体丢失时不能开录：录下来的只会是空场，导演却以为拍到了。
                    if (dir != null && dir.SubjectLost) { FeedbackText = "开始：主体已丢失，先把演员放回场景"; break; }
                    FeedbackText = root != null && root.StartTake() ? "开始：录制中" : "开始：失败";
                    break;
                case "ACT_STOP":
                    FeedbackText = root != null && root.StopTake() ? "停止：已保存" : "停止：保存失败";
                    break;
                case "ACT_REPLAY":
                    // 回看回的是「当前选中的那一机」，不是固定回 A。
                    if (dir != null && dir.Recall(dir.Active)) FeedbackText = "回看：" + dir.Active + " 已到位";
                    else if (feed != null && feed.Replay(1, 0f)) FeedbackText = "回看：A 已到位";
                    else FeedbackText = "回看：无数据";
                    break;
                case "ACT_SAVE":
                    FeedbackText = dir != null ? dir.SaveBoth() : (RetrySave() ? "保存：已保存" : "保存：失败");
                    break;
                // 监视器切 A/B：换的是同一台影视相机的机位轨迹，不新增渲染目标。
                case "ACT_CUTA":
                    FeedbackText = CutTo("A") ? "机位：A 全景" : "机位：A 失败";
                    break;
                case "ACT_CUTB":
                    FeedbackText = CutTo("B") ? "机位：B 近景" : "机位：B 失败";
                    break;
                // 改一次镜头：B 沿视线推近 0.06m、收 2° 视场（约一档），A 不动。
                case "ACT_NUDGE":
                    FeedbackText = dir != null && dir.Nudge(0.06f, -2f)
                        ? "改镜头：" + dir.LastVerdict
                        : "改镜头：失败";
                    break;
                // 撤销：撤的永远是最后进栈的那一条（改 B 就撤 B），A 不受影响。
                case "ACT_UNDO":
                    if (dir == null) { FeedbackText = "撤销：无导演链"; break; }
                    FeedbackText = dir.Undo()
                        ? $"撤销：剩 {dir.UndoDepth} 步 · {dir.LastVerdict}"
                        : "撤销：无可撤";
                    break;
                // 收放工具条：纯呈现，不动任何业务状态；收起后视野还给创作世界。
                case "ACT_PANEL":
                    var rail = FindAnyObjectByType<Sp01ToolRail>();
                    if (rail == null) { FeedbackText = "工具条：未挂载"; break; }
                    rail.ToggleCollapsed();
                    FeedbackText = rail.Collapsed ? "工具条：已收起" : "工具条：已展开";
                    break;
                // 审片条四项：只驱动审片条自身的播放状态与进度，不写权威项目状态。
                case "ACT_PLAY":
                    var barPlay = FindAnyObjectByType<Sp01ReviewBar>();
                    if (barPlay == null) { FeedbackText = "审片：未挂载"; break; }
                    barPlay.Play();
                    FeedbackText = "审片：播放中";
                    break;
                case "ACT_PAUSE":
                    var barPause = FindAnyObjectByType<Sp01ReviewBar>();
                    if (barPause == null) { FeedbackText = "审片：未挂载"; break; }
                    barPause.Pause();
                    FeedbackText = "审片：已暂停";
                    break;
                case "ACT_SEEK":
                    var barSeek = FindAnyObjectByType<Sp01ReviewBar>();
                    if (barSeek == null) { FeedbackText = "审片：未挂载"; break; }
                    barSeek.Seek(2f);
                    FeedbackText = "审片：跳转 " + barSeek.Time.ToString("F1") + "s";
                    break;
                case "ACT_EXITREVIEW":
                    var host = FindAnyObjectByType<Sp01WorkspaceHost>();
                    if (host == null) { FeedbackText = "审片：未挂载"; break; }
                    host.ExitReview();
                    FeedbackText = "审片：已退出，回到" + host.LastNote;
                    break;
                // 对象上下文层三项：只呈现可见性，不动位置，也不构成第二条运动控制链。
                case "ACT_CTX_ISOLATE":
                    var ctx = FindAnyObjectByType<Sp01ObjectContext>();
                    if (ctx == null || ctx.Bound == null) { FeedbackText = "对象：未选中"; break; }
                    var keep = ctx.Bound;
                    foreach (var pc in FindObjectsByType<Sp01Piece>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        if (pc == null || pc == keep || (pc.pieceId != null && pc.pieceId.StartsWith("ACT_"))) continue;
                        pc.gameObject.SetActive(false);
                    }
                    FeedbackText = "对象：只看 " + keep.pieceId;
                    break;
                case "ACT_CTX_SHOWALL":
                    int shown = 0;
                    foreach (var pc in FindObjectsByType<Sp01Piece>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        if (pc == null || (pc.pieceId != null && pc.pieceId.StartsWith("ACT_"))) continue;
                        if (!pc.gameObject.activeSelf) { pc.gameObject.SetActive(true); shown++; }
                    }
                    FeedbackText = "对象：恢复 " + shown;
                    break;
                case "ACT_CTX_CLOSE":
                    var ctxClose = FindAnyObjectByType<Sp01ObjectContext>();
                    if (ctxClose == null) { FeedbackText = "对象：未挂载"; break; }
                    ctxClose.Close();
                    FeedbackText = "对象：已关闭";
                    break;
                default:
                    FeedbackText = Sp01CommandMap.Route(pieceId);
                    break;
            }
        }

        /// <summary>
        /// 把当前摆放推入权威项目状态（UnifiedProjectState），并推进场景 revision。
        /// 为什么必须走这里：Sp01LayoutStore 只是「落盘副本」，权威状态必须单点，
        /// 否则沙盘、1:1 与历史镜头会各自维护一份位置，出现双轨漂移。
        /// 推 Stage 本地坐标：双尺度只改 Stage 缩放，本地坐标在两种尺度下语义一致。
        /// </summary>
        public int PublishLayout(System.Collections.Generic.IReadOnlyList<Sp01Piece> pieces)
        {
            if (pieces == null || pieces.Count == 0) return 0;
            var state = UnifiedProjectState.Current;
            int n = 0;
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (p == null || string.IsNullOrEmpty(p.pieceId)) continue;
                // ACT_* 是工具条 UI，不是场景道具，不能进权威场景状态。
                if (p.pieceId.StartsWith("ACT_")) continue;
                state.UpsertEntity(p.pieceId, "prop", p.transform.localPosition,
                    Quaternion.Euler(0f, p.transform.localEulerAngles.y, 0f), Vector3.one, p.gameObject.activeSelf);
                n++;
            }
            if (n > 0) state.BumpSceneRevision(null, "sp01-layout-commit");
            return n;
        }

        bool CutTo(string id)
        {
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            if (rig == null) return false;
            // B 的轨迹起点就是 A 的位置，切 B 必须落到轨迹终点才看得出「近景」。
            float t = id == "B" ? rig.bDuration : 0f;
            return rig.Cut(id, t);
        }
    }
}
