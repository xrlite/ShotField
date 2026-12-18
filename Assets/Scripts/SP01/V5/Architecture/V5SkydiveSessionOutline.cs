using System;
using UnityEngine;

namespace ShotField.SP01.V5.Architecture
{
    public enum SkydivePhase
    {
        Idle, ListeningOrIntent, Planning, ExecutingStep, CriticChecking,
        WaitingHumanOrPaused, TakenOver, Undone
    }

    public enum TargetSource { None, Pointer, HeadRayProxy, EyeSample }

    // Prefer Sp01PointerInput hits and Sp01AudienceLab samples. Device discovery
    // alone is insufficient for EyeSample: require a valid runtime eye measurement.
    [Serializable]
    public sealed class GazePointerTargetContext
    {
        public TargetSource source;
        public string targetId;
        public Vector3 worldPoint;
        public long sampledAtMs; // Session clock, same epoch as the utterance.
        public string sceneVersion;
    }

    [Serializable]
    public sealed class CreatorIntent
    {
        public string principalId;
        public MultiCreatorRole role;
        public string utteranceId;
        public long spokenAtMs;
        public string text;
        public GazePointerTargetContext target;
    }

    [Serializable]
    public sealed class SkydiveLiveState
    {
        public SkydivePhase phase;
        public CreationAutonomyMode mode;
        public string projectId;
        public string baseVersion;
        public string batchId;
        public string stepId;
        public CreatorIntent activeIntent;
        public CreatorIntent[] annotations = Array.Empty<CreatorIntent>();
        public CreatorOwnershipScope[] locks = Array.Empty<CreatorOwnershipScope>();
        public bool backgroundPlanning;
        public string pauseReason;
    }

    // AI assists; people retain the joy of performing on set and operating cameras.
    // Sp01NetworkBridge identities accompany every note and takeover, including concurrent ones.
    // Models never drive rendering, physics or bones per frame. Unity and Harness own
    // coordinates, collision checks, deterministic execution and version validation.
    public interface ISkydiveDirectorSession
    {
        SkydiveLiveState Snapshot { get; }

        // Idle -> ListeningOrIntent -> Planning -> ExecutingStep -> CriticChecking.
        // Ambiguous or stale targets enter WaitingHumanOrPaused before any write.
        void SubmitLiveUtterance(CreatorIntent intent);

        // Pause at a step boundary, discard stale proposals, re-plan from a fresh read.
        void InterruptAndAmend(CreatorIntent amendment);
        void Annotate(CreatorIntent note);
        void TakeOver(CreatorIntent requester);
        void LockCurrentOutcome(CreatorIntent requester, CreatorOwnershipScope scope);

        // Background planning confers no authority to write over human work.
        void HandoverToBackgroundAndContinue(CreatorIntent requester);

        // Only undo this AI batch, in reverse order, after validating all affected digests.
        // Conflict -> WaitingHumanOrPaused. Never pop a human step to reach an AI step.
        void RollbackLastAiBatch(CreatorIntent requester, string batchId);
    }
}
