using System;
using ShotField.Core;
using ShotField.SP01.Harness;

namespace ShotField.SP01.V5.Architecture
{
    // One project and one HarnessState. UX changes must never create a second undo stack.
    public enum CreationAutonomyMode { AutoCreate, AiCoCreate, ProDirector }
    public enum MultiCreatorRole { Director, ActorPerformer, CameraOperator, Reviewer }
    public enum OpenProviderCapability { Text, Model3D, Image, Speech, Video }
    public enum HarnessSubsystemId
    {
        Context, Planner, ToolRegistry, Executor, Scheduler, Observer,
        Critic, Memory, Permission, Takeover, ModelAdapter
    }

    public enum AssetFidelityTier { Whitebox, LowPoly, HighRes }
    public enum HybridRenderPath
    {
        Deterministic3D, AiVideoGen, MixedTimeline,
        Immersive180Or360 // Long-term research placeholder only.
    }

    public static class V5CreationMapping
    {
        public static HarnessMode ToHarnessMode(this CreationAutonomyMode mode) => mode switch
        {
            CreationAutonomyMode.AutoCreate => HarnessMode.Auto,
            CreationAutonomyMode.AiCoCreate => HarnessMode.Assist,
            CreationAutonomyMode.ProDirector => HarnessMode.Director,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

        // Assist can be used from either V5ProductExperience layout.
        public static V5UxMode ToUxMode(this CreationAutonomyMode mode, V5UxMode current) => mode switch
        {
            CreationAutonomyMode.AutoCreate => V5UxMode.Beginner,
            CreationAutonomyMode.AiCoCreate => current,
            CreationAutonomyMode.ProDirector => V5UxMode.Pro,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

        // Sp01NetworkBridge has no dedicated camera role. Never elevate it to host.
        public static ParticipantRole? ToNetworkRole(this MultiCreatorRole role) => role switch
        {
            MultiCreatorRole.Director => ParticipantRole.Director,
            MultiCreatorRole.ActorPerformer => ParticipantRole.Actor,
            MultiCreatorRole.Reviewer => ParticipantRole.Observer,
            MultiCreatorRole.CameraOperator => null,
            _ => throw new ArgumentOutOfRangeException(nameof(role))
        };

        // Only call V5ModelSlots.ActiveOfTrack with a non-null track.
        public static string ModelTrack(this OpenProviderCapability capability) => capability switch
        {
            OpenProviderCapability.Text => "llm",
            OpenProviderCapability.Model3D => "3d",
            OpenProviderCapability.Image => "image",
            OpenProviderCapability.Speech => null,
            OpenProviderCapability.Video => null,
            _ => throw new ArgumentOutOfRangeException(nameof(capability))
        };
    }

    // Providers propose typed results. Only the host can approve and commit a mutation.
    public interface IOpenProvider<in TRequest, TResult>
    {
        OpenProviderCapability Capability { get; }
        System.Threading.Tasks.Task<TResult> ProposeAsync(
            TRequest request, System.Threading.CancellationToken cancellation);
    }

    public enum OwnershipTarget { Entity, Shot, Performance, Camera, Subject, CanvasNode }

    // Snapshot of ONE shared host lock, never a client-issued permission.
    // Human and AI principals must have distinct IDs, even when acting for the same director.
    [Serializable]
    public sealed class CreatorOwnershipScope
    {
        public string projectId;
        public OwnershipTarget targetKind;
        public string targetId;
        public string ownerId;
        public string baseVersion;

        // A match still requires role, approval, HarnessState and vault checks at commit.
        public bool MatchesOwner(string principalId, string project, OwnershipTarget kind,
                                 string target, string version) =>
            !string.IsNullOrWhiteSpace(principalId) && ownerId == principalId &&
            !string.IsNullOrWhiteSpace(project) && projectId == project &&
            !string.IsNullOrWhiteSpace(target) && targetKind == kind && targetId == target &&
            !string.IsNullOrWhiteSpace(version) && baseVersion == version;
    }
}
