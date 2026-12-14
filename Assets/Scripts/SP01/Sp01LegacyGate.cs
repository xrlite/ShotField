// SP01 场景门禁（迁移地基，兜底层）。
//
// 老主线的自举体靠 [RuntimeInitializeOnLoadMethod] 无条件创建对象，进任何场景都启动。
// 12-08 19:20 已在 20 个自举体里加了 SpatialSceneGate 早退（正常路径不会再建）。
// 但那是「源头拦」，本类是「结果兜」：只要有漏网的、或别的 AI 新加的自举体没走门禁，
// 进了 SP01 也在这里被收起来，保证首帧是沙盘而不是欢迎面板。
//
// 名单来源：长任务框架 §4.3（10 个已知自举根）。新增自举体请同时加到名单与源头早退。
// 不碰：SpatialCamera / SpatialFlowProbe / MainCamera / Stage（SP01 自己要用的）。
//
// 只在 SP01 场景生效（场景名以 "SP01" 开头）。SC01 分支完全不执行。

using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(-450)]
    [DisallowMultipleComponent]
    public sealed class Sp01LegacyGate : MonoBehaviour
    {
        /// <summary>已知老主线自举根（对象名或组件类型名，比较时忽略方括号）。</summary>
        static readonly string[] k_Legacy =
        {
            "StudioEnvironment", "WelcomeHubOverlay", "PalmMenu", "PalmMenuAutoBinder",
            "WorldOrbBridge", "DirectorCutaway", "DirectorStageBootstrap",
            "ActorContextBubble", "ScaleToggleCapsule", "ExternalScriptReceiver"
        };

        /// <summary>即使名字撞上也不许关的（SP01 自用件）。</summary>
        static readonly string[] k_Keep =
        {
            "SP01Root", "Sp01LegacyGate", "Sp01Root", "SpatialFlowProbe", "ScaleRig",
            "Stage", "SpatialCamera", "MainCamera", "SpatialPanel"
        };

        bool m_Swept;
        int m_Muted;

        /// <summary>本轮收起的老主线对象数（探针用）。</summary>
        public int MutedCount => m_Muted;

        void Awake()
        {
            if (!SpatialSceneGate.IsSpatialScene())
            {
                enabled = false;
                return;
            }
            Sweep("awake");
        }

        // Start 晚于场景内所有 Awake/OnEnable，用来接住「Awake 之后才建」的自举体。
        void Start() => Sweep("start");

        void Sweep(string phase)
        {
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
            int muted = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null || t == transform || t.IsChildOf(transform)) continue;
                if (!IsLegacy(t)) continue;
                if (t.gameObject.activeSelf)
                {
                    t.gameObject.SetActive(false);
                    muted++;
                }
            }
            m_Muted += muted;
            MuteBoardPieces();
            if (!m_Swept || muted > 0)
            {
                Debug.Log($"[SP01GATE] phase={phase} scanned={all.Length} mutedNow={muted} mutedTotal={m_Muted} scene={gameObject.scene.name}");
                m_Swept = true;
            }
        }

        /// <summary>
        /// ActionBoard 的 8 个热区与工具条命令重复，且实测下半排 5 个被路面挡住（射线打到 Wet road），
        /// 上半排 3 个可点中——属于「重复功能入口」，正式版收起来；板面本身（NativeText）保留不动。
        /// </summary>
        void MuteBoardPieces()
        {
            var board = GameObject.Find("Stage/Sp01ActionBoard");
            if (board == null) return;
            for (int i = 0; i < board.transform.childCount; i++)
            {
                var c = board.transform.GetChild(i);
                if (!c.gameObject.activeSelf) continue;
                c.gameObject.SetActive(false);
                m_Muted++;
            }
        }

        static bool IsLegacy(Transform t)
        {
            string n = Normalize(t.name);
            if (InList(k_Keep, n)) return false;
            if (InList(k_Legacy, n)) return true;

            var comps = t.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] == null) continue;
                if (InList(k_Legacy, comps[i].GetType().Name)) return true;
            }
            return false;
        }

        static string Normalize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            return raw.Replace("[", string.Empty).Replace("]", string.Empty).Trim();
        }

        static bool InList(string[] list, string value)
        {
            for (int i = 0; i < list.Length; i++)
                if (string.Equals(list[i], value, System.StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
