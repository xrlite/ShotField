// 设备端材质登记。
//
// SpatialAdapter 后端只认「导出过的材质资产」：渲染器第一次同步时拿材质实例 ID 去后端查资产，
// 查不到就报 INVALID_OBJECT，物体显示成棋盘格占位（2026-12-14 模拟器实测：工具条、审片条、
// 监视器全是占位块）。运行时 new 出来的材质实例没有资产路径，必须自己登记一次。
//
// MapMaterialToAsset 是 SDK 6.3.0 的 internal P/Invoke（没有公开入口），这里用反射调；
// 登记之后 SDK 自带的材质参数跟踪器会按实例 ID 把 _BaseColor 推给后端，颜色就对了。
// 边界：只登记材质，不改渲染状态、不碰业务数据；失败只记一条日志，不阻断界面。

using System;
using System.Collections.Generic;
using System.Reflection;
using ByteDance.PICO.SpatialAdapter;
using UnityEngine;

namespace ShotField.SP01
{
    internal static class Sp01DeviceMaterial
    {
        static MethodInfo s_Map;
        static MethodInfo s_InstanceId;
        static bool s_Probed;
        static bool s_Reported;
        static readonly List<KeyValuePair<Material, Material>> s_Pending = new List<KeyValuePair<Material, Material>>();

        /// <summary>把运行时材质实例挂到基材质资产的导出路径上。返回是否登记成功。</summary>
        public static bool Register(Material instance, Material baseAsset)
        {
            if (!Application.isMobilePlatform || instance == null || baseAsset == null) return false;
            var rt = SpatialAdapterRuntime.Instance;
            if (rt == null || rt.resourceData == null)
            {
                // 运行期早于 SDK 建出来的材质先排队，等它就绪后由 Sp01DeviceBoot 补登记。
                for (int i = 0; i < s_Pending.Count; i++)
                    if (s_Pending[i].Key == instance) return false;
                s_Pending.Add(new KeyValuePair<Material, Material>(instance, baseAsset));
                return false;
            }
            string path = PathOf(rt.resourceData.MaterialLookUps, baseAsset);
            if (string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(baseAsset.name))
            {
                // 运行时从 Resources 加载的材质对象可能与资源表里的引用不是同一个托管包装，按导出文件名兜底匹配。
                var lookups = rt.resourceData.MaterialLookUps;
                string suffix = "/" + baseAsset.name + ".mat.glb";
                if (lookups != null)
                    for (int i = 0; i < lookups.Count; i++)
                    {
                        string p = lookups[i].path ?? "";
                        if (p.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                            || p.EndsWith("\\" + baseAsset.name + ".mat.glb", StringComparison.OrdinalIgnoreCase))
                        { path = p; break; }
                    }
            }
            if (string.IsNullOrEmpty(path) || !EnsureMethod()) return false;
            try
            {
                int id = InstanceIdOf(instance);
                object rc = s_Map.Invoke(null, new object[] { id, BackendPath(path) });
                SyncColorAndRoughness(id, instance);
                if (!s_Reported)
                {
                    s_Reported = true;
                    Debug.Log("[SP01DM] ok " + instance.name + " -> " + path + " rc=" + rc);
                }
                return true;
            }
            catch (Exception e)
            {
                if (!s_Reported)
                {
                    s_Reported = true;
                    Debug.LogWarning("[SP01DM] fail " + e.GetType().Name + " " + e.Message);
                }
                return false;
            }
        }

        /// <summary>运行时按 shader 建的材质（沙盘台面、默认道具等）：按 shader 挑一份导出过的基材质登记。</summary>
        public static bool RegisterRuntime(Material instance)
        {
            if (instance == null) return false;
            bool unlit = instance.shader != null
                && instance.shader.name.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0;
            var baseAsset = Resources.Load<Material>(unlit ? "UI/MonitorUnlit" : "UI/ModelBlockF9E6BC");
            return Register(instance, baseAsset);
        }

        static readonly HashSet<Material> s_AssetLogged = new HashSet<Material>();

