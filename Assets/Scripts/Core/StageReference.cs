using System;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>Stable identity of the authored stage used by an editable project or a saved shot.</summary>
    [Serializable]
    public sealed class StageReference
    {
        public static StageReference IndoorLiving { get; } = new StageReference("IndoorLiving", 1);
        [SerializeField] private string id;
        [SerializeField] private int version;

        public string Id => id;
        public int Version => version;
        public bool IsValid => !string.IsNullOrWhiteSpace(id) && version > 0;

        public StageReference(string id, int version)
        {
            this.id = id;
            this.version = version;
        }

        public bool Matches(StageReference other) =>
            other != null && version == other.version && string.Equals(id, other.id, StringComparison.Ordinal);
    }
}
