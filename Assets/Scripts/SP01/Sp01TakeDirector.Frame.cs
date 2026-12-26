// Sp01TakeDirector 的取景层（partial）：冷启动回读 + 主体出画判定。
//
// 拆出来的原因：主文件已逼近 200 行红线，而这两块恰好是「一次进出」的边界逻辑，
// 与改镜头/撤销/保存的编排不是同一件事。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01TakeDirector
    {
        /// <summary>冷启动把两条机位读回来：B 先只装轨道，A 最后落位（开机默认看 A 全景）。</summary>
        public int RestoreOnStart()
        {
            if (rig == null) return 0;
            int n = 0;
            // 冷启动用护照 take 盖掉 Sp01ShotRig 上的机位参数，会让导演在 Inspector/场景里改的
            // 起点终点一夜回到旧数据（实测 B 终点被回灌成 (0.34,0.60,-0.57)，画面顶进雨棚）。
            // 需要旧 take 时走 Recall("A"/"B") 显式召回，不再在开机时静默覆盖。
            if (!restoreTakesOnStart)
            {
                // 0.2.4：不拿默认空壳覆盖设计参数，但真实拍过的 Take（含表演关键帧）必须恢复；
                // 否则重启后实拍机位与时长退回默认 3 秒，用户无法继续创作。
                var ra = rig.LoadShot("A", Sp01Sequence.SelectedTakeFor("A"));
                var rb = rig.LoadShot("B", Sp01Sequence.SelectedTakeFor("B"));
                bool hasA = ra != null && ra.cameraTrajectory != null && ra.actorTake != null
                    && ra.actorTake.keyframes != null && ra.actorTake.keyframes.Count > 0;
                bool hasB = rb != null && rb.cameraTrajectory != null && rb.actorTake != null
                    && rb.actorTake.keyframes != null && rb.actorTake.keyframes.Count > 0;
                int restored = 0;
                if (hasB)
                {
                    var recTb = CameraTrajectory.FromDto(rb.cameraTrajectory);
                    if (recTb != null && rig.ApplyTrajectory("B", recTb, false)) { rig.MarkPassportRestored(); restored++; }
                }
                if (hasA)
                {
                    var recTa = CameraTrajectory.FromDto(ra.cameraTrajectory);
                    if (recTa != null && rig.ApplyTrajectory("A", recTa, true)) restored++;
                }
                if (!hasA) rig.Cut("A", 0f);
                LastVerdict = FrameVerdict();
                Debug.Log($"[SP01DIR] restore recorded {restored}/2 (restoreTakesOnStart=false) verdict={LastVerdict}");
                return restored;
            }
            // 0.2.4：冷启动恢复尊重用户在序列里明确选中的 Take（不强行用最新版覆盖选择）。
            var a = rig.LoadShot("A", Sp01Sequence.SelectedTakeFor("A"));
            var b = rig.LoadShot("B", Sp01Sequence.SelectedTakeFor("B"));

            var ta = a != null && a.cameraTrajectory != null ? CameraTrajectory.FromDto(a.cameraTrajectory) : null;
            var tb = b != null && b.cameraTrajectory != null ? CameraTrajectory.FromDto(b.cameraTrajectory) : null;

            if (tb != null && rig.ApplyTrajectory("B", tb, false))
            {
                rig.MarkPassportRestored();
                n++;
            }
            bool placedA = ta != null && rig.ApplyTrajectory("A", ta, true);
            if (placedA) n++;

            // 无护照（或读回失败）时也必须落位：否则影视相机停在场景初始位姿，
            // 设备首帧就是一个没摆过的构图（实测首判「出画：A x=0.36 y=1.22 z=1.11」）。
            // 回退到内置默认 A 轨迹，导演看到的至少是设计机位，而不是场景里随手放的那一台。
            if (!placedA) rig.Cut("A", 0f);

            LastVerdict = FrameVerdict();
            Debug.Log($"[SP01DIR] restore {n}/2 shotA={(a != null)} shotB={(b != null)} placedA={placedA} verdict={LastVerdict}");
            return n;
        }

        /// <summary>自动保存的最近状态，供正式 UI 一句话回显（不弹窗、不抢焦点）。</summary>
        public string AutoSaveStatus => library != null ? library.LastAutoSaveStatus : "自动保存：未接";

        /// <summary>主体是否已丢失（引用为空或物体被停用）。录制入口据此拦截，避免拍到空场。</summary>
        public bool SubjectLost
        {
            get
            {
                var s = rig != null ? rig.lookTarget : null;
                if (s == null)
                {
                    var perf = FindAnyObjectByType<Sp01Performance>();
                    if (perf != null) s = perf.lead;
                }
                return s == null || !s.gameObject.activeInHierarchy;
            }
        }

        /// <summary>
        /// 主体出画判定：复用 Core 的 ShotSubjectInFrame（阈值 0.05/0.95、眼高 1.2m 同口径），
        /// 输入是一份「当前机位 + 一条 framing 约束」的临时镜头，不写盘、不改用户取景。
        /// </summary>
        public string FrameVerdict()
        {
            if (rig == null || rig.filmCamera == null) return "出画：无影视相机";

            // 不锁主体时不能直接判「无主体」：导演恰恰是在自由机位下才最容易把人切头，
            // 这时回退到表演里的主演，判据照样要给答案。
            var subject = rig.lookTarget;
            if (subject == null)
            {
                var perf = FindAnyObjectByType<Sp01Performance>();
                if (perf != null && perf.lead != null) subject = perf.lead;
            }
            if (subject == null) return "出画：无主体";

            // 主体被停用或删除时不能当正常取景判：Transform 还在，位置也还在，
            // 判据会照旧给「在画」，导演以为拍到了，实际拍的是空场（实测 D-02）。
            if (!subject.gameObject.activeInHierarchy)
                return $"出画：主体已丢失（{subject.name} 不在场景中）";

            string cam = Active;
            var shot = new ShotData
            {
                shotId = cam == "B" ? Sp01ShotRig.ShotIdB : Sp01ShotRig.ShotIdA,
                cameraId = cam == "B" ? Sp01ShotRig.CameraIdB : Sp01ShotRig.CameraIdA,
                camera = ShotCameraState.FromCamera(rig.filmCamera),
                savedRevision = 1,
                recordedConstraints = new[]
                {
                    new ConstraintSpec { type = "framing", targetId = subject.name, minX = safeMin, maxX = safeMax }
                }
            };

            bool ok = ShotSubjectInFrame.Evaluate(shot);

            // 同时给屏幕坐标：按主体真实尺度取胸/眼高，避免沙盘微缩人被 1.2m 偏移顶出画外。
            var eye = Sp01ShotRig.AimPointOf(subject, rig.aimHeight);
            var vp = rig.filmCamera.WorldToViewportPoint(eye);
            bool inFrame = vp.z > 0f && vp.x >= safeMin && vp.x <= safeMax && vp.y >= safeMin && vp.y <= safeMax;
            string pos = $"x={vp.x:F2} y={vp.y:F2} z={vp.z:F2}";
            return (ok || inFrame) ? $"在画：{cam} {pos}" : $"出画：{cam} {pos}";
        }
    }
}