        /// <summary>把已导出的材质资产（如预导出 ModelBlock 材质、prefab 自带材质）按它自己的导出路径登记一次。</summary>
        public static bool EnsureAssetMapped(Material asset)
        {
            if (!Application.isMobilePlatform || asset == null) return false;
            bool ok = Register(asset, asset);
            if (s_AssetLogged.Add(asset))
                Debug.Log("[SP01DM] asset " + asset.name + " mapped=" + ok);
            return ok;
        }

        /// <summary>把实例化 prefab 子树里的材质逐个登记到各自的导出路径（运行时 Instantiate 的 prefab 材质后端不会自动解析）。</summary>
        public static int MapHierarchyMaterials(GameObject root)
        {
            if (!Application.isMobilePlatform || root == null) return 0;
            int n = 0;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                var mats = mr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && EnsureAssetMapped(mats[i])) n++;
            }
            return n;
        }

        /// <summary>SDK 就绪后把排队的材质补登记（由 Sp01DeviceBoot 每帧调一次，队列空时几乎零成本）。</summary>
        public static void Retry()
        {
            for (int i = s_Pending.Count - 1; i >= 0; i--)
            {
                var kv = s_Pending[i];
                if (kv.Key == null) { s_Pending.RemoveAt(i); continue; }
                if (Register(kv.Key, kv.Value)) s_Pending.RemoveAt(i);
            }
        }

        public static int PendingCount => s_Pending.Count;

        static void SyncColorAndRoughness(int id, Material instance)
        {
            if (id == 0 || instance == null) return;
            EnsureParamMethods();
            if (s_UpdateColor != null)
            {
                var baseVal = Enum.ToObject(s_UpdateColor.GetParameters()[2].ParameterType, 0); // ColorMaterialParameterType.BASE
                if (instance.HasProperty("_BaseColor"))
                    s_UpdateColor.Invoke(null, new object[] { id, instance.GetColor("_BaseColor").linear, baseVal });
                else if (instance.HasProperty("_Color"))
                    s_UpdateColor.Invoke(null, new object[] { id, instance.GetColor("_Color").linear, baseVal });
            }
            if (s_UpdateFloat != null && instance.HasProperty("_Smoothness"))
            {
                var roughVal = Enum.ToObject(s_UpdateFloat.GetParameters()[2].ParameterType, 4); // FloatMaterialParameterType.ROUGHNESS
                s_UpdateFloat.Invoke(null, new object[] { id, Mathf.Clamp01(1f - instance.GetFloat("_Smoothness")), roughVal });
            }
        }

        static MethodInfo s_UpdateColor, s_UpdateFloat;
        static bool s_ParamProbed;
        static void EnsureParamMethods()
        {
            if (s_ParamProbed) return;
            s_ParamProbed = true;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            s_UpdateColor = typeof(SpatialAdapterRuntime).GetMethod("UpdateColorMaterialParameter", flags);
            s_UpdateFloat = typeof(SpatialAdapterRuntime).GetMethod("UpdateFloatMaterialParameter", flags);
        }

        static string PathOf(List<PathLookUp<Material>> lookups, Material asset)
        {
            if (lookups == null) return null;
            for (int i = 0; i < lookups.Count; i++)
                if (lookups[i].resource == asset) return lookups[i].path;
            return null;
        }

        // 与 SDK 自己的登记口径一致：asset:// + 导出目录里的相对路径。
        static string BackendPath(string path)
            => System.IO.Path.Combine("asset://", path.Replace('\\', '/'));

        static bool EnsureMethod()
        {
            if (s_Probed) return s_Map != null;
            s_Probed = true;
            s_Map = typeof(SpatialAdapterRuntime).GetMethod("MapMaterialToAsset",
                BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(int), typeof(string) }, null);
            if (s_Map == null) Debug.LogWarning("[SP01DM] MapMaterialToAsset not found");
            return s_Map != null;
        }

        // 后端按 SDK 自己的口径（Object.GetInstanceID）认材质；Unity 6000.6 已把它标成过时错误，
        // 直接写会编译不过，所以这里反射取同一个值。
        static int InstanceIdOf(UnityEngine.Object o)
        {
            if (s_InstanceId == null)
                s_InstanceId = typeof(UnityEngine.Object).GetMethod("GetInstanceID",
                    BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            return s_InstanceId != null ? (int)s_InstanceId.Invoke(o, null) : 0;
        }
    }
}
