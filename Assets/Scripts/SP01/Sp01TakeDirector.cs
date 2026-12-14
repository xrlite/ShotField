// A/B 机位的编辑闭环：改一次 → 能撤销 → 能回读 → 改完立刻判一次主体有没有出画。
//
// 为什么单独一个类：Sp01ShotRig 是纯机位求值器（主文件已 170 行，接近 200 红线），
// 撤销栈又长在 ShotLibrary 上，三者不该互相认识。这里只做编排，不碰求值与落盘细节。
//
// 撤销栈刻意复用 ShotLibrary.UndoStack（容量 10），不新建：
// 它是项目既定实现，容量与挤出语义已由 UndoAutoSaveVerifier 验过。
// 关键约定：进栈的只有被改的那一条（改 B 就只压 B 快照），所以撤 B 不可能动到 A。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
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
            string cam = CamOf(s);
            float t = rig.Playhead;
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

            library.UpsertSilent(Snapshot(CamOf(target)));
            LastVerdict = FrameVerdict();
            Debug.Log($"[SP01DIR] redo -> {CamOf(target)} undo={UndoDepth} redo={RedoDepth}");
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

        /// <summary>手动保存：写场景文档 + 仅当某机位被改过或尚无存档时落盘（保留演员表演数据）。</summary>
        public string SaveBoth()
        {
            if (rig == null) return "保存：无 rig";
            try
            {
                if (!Sp01Projects.Home) Sp01ProjectDocument.SaveFromScene();
                var perf = FindAnyObjectByType<Sp01Performance>();
                var take = perf != null && perf.IsReady ? perf.BuildTake() : null;
                bool saveA = m_DirtyA || rig.LoadShot("A") == null;
                bool saveB = m_DirtyB || rig.LoadShot("B") == null;
                string a = saveA ? rig.RecordShot("A", take) : "kept";
                string b = saveB ? rig.RecordShot("B", take) : "kept";
                if (a != null) m_DirtyA = false;
                if (b != null) m_DirtyB = false;
                LastVerdict = FrameVerdict();
                return a != null && b != null ? "保存：场景与镜头已存" : "保存：失败（可重试）";
            }
            catch (System.Exception e)
            {
                LastVerdict = FrameVerdict();
                Debug.LogWarning($"[SP01DIR] save failed: {e.GetType().Name} {e.Message}");
                return "保存：失败（可重试）";
            }
        }

        // 冷启动回读（RestoreOnStart）与出画判定（FrameVerdict）在 Sp01TakeDirector.Frame.cs。
    }
}
