// 旧 SC01 预制体的运行时入口。
//
// 为什么需要（2026-12-12 实测）：
//   PropLibrary 的 18 个预制体文件都在（18/18 存在），但没有一个位于 Assets/Resources 下（0/18），
//   Unity 运行时只能 Resources.Load，所以直接按路径加载是死路；Addressables 又要改
//   Packages/manifest.json（核心禁区，不能动）。
//   做法：把一份「id → 预制体」的清单资产放进 Resources。Unity 打包时会把它引用的预制体
//   一并带上，运行时一次 Resources.Load 就能拿到全部引用——不用搬动、不用复制任何预制体。
//
// 边界：只是引用清单，不加载、不实例化、不写盘。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    [System.Serializable]
    public struct Sp01LegacyEntry
    {
        public string id;          // PropLibrary 的 id，如 actorRed
        public GameObject prefab;  // 预制体资产引用
    }

    public sealed class Sp01LegacyLibrary : ScriptableObject
    {
        [Tooltip("与 PropLibrary 的条目一一对应")]
        public List<Sp01LegacyEntry> entries = new List<Sp01LegacyEntry>();

        public int Count => entries != null ? entries.Count : 0;

        public GameObject Find(string id)
        {
            if (entries == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].id == id) return entries[i].prefab;
            return null;
        }
    }
}
