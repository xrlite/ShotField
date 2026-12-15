// 设备端实体登记兜底。
//
// SDK 只在父级 tracker 的 OnTransformChildrenChanged 里登记新子物体，且要求那一刻 SpatialAdapterRuntime.Instance 已存在；
// 早于它建出来的物体、以及建在失活父级下的子物体，都不会再被补登记 —— 材质、网格、原生文字全部同步不到后端，
// 设备上表现为「按钮整块消失 / 卡片空白 / 棋盘格占位」（2026-12-14 v03 模拟器实测）。
// 这里只做两件事：查一个物体是否已登记；没登记就顺着父链找到最高一层未登记的祖先，让 SDK 现在把它连同子树登记掉。
// 边界：只补登记，不改层级、不改业务状态；反射调 SDK 的 internal 入口，签名对不上就静默放弃（只记一条日志）。

using System;
using System.Collections.Generic;
using System.Reflection;
using ByteDance.PICO.SpatialAdapter;
using UnityEngine;

namespace ShotField.SP01
{
    internal static class Sp01DeviceRegister
    {
        static MethodInfo s_HandleCreated;
        static bool s_Probed, s_Reported;

        public static bool IsRegistered(GameObject go)
        {
            if (go == null) return false;
            var t = go.GetComponent<SpatialAdapterGameObjectTracker>();
            return t != null && t.uid != -1;
        }

        /// <summary>物体连同父链都登记后才返回 true；父链上任何一层没登记都会先补登记。</summary>
        public static bool Ensure(GameObject go)
        {
            if (go == null || SpatialAdapterRuntime.Instance == null) return false;
            if (!s_Probed)
            {
                s_Probed = true;
                s_HandleCreated = typeof(SpatialAdapterRuntime).GetMethod("HandleObjectCreated",
                    BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(GameObject) }, null);
            }
            if (s_HandleCreated == null) { Report("HandleObjectCreated not found"); return false; }

            var chain = new List<GameObject>();
            for (var t = go.transform; t != null; t = t.parent)
            {
                // SDK 自己的根节点不归我们登记（它本身就没有 tracker）。
                if (t.GetComponent<SpatialAdapterRuntime>() != null) break;
                chain.Add(t.gameObject);
            }
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                if (IsRegistered(chain[i])) continue;
                try { s_HandleCreated.Invoke(SpatialAdapterRuntime.Instance, new object[] { chain[i] }); }
                catch (Exception e) { Report(e.GetType().Name + " " + e.Message); return false; }
                if (!IsRegistered(chain[i])) return false;
            }
            return true;
        }

        static void Report(string msg)
        {
            if (s_Reported) return;
            s_Reported = true;
            Debug.LogWarning("[SP01REG] " + msg);
        }
    }
}
