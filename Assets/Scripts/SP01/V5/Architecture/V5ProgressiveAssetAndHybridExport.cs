using System;
using UnityEngine;

namespace ShotField.SP01.V5.Architecture
{
    // Seed3D-style progression, independent of the model provider.
    // Reuse V5SubjectVault first, then parametric meshes, then on-demand generation.
    // Reserve high resolution for the subjects actually in focus.
    [Serializable]
    public sealed class ProgressiveAssetDescriptor
    {
        public string projectId;
        public string entityId;
        public string subjectId;
        public string baseVersion;
        public AssetFidelityTier tier;
        public string modelRef;
        public Vector3 worldPosition;
        public Quaternion worldRotation = Quaternion.identity;
        public Vector3 worldScale = Vector3.one;
        public string animationBindingId;
        public string[] cameraIds = Array.Empty<string>();
        public string historyRef;
    }

    public interface IProgressiveAssetSlot
    {
        ProgressiveAssetDescriptor Current { get; }

        // Only the representation may change. Keep the logical root, world pose/scale,
        // animation, camera links and history. Reject stale/locked/incompatible swaps
        // atomically, leaving Current unchanged on failure.
        ProgressiveAssetDescriptor UpgradeTierPreservePose(
            string entityId, AssetFidelityTier targetTier, string newModelRef);
    }

    [Serializable]
    public sealed class HybridClipPlanDto
    {
        public string shotId;
        public string takeId;
        public HybridRenderPath path;
        public double startSeconds;
        public double durationSeconds;

        // Existing local handoff: Sp01ExportBridge and Sp01AnimClipExporter.
        public string passportRef;
        public string[] referenceImages = Array.Empty<string>();
        public string clayVideoRef; // Optional, depends on recorder availability.
        public string handoffTextRef;
        public string animationClipRef;

        // External video is a future integration. No key, submission or charge here.
        public string videoProviderId;
        public string generatedVideoRef;
    }

    public interface IHybridProductionPipeline
    {
        // A MixedTimeline consists of ordered Deterministic3D / AiVideoGen clips.
        // Validate references and time ranges only. Reject Immersive180Or360.
        bool TryPlan(string projectId, string baseVersion, HybridRenderPath path,
                     HybridClipPlanDto[] clips, out string reason);
    }
}
