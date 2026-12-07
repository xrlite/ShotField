using Unity.AI.Navigation;
using UnityEngine;
using ShotField.Core;

namespace ShotField.RuntimeUI
{
    /// <summary>Authored geometry and starting marks used by an editable story case.</summary>
    public sealed class EditableCaseStage : MonoBehaviour
    {
        public string caseId;
        [SerializeField] private StageDefinition definition;
        internal StageDefinition Definition => definition;
        internal StageReference Stage => definition != null && definition.Reference.IsValid
            ? definition.Reference : new StageReference(caseId, 1);
        [TextArea(2, 10)] public string starterScript;
        public Transform fullScale;
        public Transform miniature;
        public Transform[] miniatureWalls;
        public Renderer miniatureFoundation;
        public Vector3[] miniatureWallOutwards;
        public Transform entrance;
        public Transform[] actorMarks;
        public Transform[] cameraMarks;
        public NavMeshSurface navigation;
        internal ActorNavigator[] RuntimeCast { get; set; }
    }
}