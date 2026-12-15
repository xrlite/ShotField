// Sp01WorldTools 的调机位页（partial）。
//
// 为什么单独一页而不是塞进「建景」：机位是导演手里的机器，不是场景里的一个物件。
// 2026-12-15 模拟器实测：设备上沙盘里点不中摄影机、工具条里也没有相机工具，
// 「调整机位」在正式用户界面上根本找不到入口。这里给一条不依赖点选的入口：
// 点「机位A / 机位B」→ 切到那台机 → 工具条九键变成调机位键 → 监视器同时显示这台机的画面。
//
// 页与工作台模式绑定：进机位页 = 开监视器 + 收页眉（页眉的素材库/提案在取景时用不上，
// 留着只会和监视器抢位置）；离开机位页一律还原。

using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01WorldTools
    {
        void SetPage(int p)
        {
            page = p;
            SyncMode();
            Draw();
        }

        /// <summary>机位页与工作台模式同步：进机位页开监视器、收页眉；离开就还原。</summary>
        void SyncMode()
        {
            var host = GetComponent<Sp01WorkspaceHost>();
            if (host == null) return;
            if (page >= 4) host.SetMode(Sp01WorkspaceHost.Mode.Camera);
            else if (host.Current == Sp01WorkspaceHost.Mode.Camera) host.SetMode(Sp01WorkspaceHost.Mode.Scene);
        }

        /// <summary>进「调机位」页。返回 false = 当前不该进（拍摄中、手腕收起、剪辑台开着、回看或出片中）。</summary>
        public bool OpenCameraPage()
        {
            if (Sp01ToolRail.Recording || previousCompact || Sp01Projects.Home) return false;
            if (Sp01Session.Replaying || Sp01ExportBridge.FilmBusy || Sp01CaptureIsolation.Suppressed) return false;
            var desk = FindAnyObjectByType<Sp01EditDesk>();
            if (desk != null && desk.IsOpen) return false;
            SetPage(4);
            return true;
        }

        /// <summary>调机位键分派：换页只换页，其余每按一次改当前机位一格（走导演链，可撤销）。</summary>
        string CameraOp(string op)
        {
            if (op == "cammore") { SetPage(5); return "调机位 · 更多（" + CamName() + "）"; }
            if (op == "camback") { SetPage(4); return "调机位（" + CamName() + "）"; }
            var director = FindAnyObjectByType<Sp01TakeDirector>();
            string note = director != null ? director.Adjust(op.Substring(3)) : "调机位：未就绪";
            Draw();   // 「锁主体 / 自由朝向」的标签要跟着状态翻
            return note;
        }

        static string CamName()
        {
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            return "机位" + (rig != null ? rig.ActiveCamera : "A");
        }
    }
}
