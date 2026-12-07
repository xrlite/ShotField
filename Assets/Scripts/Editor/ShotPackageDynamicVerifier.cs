#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;

namespace ShotField.EditorTools
{
    public static class ShotPackageDynamicVerifier
    {
        private const int Expected = 10;

        [MenuItem("ShotField/Verifiers/Run Dynamic Package Verifier")]
        public static void Run()
        {
            int passed = 0;
            void Check(string label, bool cond)
            {
                if (!cond) throw new InvalidOperationException("FAIL: " + label);
                passed++;
                Debug.Log("[ShotPackageDynamicVerifier] PASS: " + label);
            }

            string tempDir = Path.Combine(Application.temporaryCachePath, "DynExport_" + Guid.NewGuid().ToString("N"));
            string zipPath = Path.Combine(tempDir, "SC01_dynamic_pack.zip");
            string seedZipPath = Path.Combine(tempDir, "SC01_seeded_traj.zip");
            string fallbackZipPath = Path.Combine(tempDir, "SC01_static_fallback.zip");
            try
            {
                Check("SC01 export button bound", HasExportBinding());
                var shot = new ShotData
                {
                    shotId = "SC01-DYN",
                    revision = 3,
                    intent = "推镜特写信封并保持主角肩部关系",
                    camera = new ShotCameraState { position = new Vector3(1.2f, 1.0f, 1.0f), aspect = 1.7778f }
                };
                shot.trajectory = CameraMotionPresets.CreatePreset(CameraMotionType.DollyPush, new Vector3(1.5f, 0.46f, 2.15f), 2.0f);
                shot.take = ActorPosePresets.CreatePreset(ActorPoseType.ReachEnvelope, new Vector3(0.8f, 0f, 1.25f), new Vector3(1.5f, 0.46f, 2.15f), 2.0f);
                Check("dynamic shot trajectory and actor take constructed", shot.trajectory.Count >= 10 && shot.take.Count >= 10);

                var frames = new List<byte[]>(24);
                for (int i = 0; i < 24; i++)
                    frames.Add(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, (byte)i });

                byte[] zipBytes = ShotPackageDynamicExporter.CreateDynamicZipPackage(shot, frames, 12);
                Check("CreateDynamicZipPackage generates valid zip stream", zipBytes != null && zipBytes.Length > 400);

                SpatialStudioLayout.EmitDynamicOrStaticFromFrames(shot, frames, zipPath, 12);
                bool ok = ShotPackageDynamicExporter.VerifyDynamicZipPackage(zipPath, out int frameCount, out var entries);
                Check("VerifyDynamicZipPackage confirms 24 distinct frames and trajectory.json",
                    ok && frameCount == 24 && entries.Contains("frames/clay_0024.png") &&
                    SpatialStudioLayout.CountDistinctFrameHashes(frames) == 24);

                string promptText = ReadZipEntry(zipPath, "generation_prompt.txt");
                Check("generation_prompt.txt is rich bilingual prompt > 300B",
                    Encoding.UTF8.GetByteCount(promptText) > 300 &&
                    promptText.Contains("SC01-DYN") && promptText.Contains("Prompt:"));

                string dynTrajText = ReadZipEntry(zipPath, "trajectory.json");
                var dynTraj = JsonUtility.FromJson<CameraTrajectory>(dynTrajText);
                Check("dynamic trajectory.json contains non-empty points", dynTraj != null && dynTraj.Count >= 10);

                var noTrajShot = new ShotData
                {
                    shotId = "SC01-SEED",
                    revision = 1,
                    intent = "固定机位验证非空轨迹种子",
                    camera = new ShotCameraState { position = new Vector3(0.5f, 1.2f, -1.5f), aspect = 1.7778f }
                };
                ShotPackageDynamicExporter.ExportDynamicPackageToFile(noTrajShot, frames.GetRange(0, 2), seedZipPath, 12);
                var seededTraj = JsonUtility.FromJson<CameraTrajectory>(ReadZipEntry(seedZipPath, "trajectory.json"));
                Check("trajectory.json seeded non-empty when shot.trajectory is null",
                    seededTraj != null && seededTraj.Count >= 2);

                var identicalFrames = new List<byte[]>(12);
                byte[] samePng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x77, 0x88 };
                for (int i = 0; i < 12; i++) identicalFrames.Add(samePng);
                string fbMsg = SpatialStudioLayout.EmitDynamicOrStaticFromFrames(shot, identicalFrames, fallbackZipPath, 12);
                bool fbOk = ShotPackageExporter.VerifyZipPackage(fallbackZipPath, out var fbEntries);
                Check("identical frames trigger static fallback zip",
                    fbOk && fbEntries.Contains("clay_frame.png") && !fbEntries.Contains("frames/clay_0002.png") &&
                    fbMsg.Contains("静态参考包"));

                string clipPath = SpatialStudioLayout.ResolveReferenceClipPath("nonexistent_clip.mp4");
                Check("ResolveReferenceClipPath safely returns null when offline clip missing", clipPath == null);
                Check("dynamic package size and file entry count valid", entries.Count == 28);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }

            string result = passed == Expected ? "PASS" : "FAIL";
            Debug.Log($"SHOT-PACKAGE-DYNAMIC-RESULT={result} ({passed}/{Expected})");
            if (Application.isBatchMode) EditorApplication.Exit(result == "PASS" ? 0 : 1);
        }

        private static bool HasExportBinding()
        {
            if (WorkbenchExportBinding.SavedBindingExists()) return true;
            var wb = UnityEngine.Object.FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include);
            if (!wb || !wb.exportBtn || !wb.exportBtn.interactable || !wb.library || !wb.monitor || !wb.monitor.sourceCamera)
                return false;
            var click = wb.exportBtn.onClick;
            for (int i = 0; i < click.GetPersistentEventCount(); i++)
            {
                if (click.GetPersistentTarget(i) == wb &&
                    click.GetPersistentMethodName(i) == nameof(wb.ExportReferencePackage) &&
                    click.GetPersistentListenerState(i) != UnityEventCallState.Off)
                    return true;
            }
            return false;
        }

        private static string ReadZipEntry(string zipPath, string entryName)
        {
            using var fs = File.OpenRead(zipPath);
            using var archive = new ZipArchive(fs, ZipArchiveMode.Read);
            var entry = archive.GetEntry(entryName);
            if (entry == null) return string.Empty;
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        }
    }
}
#endif
