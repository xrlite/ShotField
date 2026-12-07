using System;
using UnityEngine;

namespace ShotField.Core
{
    public enum StageEntityType { Unspecified, Actor, Prop, Environment, Camera, Light, Vehicle }
    public enum StageMotionType { Unspecified, Static, GroundNavigation, FreeSpace, AuthoredPath }

    [Flags]
    public enum StageRoleFlags { None = 0, Performer = 1, Placeable = 2, Surface = 4, Obstacle = 8, StoryProp = 16 }

    public readonly struct StageSemanticInfo
    {
        public readonly StageEntityType Type;
        public readonly StageRoleFlags Roles;
        public readonly StageMotionType Motion;
        public readonly string[] Tags;

        public StageSemanticInfo(StageEntityType type, StageRoleFlags roles, StageMotionType motion, string[] tags)
        {
            Type = type;
            Roles = roles;
            Motion = motion;
            Tags = tags;
        }
    }

    /// <summary>An entity's type, additive capabilities, director tags and movement model.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SemanticMarker))]
    public sealed class StageSemanticProfile : MonoBehaviour
    {
        [SerializeField] private StageEntityType entityType;
        [SerializeField] private StageRoleFlags roles;
        [SerializeField] private StageMotionType motionType;
        [SerializeField] private string[] narrativeTags = Array.Empty<string>();

        public static StageSemanticInfo Describe(SemanticMarker marker, StageReference stage)
        {
            var legacy = LegacySemantics(marker, stage);
            if (!marker.TryGetComponent<StageSemanticProfile>(out var profile) || !profile.enabled) return legacy;
            return new StageSemanticInfo(
                profile.entityType != StageEntityType.Unspecified ? profile.entityType : legacy.Type,
                legacy.Roles | profile.roles,
                profile.motionType != StageMotionType.Unspecified ? profile.motionType : legacy.Motion,
                (string[])(profile.narrativeTags ?? Array.Empty<string>()).Clone());
        }

        private static StageSemanticInfo LegacySemantics(SemanticMarker marker, StageReference stage)
        {
            var tags = Array.Empty<string>();
            if (marker.kind == SemanticMarker.Kind.ActorPrimary || marker.kind == SemanticMarker.Kind.ActorSecondary)
                return new StageSemanticInfo(StageEntityType.Actor, StageRoleFlags.Performer,
                    StageMotionType.GroundNavigation, tags);
            if (marker.kind == SemanticMarker.Kind.Environment)
                return new StageSemanticInfo(StageEntityType.Environment, StageRoleFlags.None, StageMotionType.Static, tags);

            var roles = StageRoleFlags.Placeable;
            if (marker.kind == SemanticMarker.Kind.KeyProp) roles |= StageRoleFlags.StoryProp;
            // ID of the existing SC01 table; display names and imported model names are unrestricted.
            if (StageReference.IndoorLiving.Matches(stage) && marker.markerId == "table")
                roles |= StageRoleFlags.Surface | StageRoleFlags.Obstacle;
            return new StageSemanticInfo(StageEntityType.Prop, roles, StageMotionType.Static, tags);
        }
    }
}
