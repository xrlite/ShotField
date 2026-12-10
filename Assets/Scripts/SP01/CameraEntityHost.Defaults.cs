// CameraEntityHost 的默认机位（partial）：让场景零配置也能有一台能用的 A 机。
//
// 为什么单独一个文件：
//   主机位逻辑已经贴着 200 行红线，默认数据是纯配置、不参与运行逻辑，拆开两边都清楚。
//   默认值只是「开机能看见画面」的兜底，真实机位一律从数据/护照来，别在这里堆业务。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class CameraEntityHost
    {
        /// <summary>A 机默认：沙盘基准 (0,1.18,-1.08)，52° 视角，锁主体瞄胸口。</summary>
        CameraEntity DefaultA()
        {
            var e = new CameraEntity { id = "CAM_A", displayName = "A 机 · 全景" };
            e.position.AddKey(0f, new Vector3(0f, 1.18f, -1.08f), 52f);
            // 景别以位置轨里的 fov 为准；lens 只在没有轨时兜底，别在这里写焦距覆盖它。
            e.lens.fieldOfView = 52f;
            e.aim = new CameraAimTrack
            {
                mode = CameraAimMode.LookAtSubject,
                aimHeight = 1.2f,
                fixedRotation = Quaternion.LookRotation(Vector3.forward, Vector3.up)
            };
            return e;
        }
    }
}
