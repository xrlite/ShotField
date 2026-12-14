// 设备端预制体清单。
//
// SpatialAdapter 导出器在 Windows 上扫 Resources 目录用的是反斜杠相对路径，而预制体导出器只认
// 以 "Assets/" 开头的路径 → 嵌套 Resources 里的预制体一个都不会被导出（材质不受影响）。
// 导出器会顺着「Resources 资产的依赖」把预制体带出去（依赖路径是正斜杠），所以放一份只含引用的清单，
// 让 UI 方块、芯片垫片这些运行时预制体跟着进包。清单本身不参与运行时逻辑。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed class Sp01DevicePrefabs : ScriptableObject
    {
        [Tooltip("设备端运行时要用、但没有出现在场景依赖里的预制体")]
        public List<GameObject> prefabs = new List<GameObject>();
    }
}
