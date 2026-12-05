using System.Collections.Generic;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 沙盘演员预算：代理按演员匹配；仅恢复本类改动过的 actor/proxy activeSelf。
    /// </summary>
    [DefaultExecutionOrder(-300)]
    public sealed partial class TabletopActorBudget : MonoBehaviour
    {
        [Header("绑定")]
        public TabletopDirector tabletop;

        [Header("预算")]
        [Tooltip("沙盘模式下最多同时显示的演员数，含当前选中演员。默认 6 = 现有六具预演演员全保留。")]
        [Range(0, 8)] public int maxVisibleInTabletop = 6;

        [Tooltip("是否把当前选中演员无条件保留在沙盘里。")]
        public bool alwaysKeepSelected = true;

        private readonly List<ActorNavigator> _actors = new List<ActorNavigator>();
        private readonly List<TabletopProxyFollower> _proxies = new List<TabletopProxyFollower>();
        private readonly List<ActorNavigator> _keepList = new List<ActorNavigator>();
        private readonly Dictionary<GameObject, VisibilityState> _states = new Dictionary<GameObject, VisibilityState>();
        private ActorNavigator _selected;
        private TabletopDirector.ScaleMode _lastMode;
        private bool _hasApplied;
        private bool _applying;
        private bool _budgetDirty;
        private bool _sandboxMode; // 沙盘模式：1:1 根关着是正常的，IsEligible 不看父级

        private void OnEnable()
        {
            if (tabletop == null) tabletop = FindAnyObjectByType<TabletopDirector>();
            ActorSelection.Changed += OnSelectionChanged;
            if (tabletop == null) return;
            _lastMode = tabletop.currentMode;
            _hasApplied = true;
            Apply(_lastMode == TabletopDirector.ScaleMode.TabletopMini);
        }

        private void OnDisable()
        {
            ActorSelection.Changed -= OnSelectionChanged;
            RestoreAll();
        }

        private void Update()
        {
            if (tabletop == null) return;
            if (_hasApplied && tabletop.currentMode == _lastMode)
            {
                if (!_budgetDirty) return;
                _budgetDirty = false;
                ApplyBudget();
                return;
            }
            _lastMode = tabletop.currentMode;
            _hasApplied = true;
            Apply(_lastMode == TabletopDirector.ScaleMode.TabletopMini);
        }

        private void OnSelectionChanged(ActorNavigator _)
        {
            // SetActive 会同步触发演员 OnDisable/Unregister；不要在同一调用栈里再次改显隐，
            // 否则 Unity 会报 “GameObject is already being activated or deactivated”。
            if (!_applying && isActiveAndEnabled && tabletop != null &&
                tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini)
                _budgetDirty = true;
        }

        /// <summary>按目标模式调整演员显隐。可重复调用，结果一致。</summary>
        public void Apply(bool tabletopMode)
        {
            _sandboxMode = tabletopMode;
            if (tabletopMode) { ApplyBudget(); return; }
            RestoreAll();
            var stage = tabletop != null ? tabletop.CaseStage : null;
            if (stage == null || stage.RuntimeCast == null) return;
            foreach (var actor in tabletop.sceneRoot1to1.GetComponentsInChildren<ActorNavigator>(true))
                actor.gameObject.SetActive(System.Array.IndexOf(stage.RuntimeCast, actor) >= 0);
        }

        private void ApplyBudget()
        {
            if (_applying) return;
            _applying = true;
            try
            {
                CollectScene();
                BuildKeepList();
                foreach (var nav in _actors) ApplyActor(nav);
                foreach (var follower in _proxies) ApplyProxy(follower);
            }
            finally
            {
                _applying = false;
            }
        }

        private void CollectScene()
        {
            _actors.Clear();
            _proxies.Clear();
            foreach (var nav in FindObjectsByType<ActorNavigator>(FindObjectsInactive.Include)) AddActor(nav);
            var followers = FindObjectsByType<TabletopProxyFollower>(FindObjectsInactive.Include);
            foreach (var follower in followers)
            {
                if (follower == null) continue;
                _proxies.Add(follower);
                if (follower.actor != null) AddActor(follower.actor.GetComponent<ActorNavigator>());
            }
        }

        private void AddActor(ActorNavigator nav)
        {
            if (nav != null && !_actors.Contains(nav)) _actors.Add(nav);
        }

        private void BuildKeepList()
        {
            _keepList.Clear();
            var stage = tabletop != null ? tabletop.CaseStage : null;
            if (stage != null && stage.RuntimeCast != null)
            {
                _keepList.AddRange(stage.RuntimeCast);
                return;
            }
            int keep = Mathf.Max(0, maxVisibleInTabletop);
            _selected = alwaysKeepSelected ? ActorSelection.Current : null;
            // 空台面不额外保留当前选中的演员。
            if (_selected != null && keep > 0 && _proxies.Exists(p => p != null && p.actor == _selected.transform))
                _keepList.Add(_selected);

            foreach (var proxy in _proxies)
            {
                var nav = proxy != null && proxy.actor != null ? proxy.actor.GetComponent<ActorNavigator>() : null;
                if (nav == null || _keepList.Count >= keep || _keepList.Contains(nav)) continue;
                if (IsEligible(nav.gameObject, GetState(nav.gameObject))) _keepList.Add(nav);
            }
        }

        private void ApplyActor(ActorNavigator nav)
        {
            if (nav == null) return;
            var state = GetState(nav.gameObject);
            bool keep = _keepList.Contains(nav);
            bool show = keep && (nav == _selected || IsEligible(nav.gameObject, state));
            SetActive(nav.gameObject, show, state);
        }

        private void ApplyProxy(TabletopProxyFollower follower)
        {
            if (follower == null) return;
            var state = GetState(follower.gameObject);
            bool keep = false;
            bool selected = false;
            foreach (var nav in _keepList)
            {
                if (nav == null || follower.actor != nav.transform) continue;
                keep = true;
                selected = nav == _selected;
                break;
            }
            bool show = keep && (selected || IsEligible(follower.gameObject, state));
            SetActive(follower.gameObject, show, state);
        }

        private bool IsEligible(GameObject go, VisibilityState state)
        {
            // 沙盘模式：代理可独立于 1:1 演员的激活状态显示（用户要求 6 个全可见）。
            // 1:1 模式仍走严格判定，Apply(false) 会 RestoreAll 还原成原始 2 个 active，Gate2 不受影响。
            if (_sandboxMode) return true;
            if (!state.OriginalActive || (!state.ChangedByUs && !go.activeSelf)) return false;
            var parent = go.transform.parent;
            return parent == null || parent.gameObject.activeInHierarchy;
        }

        private void RestoreAll()
        {
            if (_applying) return;
            _applying = true;
            try
            {
                foreach (var pair in _states)
                {
                    if (pair.Key != null && pair.Value.ChangedByUs)
                        pair.Key.SetActive(pair.Value.OriginalActive);
                }
                _states.Clear();
                _selected = null;
            }
            finally
            {
                _applying = false;
            }
        }
    }
}
