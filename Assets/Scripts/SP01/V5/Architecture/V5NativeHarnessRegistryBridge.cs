using System;
using System.Collections.Generic;
using System.Text;
using ShotField.SP01.Harness;
using Module = ShotField.SP01.V5.Architecture.HarnessSubsystemId;

namespace ShotField.SP01.V5.Architecture
{
    public enum CapabilityStatus { Implemented, OutlineOnly, Planned }

    public sealed class ToolRegistryDescriptor
    {
        public string ToolName { get; }
        public HarnessRisk Risk { get; }
        public Module Subsystem { get; }
        public string Implementation { get; }
        public CapabilityStatus Status { get; }
        public bool IsHarnessTool => HarnessToolNames.IsKnown(ToolName);

        internal ToolRegistryDescriptor(string name, HarnessRisk risk, Module subsystem,
                                        string implementation, CapabilityStatus status)
        {
            ToolName = name;
            Risk = risk;
            Subsystem = subsystem;
            Implementation = implementation;
            Status = status;
        }
    }

    // Discovery only. Listing an entry never dispatches a command or grants approval.
    public static class V5NativeHarnessRegistryBridge
    {
        static ToolRegistryDescriptor Tool(string name, Module module, string owner) =>
            new ToolRegistryDescriptor(name, HarnessToolNames.RiskOf(name), module,
                                       owner, CapabilityStatus.Implemented);

        static ToolRegistryDescriptor Entry(string name, HarnessRisk risk, Module module, string owner) =>
            new ToolRegistryDescriptor(name, risk, module, owner, CapabilityStatus.Implemented);

        static ToolRegistryDescriptor Outline(string name, HarnessRisk risk, Module module, string contract) =>
            new ToolRegistryDescriptor(name, risk, module, contract, CapabilityStatus.OutlineOnly);

        public static IReadOnlyList<ToolRegistryDescriptor> Capabilities { get; } =
            Array.AsReadOnly(new[]
            {
                Tool(HarnessToolNames.SceneRead, Module.Context, nameof(Sp01HarnessExecutor)),
                Tool(HarnessToolNames.ObjectSpawn, Module.Executor, nameof(Sp01HarnessExecutor)),
                Tool(HarnessToolNames.ObjectMove, Module.Executor, nameof(Sp01HarnessExecutor)),
                Tool(HarnessToolNames.ActorSetRoute, Module.Executor, nameof(Sp01HarnessExecutor)),
                Tool(HarnessToolNames.CameraSetTrajectory, Module.Executor, nameof(Sp01HarnessExecutor)),
                Tool(HarnessToolNames.ProjectSave, Module.Memory, nameof(Sp01HarnessExecutor)),
                Tool(HarnessToolNames.QaVerify, Module.Critic, nameof(Sp01HarnessExecutor)),

                Tool(HarnessToolNames.CanvasPlan, Module.Planner, nameof(V5HarnessKernel) + "/" + nameof(V5CanvasGraph)),
                Tool(HarnessToolNames.SubjectRegister, Module.Memory, nameof(V5HarnessKernel) + "/" + nameof(V5SubjectVault)),
                Tool(HarnessToolNames.MeshParametric, Module.Executor, nameof(V5HarnessKernel) + "/" + nameof(V5ParametricMeshCore)),
                Tool(HarnessToolNames.TimelineAutoCut, Module.Planner, nameof(V5HarnessKernel) + "/" + nameof(V5AutoCutEngine)),

                // Conservative planning labels for entry points, not new executor opcodes.
                Entry("voice.command", HarnessRisk.L2, Module.Takeover, nameof(V5VoiceDirector)),
                Entry("export.anim", HarnessRisk.L3, Module.Executor, nameof(Sp01AnimClipExporter)),
                Entry("lab.mocap_collab", HarnessRisk.L3, Module.Observer, nameof(V5LabEntrances)),

                Entry("prop.grab", HarnessRisk.L2, Module.Executor, nameof(V5PhysicalPropInteract)),
                Entry("prop.handover", HarnessRisk.L2, Module.Executor, nameof(V5PhysicalPropInteract)),
                Entry("prop.drop", HarnessRisk.L2, Module.Executor, nameof(V5PhysicalPropInteract)),
                Entry("actor.swap", HarnessRisk.L2, Module.Executor, nameof(V5CharacterSwapper)),
                Entry("performance.record", HarnessRisk.L2, Module.Observer, nameof(V5ActorPerformanceRecorder)),
                Entry("performance.edit", HarnessRisk.L2, Module.Takeover, nameof(V5ActorMotionEditorPanel)),
                Entry("production.aspect", HarnessRisk.L2, Module.Context, nameof(V5ProductionAspectAndDeliver)),
                Entry("export.hybrid", HarnessRisk.L3, Module.Executor, nameof(V5ProductionAspectAndDeliver)),

                Outline("skydive.interrupt", HarnessRisk.L2, Module.Takeover, nameof(ISkydiveDirectorSession)),
                Outline("asset.upgrade_tier", HarnessRisk.L2, Module.Executor, nameof(IProgressiveAssetSlot)),
                Outline("critic.spatial_audit", HarnessRisk.L1, Module.Critic, "Spatial audit (unbound)"),
                Outline("render.hybrid_plan", HarnessRisk.L1, Module.Scheduler, nameof(IHybridProductionPipeline))
            });

        public static string GetCapabilitySummary()
        {
            var text = new StringBuilder();
            foreach (var item in Capabilities)
            {
                text.Append(item.ToolName).Append(" | ").Append(item.Risk)
                    .Append(" | ").Append(item.Subsystem).Append(" | ").Append(item.Implementation)
                    .Append(" | ").Append(item.Status).Append(" | ")
                    .AppendLine(item.IsHarnessTool ? "Harness" : "Catalog");
            }
            return text.ToString();
        }
    }
}
