// A/B 机位的编辑闭环：改一次 → 能撤销 → 能回读 → 改完立刻判一次主体有没有出画。
//
// 为什么单独一个类：Sp01ShotRig 是纯机位求值器（主文件已 170 行，接近 200 红线），
// 撤销栈又长在 ShotLibrary 上，三者不该互相认识。这里只做编排，不碰求值与落盘细节。
//
// 撤销栈刻意复用 ShotLibrary.UndoStack（容量 10），不新建：
// 它是项目既定实现，容量与挤出语义已由 UndoAutoSaveVerifier 验过。
// 关键约定：进栈的只有被改的那一条（改 B 就只压 B 快照），所以撤 B 不可能动到 A。

using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(-25)]
    [DisallowMultipleComponent]
    public sealed partial class Sp01TakeDirector : MonoBehaviour
    {
        [Tooltip("留空自动找场景里的 Sp01ShotRig")]
        public Sp01ShotRig rig;
        [Tooltip("留空自动找 Stage/SP01Root/Sp01PassportData")]
        public ShotLibrary library;

        [Header("出画判据（与 ShotSubjectInFrame 同口径）")]
        public float safeMin = 0.05f;
        public float safeMax = 0.95f;

        [Tooltip("true = 冷启动用护照 take 覆盖机位参数；false = 以 Sp01ShotRig 上的场景参数为准，护照仅走 Recall 显式召回")]
        public bool restoreTakesOnStart = true;

        public string Active => rig != null ? rig.ActiveCamera : "A";
        public int UndoDepth => library != null ? library.UndoStack.UndoCount : 0;
        public int RedoDepth => library != null ? library.UndoStack.RedoCount : 0;
        public string LastVerdict { get; private set; } = "出画：未判";
        bool m_DirtyA, m_DirtyB;

        public void MarkDirty(string cam) { if (cam == "B") m_DirtyB = true; else if (cam == "A") m_DirtyA = true; }

        void Awake()
        {
            // 统一撤销入口登记：全局流水按发生顺序派活，镜头这一支落到本类。
            EditRouter.ShotUndo = Undo;
            EditRouter.ShotRedo = Redo;

            if (rig == null) rig = FindAnyObjectByType<Sp01ShotRig>();
            if (library == null)
            {
                var go = transform.Find("Sp01PassportData");
                if (go == null)
                {
                    var root = Sp01Root.Instance != null ? Sp01Root.Instance.transform : transform;
                    go = root.Find("Sp01PassportData");
                }
                if (go != null) library = go.GetComponent<ShotLibrary>();
            }
            // 自动保存要能落到 Passports/AutoSave：订阅落盘结果，并在下面把机位登记进库，
            // 否则 TriggerAutoSave 会因为 Latest == null 直接 return。
            if (library != null) library.TrackAutoSave();
        }

        static string CamOf(ShotData s)
        {
            if (s == null) return "A";
            if (s.cameraId == Sp01ShotRig.CameraIdB) return "B";
            if (!string.IsNullOrEmpty(s.shotId) && s.shotId.EndsWith("S02")) return "B";
            return "A";
        }

        public ShotData Snapshot(string cam)
        {
            if (rig == null) return null;
            var traj = rig.CaptureTrajectory(cam);
            if (traj == null) return null;
            return new ShotData
            {
                shotId = cam == "B" ? Sp01ShotRig.ShotIdB : Sp01ShotRig.ShotIdA,
                cameraId = cam == "B" ? Sp01ShotRig.CameraIdB : Sp01ShotRig.CameraIdA,
                trajectory = traj,
                camera = rig.filmCamera != null ? ShotCameraState.FromCamera(rig.filmCamera) : new ShotCameraState()
            };
        }

        bool Apply(ShotData s)
        {
            if (s == null || s.trajectory == null || rig == null) return false;
            // 撤销/重做要回到「改之前停的那一拍」，不是回到轨迹起点：
            // 起点是另一个构图，画面上就是「撤销反而更远」（D-01）。
            // 先取播放头再装轨道——ApplyTrajectory(place:true) 会把播放头重置成 0。
            // 取的是这台机自己停着的那一拍：撤销的不是当前机时，不能拿当前机的播放头去落它。
            string cam = CamOf(s);
            float t = rig.TimeOf(cam);
            return rig.ApplyTrajectory(cam, s.trajectory, false) && rig.Cut(cam, t);
        }

        /// <summary>改一次 B：先压快照，再沿视线推一格（负值拉远），最后判一次出画。</summary>
        public bool Nudge(float dolly, float dFov, float rise = 0f)
        {
            if (rig == null || library == null)
            {
                Debug.LogWarning("[SP01DIR] nudge 失败：rig/library 缺失");
                return false;
            }
            var before = Snapshot("B");
            if (before == null) return false;

            library.RecordUndo(before);
            if (!rig.NudgeB(dolly, dFov, rise)) return false;

            m_DirtyB = true;
            library.UpsertSilent(Snapshot("B"));
            LastVerdict = FrameVerdict();
            Debug.Log($"[SP01DIR] nudge ok undo={UndoDepth} verdict={LastVerdict}");
            return true;
        }

        /// <summary>
        /// 改「当前正在看的那一机」的视场：剪辑台检查器上的视角加减走这里。
        /// 工具条的「改镜头」仍走 Nudge（固定推近 B），两者口径不同：那个是导演的一键动作，
        /// 这个是看着画面微调，画面里是哪一机就改哪一机。
        /// </summary>
        public bool NudgeActive(float dFov)
        {
            if (rig == null || library == null) return false;
            string cam = rig.ActiveCamera;
            var before = Snapshot(cam);
            if (before == null) return false;

            library.RecordUndo(before);
            bool ok = cam == "B" ? rig.NudgeB(0f, dFov) : rig.NudgeA(dFov);
            if (!ok) return false;

            MarkDirty(cam);
            library.UpsertSilent(Snapshot(cam));
            LastVerdict = FrameVerdict();
            Debug.Log($"[SP01DIR] nudgeActive cam={cam} dFov={dFov:F1} undo={UndoDepth} verdict={LastVerdict}");
            return true;
        }

        public bool Undo()
        {
            if (rig == null || library == null) return false;
            var stack = library.UndoStack;
            if (!stack.CanUndo) { LastVerdict = "撤销：无可撤"; return false; }

            // currentState 必须取自「即将被弹出的那一条」所属的机位，不能取 Active。
            // 否则切到 A 再撤销 B 时，压进重做栈的是 A 的快照，重做就成了空操作。
            var peek = stack.PeekUndo();
            var target = stack.Undo(Snapshot(CamOf(peek)));
            if (!Apply(target)) return false;
            MarkDirty(CamOf(target));

            library.UpsertSilent(Snapshot(CamOf(target)));
            LastVerdict = FrameVerdict();
            Debug.Log($"[SP01DIR] undo -> {CamOf(target)} undo={UndoDepth} redo={RedoDepth}");
            return true;
        }

        public bool Redo()
        {
            if (rig == null || library == null) return false;
            var stack = library.UndoStack;
            if (!stack.CanRedo) { LastVerdict = "重做：无可重做"; return false; }

            var peek = stack.PeekRedo();
            var target = stack.Redo(Snapshot(CamOf(peek)));
            if (!Apply(target)) return false;
            MarkDirty(CamOf(target));

            library.UpsertSilent(Snapshot(CamOf(target)));
            LastVerdict = FrameVerdict();
            Debug.Log($"[SP01DIR] redo -> {CamOf(target)} undo={UndoDepth} redo={RedoDepth}");
            return true;
        }

        /// <summary>统一轨道写入入口：快照、压撤销栈、写回并保持当前机位/播放头，然后同步护照库。</summary>
        public bool ApplyDirectorTrajectory(string cam, CameraTrajectory traj, bool preserveView = true)
        {
            if (rig == null || traj == null || traj.Count == 0) return false;
            if (cam != "A" && cam != "B") return false;
            var before = Snapshot(cam);
            string prevCam = rig.ActiveCamera;
            float prevTime = rig.Playhead;
            if (!rig.ApplyTrajectory(cam, traj, false)) return false;
            if (before != null && library != null) library.RecordUndo(before);
            if (!preserveView || prevCam == cam) rig.PlaceAt(cam, prevCam == cam ? prevTime : rig.TimeOf(cam));
            else rig.PlaceAt(prevCam, prevTime);
            MarkDirty(cam);
            if (library != null) library.UpsertSilent(Snapshot(cam));
            LastVerdict = FrameVerdict();
            return true;
        }

        /// <summary>回看某一机：从护照读最新一版，装回轨道并把参数反推回来，再落位。</summary>
        public bool Recall(string cam)
        {
            if (rig == null) return false;
            var dto = rig.LoadShot(cam);
            if (dto == null || dto.cameraTrajectory == null) return false;
            var traj = CameraTrajectory.FromDto(dto.cameraTrajectory);
            if (traj == null || traj.Count == 0) return false;

            // 只摆相机是不够的：那样回看只在画面上生效，参数还是旧的，
            // 下一次「改镜头」会从旧参数上叠，等于把用户刚回看到的那一版又改偏。
            if (!rig.ApplyTrajectory(cam, traj, false)) return false;
            if (!rig.Cut(cam, cam == "B" ? rig.bDuration : 0f)) return false;

            LastVerdict = FrameVerdict();
            return true;
        }

        // ---- 尺度守卫：录制中切换双尺度时的明确策略（任务书 7.3）----
        // 手持拍摄期间的瞬移必须有明确暂停、结束或切镜策略。本工程采用「结束并保存当前镜头」：
        // 影视相机虽与用户视角解耦，但录制中的取景会随舞台尺度整体跳变，继续录只会得到一段
        // 混合尺度、无法回看的轨迹。选「结束」而不是「暂停」，是因为暂停需要恢复点与续录语义，
        // 当前没有对应实现。

        /// <summary>最近一次尺度切换是否触发了自动停录（供反馈行与日志回显）。</summary>
        public static bool LastSwitchAutoStopped { get; private set; }

        /// <summary>尺度切换前调用。录制中则先停录并保存，返回是否发生了自动停录。</summary>
        public static bool OnScaleSwitching()
        {
            LastSwitchAutoStopped = false;

            var root = Sp01Root.Instance;
            if (root == null || root.Recorder == null) return false;
            if (root.Recorder.CurrentState != CameraMotionRecorder.State.Recording) return false;

            bool saved = root.StopTake();
            LastSwitchAutoStopped = true;

            var ch = FindAnyObjectByType<Sp01SpatialChannel>();
            if (ch != null)
                ch.FeedbackText = saved ? "切换：已自动停录并保存" : "切换：已自动停录（保存失败，可重试）";

            Debug.Log($"[SP01DIR] 录制中切换尺度 -> 自动停录 saved={saved}");
            return true;
        }

        // ---- 调机位：按一格就把「当前机位」挪一格，写回同一条轨迹并压撤销 ----
        // 机位数据只有一份（Sp01ShotRig 的 A/B 轨迹）。AI 改它走 ApplyDirectorTrajectory，
        // 用户改它也必须走同一条 —— 否则用户刚挪完，下一次切机位又弹回原处。
        // 三个控制维度各算各的（任务书 §13）：
        //   位置（推拉 / 横移 / 升降）→ 整条轨迹平移；
        //   朝向（左转 / 右转 / 俯仰）→ 每个采样点的朝向绕当前机位转，路径形状不动；
        //   视场（广角 / 长焦）→ 每个采样点的 fov。
        // 时长不在这里改：它在剪辑台检查器里（改时长会重建 B 轨，属于剪辑而不是取景）。
        // 自由朝向：机位默认锁主体（ApplyPlacementTo 每次落位都按主体重瞄）。用户一旦亲手转过机位，
        // 这台机就转成自由朝向，否则转了也白转；「锁主体」一键可以再锁回去。

        /// <summary>每次平移的步长（沙盘基准米）。</summary>
        public const float AdjustStep = 0.05f;
        /// <summary>每次转向的步长（度）。</summary>
        public const float AdjustTurn = 5f;
        /// <summary>每次改视场的步长（度）。</summary>
        public const float AdjustFov = 4f;

        /// <summary>按操作名改一次机位；cam 留空 = 当前机。turnStep 供气泡用更大的转向步长。返回给状态行的一句回执。</summary>
        public string Adjust(string op, string cam = null, float turnStep = AdjustTurn)
        {
            if (rig == null || library == null) return "调机位：机位未就绪";
            if (Sp01ToolRail.Recording) return "调机位：拍摄中，先点停止";
            if (IsReplaying || Sp01ExportBridge.FilmBusy) return "调机位：回看或出片中，先退出";
            string id = string.IsNullOrEmpty(cam) ? rig.ActiveCamera : (cam == "B" ? "B" : "A");
            var film = rig.CameraOf(id);
            if (film == null) return "调机位：无摄影机";
            // 调的不是当前机（点的是另一台机的机身）：先切过去，监视器才会显示正在调的那一台。
            if (rig.filmCamera != film) rig.Cut(id, rig.TimeOf(id));

            if (op == "swap")
            {
                string other = id == "B" ? "A" : "B";
                if (!rig.Cut(other, other == "B" ? rig.bDuration : 0f)) return "换机位：失败";
                LastVerdict = FrameVerdict();
                return $"机位{other} · {LastVerdict}";
            }
            if (op == "lock")
            {
                bool free = rig.ToggleFreeLook(id);
                // 解锁：把轨迹整体对齐到眼前这一帧的朝向（此前是锁主体的，落位朝向与轨迹里存的不同），
                // 否则一点「自由朝向」画面就跳回设计朝向。锁定则相反：落位重新按主体瞄。
                if (free) RebaseToView(id, film);
                rig.PlaceAt(id, rig.TimeOf(id));
                LastVerdict = FrameVerdict();
                return free ? $"机位{id} · 自由朝向（不再自动瞄主体）· {LastVerdict}"
                            : $"机位{id} · 已锁主体 · {LastVerdict}";
            }
            if (op == "reset")
            {
                var def = id == "B" ? rig.DefaultB : rig.DefaultA;
                if (def == null) return "调机位：无默认机位";
                rig.SetFreeLook(id, false);
                if (!ApplyDirectorTrajectory(id, def.Clone(), true)) return "调机位：复位失败";
                return $"机位{id} · 已复位 · {LastVerdict}";
            }

            var traj = rig.CaptureTrajectory(id);
            if (traj == null || traj.Count == 0) return "调机位：无轨迹";

            Quaternion view = film.transform.rotation;
            Vector3 fwd = view * Vector3.forward, right = view * Vector3.right;
            Vector3 move = Vector3.zero;
            float yaw = 0f, pitch = 0f, fov = 0f;
            string what;
            switch (op)
            {
                case "in":     move = fwd * AdjustStep;          what = "推近"; break;
                case "out":    move = -fwd * AdjustStep;         what = "拉远"; break;
                case "left":   move = -right * AdjustStep;       what = "左移"; break;
                case "right":  move = right * AdjustStep;        what = "右移"; break;
                case "up":     move = Vector3.up * AdjustStep;   what = "升高"; break;
                case "down":   move = Vector3.down * AdjustStep; what = "降低"; break;
                case "yawl":   yaw = turnStep;                   what = "左转"; break;
                case "yawr":   yaw = -turnStep;                  what = "右转"; break;
                case "pitchd": pitch = -turnStep;                what = "俯视"; break;
                case "pitchu": pitch = turnStep;                 what = "仰视"; break;
                case "wide":   fov = AdjustFov;                  what = "广角"; break;
                case "tele":   fov = -AdjustFov;                 what = "长焦"; break;
                default: return "调机位：未知操作";
            }

            // 亲手转过机位 → 这台机转自由朝向，否则落位时又被主体拉回去。
            // 第一次转之前机位是锁主体的：轨迹里存的朝向与用户眼前这一帧不同，先对齐再转，
            // 否则「转 5°」实际跳了十几度（2026-12-15 Editor 实测：点两次左转偏航变了 19°）。
            Quaternion rebase = Quaternion.identity;
            if (yaw != 0f || pitch != 0f)
            {
                rig.SetFreeLook(id, true);
                rebase = ViewRebase(traj, film, rig.Playhead);
            }

            // 轨迹存的是「沙盘基准坐标」：世界位移要先换算成基准位移（本地 × BaseScale）。
            var stage = film.transform.parent;
            Vector3 shift = move.sqrMagnitude > 0f
                ? (stage != null ? stage.InverseTransformVector(move) * Sp01ShotRig.BaseScale : move)
                : Vector3.zero;
            for (int i = 0; i < traj.points.Count; i++)
            {
                var p = traj.points[i];
                p.position += shift;
                var baseRot = rebase * p.rotation;
                if (yaw != 0f) baseRot = Quaternion.Euler(0f, yaw, 0f) * baseRot;
                if (pitch != 0f) baseRot = baseRot * Quaternion.Euler(pitch, 0f, 0f);
                p.rotation = baseRot;
                if (fov != 0f) p.fieldOfView = Mathf.Clamp(p.fieldOfView + fov, 12f, 100f);
                traj.points[i] = p;
            }
            if (!ApplyDirectorTrajectory(id, traj, true)) return "调机位：失败";
            Debug.Log($"[SP01DIR] adjust cam={id} op={op} shift={shift.ToString("F3")} yaw={yaw:F0} pitch={pitch:F0} fov={fov:F0} verdict={LastVerdict}");
            return $"机位{id} · {what} · {LastVerdict}";
        }

        /// <summary>当前落位朝向相对「轨迹在播放头处存的那个朝向」的差：锁主体时两者不同。</summary>
        static Quaternion ViewRebase(CameraTrajectory traj, UnityEngine.Camera film, float playhead)
        {
            if (traj == null || traj.Count == 0 || film == null) return Quaternion.identity;
            return film.transform.rotation * Quaternion.Inverse(traj.Evaluate(playhead).rotation);
        }

        /// <summary>把整条轨迹的朝向对齐到眼前这一帧（只改朝向，不动位置与视场），走导演链可撤销。</summary>
        bool RebaseToView(string id, UnityEngine.Camera film)
        {
            var traj = rig.CaptureTrajectory(id);
            if (traj == null || traj.Count == 0) return false;
            Quaternion rebase = ViewRebase(traj, film, rig.Playhead);
            if (Quaternion.Angle(rebase, Quaternion.identity) < 0.05f) return false;
            for (int i = 0; i < traj.points.Count; i++)
            {
                var p = traj.points[i];
                p.rotation = rebase * p.rotation;
                traj.points[i] = p;
            }
            return ApplyDirectorTrajectory(id, traj, true);
        }

        // 冷启动回读（RestoreOnStart）与出画判定（FrameVerdict）在 Sp01TakeDirector.Frame.cs。
    }
}
