// 出片/抓帧时的额外隔离：把 SP01 自己的辅助物藏掉，结束（含异常）按原状态恢复。
//
// 为什么不能只靠 CaptureVisibilityGuard：它只扫 Canvas、LineRenderer 和几个固定 marker 名，
// 而 SP01 的辅助物是两类「名单外」的东西——
//   Stage/Sp01ActionBoard：SpatialAdapterNativeText，没有 Canvas，也没有 Renderer 名可匹配；
//   Stage/SpatialPanel   ：世界空间层级，靠 SetActive 控制，guard 不管它的开关。
// 所以这里用明确引用补齐，不动 Core（Core 那份是别的场景在用的公共件）。
//
// 用法：
//   using (Sp01CaptureIsolation.Hide(filmCamera)) { 抓帧/出片 }

using System;
using System.Collections.Generic;
using UnityEngine;
using ShotField.Core;

namespace ShotField.SP01
{
    public static class Sp01CaptureIsolation
    {
        /// <summary>出片/抓帧期间为 true。自管显隐的面板（剪辑台、素材库、引导卡）每帧会把
        /// 自己的根节点设回可见，光靠 SetActive(false) 会被立刻抵消（2026-12-14 实测成片里
        /// 拍进了剪辑台卡面），所以它们必须认这个标志。</summary>
        public static bool Suppressed { get; private set; }

        // 明确引用，不按名字猜：改名的物件照样藏得住，名单外的物件也不会被误伤。
        static readonly string[] Helpers =
        {
            "Stage/Sp01ActionBoard",
            "Stage/SpatialPanel",
            "Stage/SP01Monitor",
            // 动作回执行挂在场景根（不随 Stage 缩放），出片时同样不能入镜。
            "Sp01Daylight", "Sp01DeliverBar", "Sp01ToolRail", "OnSite_Return", "Sp01StatusLine",
            // 剪辑台与素材库是用户出片时正开着的面板：它们的世界空间卡面会直接进镜头
            // （2026-12-14 实测：剪辑台开着出序列成片，白色卡面占掉右半画面）。
            "Sp01EditDesk", "Sp01AssetPanel", "Sp01CameraBubble", "Sp01StatusLinePlate", "ShotReviewScreen",
            "Sp01NetworkPanel", "Sp01LabPanel", "Sp01AudienceLab", "Sp01AudienceHotspots"
        };

        sealed class Scope : IDisposable
        {
            readonly IDisposable m_Guard;
            readonly List<GameObject> m_Objects = new List<GameObject>();
            readonly List<bool> m_Active = new List<bool>();
            bool m_Disposed;

            public Scope(IDisposable guard)
            {
                m_Guard = guard;
                Suppressed = true;
                for (int i = 0; i < Helpers.Length; i++)
                {
                    var go = GameObject.Find(Helpers[i]);
                    if (go == null) continue;
                    m_Objects.Add(go);
                    m_Active.Add(go.activeSelf);
                    go.SetActive(false);
                }
            }

            public int Hidden => m_Objects.Count;

            public void Dispose()
            {
                if (m_Disposed) return;
                m_Disposed = true;
                Suppressed = false;

                // 先恢复自己的工作区物件，再交还 guard 的 Canvas / 线 / marker。
                for (int i = 0; i < m_Objects.Count; i++)
                    if (m_Objects[i] != null) m_Objects[i].SetActive(m_Active[i]);

                try { m_Guard?.Dispose(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        /// <summary>进入隔离作用域。film 传影视相机，guard 会顺手剔掉 IgnoreRaycast 与 Studio 层。</summary>
        public static IDisposable Hide(Camera film = null)
        {
            var guard = CaptureVisibilityGuard.Begin(film);
            var scope = new Scope(guard);
            Debug.Log($"[SP01ISO] capture hide helpers={scope.Hidden} guard={CaptureVisibilityGuard.IsCapturing}");
            return scope;
        }

        /// <summary>自检用：当前是否还处在隔离中（应为 false）。</summary>
        public static bool AnyHelperHidden()
        {
            for (int i = 0; i < Helpers.Length; i++)
            {
                var go = GameObject.Find(Helpers[i]);
                if (go != null && !go.activeSelf) return true;
            }
            return false;
        }

        /// <summary>自检用：把三个辅助物当前的 activeSelf 打出来，用于「恢复前后一致」比对。</summary>
        public static string Snapshot()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Helpers.Length; i++)
            {
                var go = GameObject.Find(Helpers[i]);
                sb.Append(Helpers[i]).Append('=').Append(go == null ? "missing" : go.activeSelf.ToString()).Append(';');
            }
            return sb.ToString();
        }
    }
}
