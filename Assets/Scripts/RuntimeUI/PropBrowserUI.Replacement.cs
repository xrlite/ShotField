using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public partial class PropBrowserUI
    {
        internal bool TryReplaceProp(StagePlacedProp original, string assetId, out GameObject placed, out string message)
        {
            placed = null;
            var table = FindAnyObjectByType<TabletopDirector>();
            var marker = original != null ? original.GetComponent<SemanticMarker>() : null;
            if (table == null || marker == null || !table.IsAuthorityFor(marker))
            {
                message = "请选择当前舞台里的道具";
                return false;
            }
            if (original.AssetId == assetId)
            {
                message = "请选择不同的道具";
                return false;
            }
            var source = original.gameObject;
            var pose = original.transform;
            placed = CreateProp(assetId, pose.position, rotation: pose.rotation, reason: "prop-replace");
            if (placed == null)
            {
                message = "这个道具当前不可用";
                return false;
            }

            // The previous entity remains addressable by saved shots.
            source.SetActive(false);
            if (source.TryGetComponent<PropDualScale>(out var projection) && projection.Proxy != null)
                projection.Proxy.gameObject.SetActive(false);
            UnifiedProjectState.Current.UpsertEntity(PropPlacement.EntityIdOf(source), "prop",
                pose.position, pose.rotation, pose.localScale, active: false);
            try { OnPropSpawned?.Invoke(placed); }
            catch (System.Exception error) { Debug.LogWarning("[Stage] " + error.Message); }
            message = "道具已替换，保留原摆位";
            return true;
        }
    }
}
