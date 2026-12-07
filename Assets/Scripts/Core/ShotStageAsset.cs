using System;

namespace ShotField.Core
{
    /// <summary>Catalog reference for restoring an instance recorded in the shot snapshot.</summary>
    [Serializable]
    public struct ShotStageAsset
    {
        public string assetId;
        public string entityId;
    }
}
