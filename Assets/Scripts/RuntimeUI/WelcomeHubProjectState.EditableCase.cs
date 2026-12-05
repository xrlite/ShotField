using System;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public static partial class WelcomeHubProjectState
    {
        private const string CaseResourceKey = "ShotField.RecentCaseResource.v1";
        private const string CaseLayoutPrefix = "ShotField.CaseLayout.v1.";

        internal static string CaseResource { get; private set; } = string.Empty;

        [Serializable]
        private sealed class CaseLayout
        {
            public string caseId;
            public SceneSnapshot snapshot;
            public ShotCameraState camera;
        }

        internal static void BeginEditableCase(string path, string script)
        {
            BeginNewIdea(script, nonInterior: false);
            CaseResource = path;
        }

        private static void SaveEditableCase()
        {
            PlayerPrefs.SetString(CaseResourceKey, CaseResource);
            if (string.IsNullOrEmpty(CaseResource)) return;
            var stage = UnityEngine.Object.FindAnyObjectByType<EditableCaseStage>(FindObjectsInactive.Include);
            var library = UnityEngine.Object.FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library;
            if (stage == null || library == null) return;
            var state = new CaseLayout
            {
                caseId = stage.caseId, snapshot = library.CaptureSnapshot(), camera = library.CaptureCamera()
            };
            PlayerPrefs.SetString(CaseLayoutPrefix + CurrentProjectId, JsonUtility.ToJson(state));
        }

        internal static bool RestoreEditableCase()
        {
            if (string.IsNullOrEmpty(CaseResource)) return true;
            var stage = Resources.Load<EditableCaseStage>(CaseResource);
            if (stage == null || !EditableCaseWorkspace.TryOpen(stage)) return false;
            var raw = PlayerPrefs.GetString(CaseLayoutPrefix + CurrentProjectId);
            if (string.IsNullOrEmpty(raw)) return true;
            CaseLayout state;
            try { state = JsonUtility.FromJson<CaseLayout>(raw); }
            catch (ArgumentException) { return true; }
            if (state == null || state.caseId != stage.caseId) return true;
            var library = UnityEngine.Object.FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library;
            if (library == null) return false;
            library.ApplySnapshot(state.snapshot);
            state.camera?.ApplyTo(library.ShotCamera);
            return true;
        }
    }
}
