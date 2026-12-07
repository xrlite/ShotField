using System.Collections.Generic;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class TabletopActorBudget
    {
        private sealed class VisibilityState
        {
            public bool OriginalActive;
            public bool ChangedByUs;
        }

        internal bool IsPresentationOnlyActor(GameObject source) =>
            _sandboxMode && _states.TryGetValue(source, out var state) && state.ChangedByUs && !state.OriginalActive;

        private static void SetActive(GameObject go, bool active, VisibilityState state)
        {
            if (go.activeSelf == active) return;
            if (!active && !state.OriginalActive && !state.ChangedByUs) return;
            go.SetActive(active);
            state.ChangedByUs = true;
        }

        private VisibilityState GetState(GameObject go)
        {
            if (_states.TryGetValue(go, out var state)) return state;
            state = new VisibilityState { OriginalActive = go.activeSelf };
            _states.Add(go, state);
            return state;
        }
    }
}
