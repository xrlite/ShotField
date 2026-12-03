using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 题材 → 沙盘演员可见数（2026-12-01 主理人裁决：**只隐藏，不移动**）。
    /// 为什么不移动：TabletopProxyFollower 每帧 SyncWorldToProxy(actor, proxy)，移代理等于移 1:1 的真实演员，
    /// 而真实演员是幕 2 全程在 1:1 里演的那两个 —— 为沙盘构图改真实站位会把 1:1 的戏一起改掉。
    /// 代价：Space / Cloud / Street 的沙盘上暂时没人（比"六根柱子挡死布景"好，且不动 1:1）。
    /// 实现只走 TabletopActorBudget 已有的 SetActive 路径，不新写任何"scope→位置"赋值。
    /// </summary>
    public sealed partial class TabletopSetComposer
    {
        public const int InteriorActorCount = 6;

        private TabletopActorBudget _actorBudget;
        private int _requestedActorCount = -1;

        public void SetRequestedActorCount(int count)
        {
            _requestedActorCount = count < 0 ? -1 : Mathf.Clamp(count, 0, 6);
            ApplyActorVisibilityForScope(CurrentScope);
        }

        /// <summary>AI 拆解指定人数时按需激活 1–6 名角色；未指定时保持 Interior=6、其余=0。</summary>
        private void ApplyActorVisibilityForScope(TabletopScope scope)
        {
            if (_actorBudget == null) _actorBudget = FindAnyObjectByType<TabletopActorBudget>();
            if (_actorBudget == null) return;
            int target = _requestedActorCount >= 0
                ? _requestedActorCount
                : (scope == TabletopScope.Interior ? InteriorActorCount : 0);
            if (_actorBudget.maxVisibleInTabletop == target)
            {
                // 数值没变也要再 Apply 一次：切回 Interior 时 budget 可能仍停在别处调用留下的状态。
                ApplyTabletopBudget();
                return;
            }
            _actorBudget.maxVisibleInTabletop = target;
            ApplyTabletopBudget();
            Debug.Log($"[ScopeActors] scope={scope} maxVisible={target}");
        }

        /// <summary>回读用：当前预算值与几个关键计数，供断言。</summary>
        private void ApplyTabletopBudget()
        {
            if (_actorBudget.tabletop != null &&
                _actorBudget.tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini)
                _actorBudget.Apply(true);
        }

        public string ActorVisibilityProbe()
        {
            if (_actorBudget == null) _actorBudget = FindAnyObjectByType<TabletopActorBudget>();
            if (_actorBudget == null) return "no-budget";
            int proxyTotal = 0, proxyActive = 0;
            foreach (var f in FindObjectsByType<TabletopProxyFollower>(FindObjectsInactive.Include))
            {
                proxyTotal++;
                if (f != null && f.gameObject.activeSelf) proxyActive++;
            }
            return $"scope={CurrentScope} maxVisible={_actorBudget.maxVisibleInTabletop} " +
                   $"proxyActive={proxyActive}/{proxyTotal}";
        }
    }
}
