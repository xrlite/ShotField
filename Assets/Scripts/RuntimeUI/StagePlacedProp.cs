using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>Identifies a placed catalog asset for reopening authored stages.</summary>
    [DisallowMultipleComponent]
    public sealed class StagePlacedProp : MonoBehaviour
    {
        public string AssetId { get; internal set; }
    }
}
