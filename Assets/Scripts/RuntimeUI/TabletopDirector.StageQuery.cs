using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public partial class TabletopDirector
    {
        private TabletopActorBudget _stageQueryActorBudget;

        internal StageReference StageForQueries => CaseStage != null ? CaseStage.Stage : StageReference.IndoorLiving;

        internal bool IsSnapshotEntity(SemanticMarker marker)
        {
            var node = marker.transform;
            if (tabletopProxyRoot != null && node.IsChildOf(tabletopProxyRoot)) return false;
            if (node.GetComponentInParent<GhostPreviewMarker>(true) != null) return false;
            return CaseStage != null ? IsInCase(node) : node.GetComponentInParent<EditableCaseStage>(true) == null;
        }

        internal bool IsAuthorityFor(SemanticMarker marker)
        {
            var node = marker.transform;
            if (!IsSnapshotEntity(marker)) return false;
            if (_stageQueryActorBudget == null) _stageQueryActorBudget = GetComponent<TabletopActorBudget>();
            bool projecting = currentMode == ScaleMode.TabletopMini &&
                tabletopProxyRoot != null && tabletopProxyRoot.gameObject.activeInHierarchy;
            for (var ancestor = node; ancestor != null; ancestor = ancestor.parent)
            {
                if (_stageQueryActorBudget != null && _stageQueryActorBudget.IsPresentationOnlyActor(ancestor.gameObject))
                    return false;
                if (ancestor.gameObject.activeSelf) continue;
                if (!projecting) return false;
                // Full-scale presentation is hidden in the miniature view. An individually disabled entity
                // remains disabled unless it is one of the roots whose visibility the view owns.
                if (ancestor == sceneRoot1to1) continue;
                if (!_stageRootStates.TryGetValue(ancestor.gameObject, out bool wasActive) || !wasActive)
                    return false;
            }
            return true;
        }

        private bool IsInCase(Transform node)
        {
            if (CaseStage.fullScale != null && node.IsChildOf(CaseStage.fullScale)) return true;
            if (CaseStage.RuntimeCast != null)
                foreach (var actor in CaseStage.RuntimeCast)
                    if (actor != null && node.IsChildOf(actor.transform)) return true;
            return false;
        }
    }
}
