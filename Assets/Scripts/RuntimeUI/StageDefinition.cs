using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>Authoring defaults for a stage. Runtime edits belong to the instantiated project.</summary>
    [CreateAssetMenu(menuName = "ShotField/Stage Definition")]
    public sealed class StageDefinition : ScriptableObject
    {
        [SerializeField] private string stageId;
        [SerializeField, Min(1)] private int version = 1;
        [SerializeField] private string displayName;
        [SerializeField, Range(0.005f, 0.5f)] private float initialPreviewScale = 0.05f;

        public StageReference Reference => new StageReference(stageId, version);
        public string DisplayName => displayName;
        public float InitialPreviewScale => Mathf.Clamp(initialPreviewScale, 0.005f, 0.5f);
    }
}
