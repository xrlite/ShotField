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
            var dir = Director;
            switch (pieceId)
            {
                case "ACT_START":
                    // 主体丢失时不能开录：示例场景下拍空场要拦；空白自由场景允许只拍景物或空镜。
                    if (Sp01Projects.Example && dir != null && dir.SubjectLost) { FeedbackText = "开始：主体已丢失，先把演员放回场景"; break; }
                    // 回看还开着就开拍：先把回看收掉（演员回原位），否则录制起点落在末帧姿态上。
                    if (dir != null && dir.IsReplaying) dir.StopPlayback();
                    FeedbackText = root != null && root.StartTake() ? "开始：录制中" : "开始：失败";
                    break;
                case "ACT_STOP":
                    FeedbackText = root != null && root.StopTake() ? "停止：已保存" : "停止：保存失败";
                    break;
                case "ACT_REPLAY":
                    // 回看 = 把这一条真的演一遍（进审片布局、监视器里逐帧回放、播放条走进度）。
                    // 旧实现只把机位摆到存档起点，画面毫无变化，用户以为按钮坏了。
                    if (dir == null) { FeedbackText = "回看：无导演链"; break; }
                    if (dir.IsReplaying) { dir.StopPlayback(); FeedbackText = "回看：已停止"; break; }
                    FeedbackText = dir.PlayBack(dir.Active)
                        ? "回看：" + dir.Active + (dir.LastReplayTake > 0 ? " 第" + (dir.LastReplayTake + 1) + "条 r" + dir.LastReplayRevision : "") + " 播放中"
                        : "回看：无数据（先拍一条）";
                    break;
                case "ACT_SAVE":
                    FeedbackText = dir != null ? dir.SaveBoth() : (RetrySave() ? "保存：已保存" : "保存：失败");
                    break;
                // 监视器切 A/B：换的是同一台影视相机的机位轨迹，不新增渲染目标。
                // 切完直接进调机位页 —— 用户点机位键的下一个动作一定是调它（2026-12-15 实测：切完没有下一步可走）。
                case "ACT_CUTA":
                    FeedbackText = CutTo("A") ? Tune("A") : "机位：A 失败";
                    break;
                case "ACT_CUTB":
                    FeedbackText = CutTo("B") ? Tune("B") : "机位：B 失败";
                    break;
                // 改一次镜头：B 沿视线推近 0.06m、收 2° 视场（约一档），A 不动。
                case "ACT_NUDGE":
                    FeedbackText = dir != null && dir.Nudge(0.06f, -2f)
                        ? "改镜头：" + dir.LastVerdict
                        : "改镜头：失败";
                    break;
                // 撤销：走统一流水，最后一步是改镜头就撤镜头，是摆道具就撤道具。
                case "ACT_UNDO":
                    if (dir == null) { FeedbackText = "撤销：无导演链"; break; }
                    FeedbackText = EditRouter.Undo()
                        ? $"撤销：剩 {EditHistory.UndoCount} 步 · {dir.LastVerdict}"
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
                    // 点进度轨 = 定位到点的那一处；拿不到命中点时退回「向后跳 2 秒」。
                    bool located = barSeek.SeekAt(LastTapPoint);
                    if (!located) barSeek.Seek(2f);
                    FeedbackText = (located ? "审片：定位 " : "审片：跳转 ") + barSeek.Time.ToString("F1") + "s";
                    break;
                case "ACT_EXITREVIEW":
                    var host = FindAnyObjectByType<Sp01WorkspaceHost>();
                    if (host == null) { FeedbackText = "审片：未挂载"; break; }
                    // 退出审片即结束回看：演员回原位，播放头归零，不然回到沙盘还停在末帧姿态。
                    if (dir != null && dir.IsReplaying) dir.StopPlayback();
                    host.ExitReview();
                    FeedbackText = "审片：已退出，回到" + host.LastNote;
                    break;
                case "ACT_MON_TOGGLE":
                    // 审片条上的监视器开关：卡上的「收起」按掉之后，审片时原来没有任何办法再叫回来。
                    var hostMon = FindAnyObjectByType<Sp01WorkspaceHost>();
                    if (hostMon == null || hostMon.Monitor == null) { FeedbackText = "监视器：未挂载"; break; }
                    bool monOpen = !hostMon.Monitor.IsOpen;
                    hostMon.Monitor.SetOpen(monOpen);
                    if (monOpen) Sp01MonitorStill.Apply(hostMon.Monitor.ContentRoot);
                    FeedbackText = monOpen ? "监视器：已打开" : "监视器：已收起";
                    break;
                // 对象上下文层三项：只呈现可见性，不动位置，也不构成第二条运动控制链。
                case "ACT_CTX_ISOLATE":
                    var ctx = FindAnyObjectByType<Sp01ObjectContext>();
                    if (ctx == null || ctx.Bound == null) { FeedbackText = "对象：未选中"; break; }
                    var keep = ctx.Bound;
                    foreach (var pc in FindObjectsByType<Sp01Piece>(FindObjectsInactive.Include))
                    {
                        if (pc == null || pc == keep || (pc.pieceId != null && pc.pieceId.StartsWith("ACT_"))) continue;
                        pc.gameObject.SetActive(false);
                    }
                    FeedbackText = "对象：只看 " + keep.pieceId;
                    break;
                case "ACT_CTX_SHOWALL":
                    int shown = 0;
                    foreach (var pc in FindObjectsByType<Sp01Piece>(FindObjectsInactive.Include))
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
                // 人类创作权保护：把选中的对象/机位锁给导演自己，AI 的写入一律被拦。
                // 锁写在 HarnessState 的宿主锁里（静态），任何执行器实例都要认，模型无权解锁。
                case "ACT_CTX_LOCK":
                    var ctxLock = FindAnyObjectByType<Sp01ObjectContext>();
                    if (ctxLock == null || ctxLock.Bound == null) { FeedbackText = "锁定：先选中一个对象"; break; }
                    string lockId = ctxLock.Bound.pieceId;
                    if (string.IsNullOrEmpty(lockId)) { FeedbackText = "锁定：对象没有 id"; break; }
                    bool isCam = ctxLock.Bound.GetComponent<Sp01CameraItem>() != null || lockId.StartsWith("CAM");
                    bool nowLocked;
                    if (isCam)
                    {
                        nowLocked = !Harness.HarnessState.IsHostCameraLocked(lockId);
                        Harness.HarnessState.SetHostCameraLock(lockId, nowLocked);
                        // AI 的 camera.set_trajectory 用的是 "A"/"B" 口径，不是 pieceId，两边都要盖住。
                        var rigLock = FindAnyObjectByType<Sp01ShotRig>();
                        var camOfBound = ctxLock.Bound.GetComponentInChildren<UnityEngine.Camera>(true);
                        string ab = rigLock == null || camOfBound == null ? null
                            : (rigLock.cameraB == camOfBound ? "B" : (rigLock.cameraA == camOfBound ? "A" : null));
                        if (ab != null) Harness.HarnessState.SetHostCameraLock(ab, nowLocked);
                    }
                    else
                    {
                        nowLocked = !Harness.HarnessState.IsHostEntityLocked(lockId);
                        Harness.HarnessState.SetHostEntityLock(lockId, nowLocked);
                    }
                    FeedbackText = nowLocked ? "锁定：已锁，AI 不可改" : "锁定：已解锁";
                    break;
                // 镜头级可见性：把选中对象标成「不进这个镜头」。只改正式摄影机的渲染归属，
                // 观察相机照常可见、碰撞与导航一律不动（Physical 可见性不变）。
                case "ACT_SHOT_HIDE":
                    var cutHide = FindAnyObjectByType<Sp01Cutaway>();
                    var ctxHide = FindAnyObjectByType<Sp01ObjectContext>();
                    var tgt = ctxHide != null ? ctxHide.Bound : null;
                    if (cutHide == null || tgt == null) { FeedbackText = "镜头：未选中对象"; break; }
                    var hideGo = tgt.gameObject;
                    var next = new System.Collections.Generic.List<GameObject>(cutHide.shotHiddenObjects);
                    bool wasHidden = next.Contains(hideGo);
                    if (wasHidden) next.Remove(hideGo); else next.Add(hideGo);
                    cutHide.SetShotHiddenObjects(next);
                    var bridge = FindAnyObjectByType<Sp01ExportBridge>();
                    if (bridge != null) cutHide.ApplyShotMask(bridge.FilmCamera);
                    FeedbackText = wasHidden
                        ? "镜头：" + hideGo.name + " 恢复进镜头"
                        : "镜头：" + hideGo.name + " 不进这个镜头";
                    break;
                // 上下文属性区：灯只改灯，机位只改视场，都不碰项目权威状态。
                case "ACT_LIGHT_TOGGLE":
                    var lamp = BoundLight();
                    if (lamp == null) { FeedbackText = "灯：未选中灯具"; break; }
                    lamp.enabled = !lamp.enabled;
                    FeedbackText = "灯：" + lamp.name + (lamp.enabled ? " 开" : " 关");
                    break;
                case "ACT_LIGHT_BRIGHT":
                    var dim = BoundLight();
                    if (dim == null) { FeedbackText = "灯：未选中灯具"; break; }
                    RememberBase(dim);
                    dim.intensity = dim.intensity >= 6f ? 0.8f : dim.intensity + 0.8f;
                    FeedbackText = "亮度：" + dim.name + " " + dim.intensity.ToString("F2");
                    break;
                // 精确复位：回到第一次被调光前的强度（不是步进回绕），面板上有一枚「亮度复位」。
                case "ACT_LIGHT_RESET":
                    var rl = BoundLight();
                    if (rl == null) { FeedbackText = "灯：未选中灯具"; break; }
                    if (s_LightBase.TryGetValue(rl, out float baseI))
                    {
                        rl.intensity = baseI;
                        FeedbackText = "亮度：复位 " + rl.name + " " + baseI.ToString("F2");
                    }
                    else { RememberBase(rl); FeedbackText = "亮度：未改动，已是 " + rl.intensity.ToString("F2"); }
                    break;
                case "ACT_COASTAL_LIGHT":
                    FeedbackText = V5.V5CoastalIslandCase.RouteCommand("light"); break;
                case "ACT_COASTAL_DUSK":
                    FeedbackText = V5.V5CoastalIslandCase.RouteCommand("dusk"); break;
                case "ACT_FOV_CYCLE":
                    var camRig = FindAnyObjectByType<Sp01ShotRig>();
                    if (camRig == null || camRig.filmCamera == null) { FeedbackText = "焦距：无机位"; break; }
                    float f = camRig.filmCamera.fieldOfView;
                    camRig.filmCamera.fieldOfView = f < 34f ? 40f : f < 46f ? 52f : f < 58f ? 65f : 28f;
                    FeedbackText = "焦距：FOV " + camRig.filmCamera.fieldOfView.ToString("F0") + "°";
                    break;
                default:
                    FeedbackText = Sp01CommandMap.Route(pieceId);
                    break;
            }
            Sp01GuideCard.NotifyCommand(pieceId);
        }
        static readonly System.Collections.Generic.Dictionary<Light, float> s_LightBase =
            new System.Collections.Generic.Dictionary<Light, float>();

        static void RememberBase(Light l)
        {
            if (l == null || s_LightBase.ContainsKey(l)) return;
            s_LightBase[l] = l.intensity;
        }
        Light BoundLight()
        {
            var ctx = FindAnyObjectByType<Sp01ObjectContext>();
            if (ctx == null || ctx.Bound == null) return null;
            return ctx.Bound.GetComponentInParent<Light>();
        }
        bool CutTo(string id)
        {
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            if (rig == null) return false;
            // B 的轨迹起点就是 A 的位置，切 B 必须落到轨迹终点才看得出「近景」。
            float t = id == "B" ? rig.bDuration : 0f;
            return rig.Cut(id, t);
        }
        /// <summary>切到某台机之后进调机位页；进不去（手腕收起等）就只报切机位成功。</summary>
        static string Tune(string id)
        {
            var tools = FindAnyObjectByType<Sp01WorldTools>();
            if (tools == null || !tools.OpenCameraPage()) return "机位：" + id;
            return "机位" + id + " · 下方九键调机位，监视器显示它的画面";
        }
    }
}
