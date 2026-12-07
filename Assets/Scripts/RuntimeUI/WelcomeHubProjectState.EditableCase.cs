using System;
using System.Linq;
using ShotField.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotField.RuntimeUI
{
    public static partial class WelcomeHubProjectState
    {
        private const string CaseResourceKey = "ShotField.RecentCaseResource.v1";
        private const string CaseLayoutPrefix = "ShotField.CaseLayout.v1.";
        private const string StageLayoutPrefix = "ShotField.StageLayout.v2.";
        private const string PreviousStagePrefix = "ShotField.PreviousStage.v1.";

        internal static string CaseResource { get; private set; } = string.Empty;
        internal static string PreviousStageResource => PlayerPrefs.HasKey(PreviousStagePrefix + CurrentProjectId)
            ? PlayerPrefs.GetString(PreviousStagePrefix + CurrentProjectId) : null;

        [Serializable]
        private sealed class CaseLayout
        {
            public string caseId;
            public SceneSnapshot snapshot;
            public ShotCameraState camera;
            public PlacedProp[] placed = Array.Empty<PlacedProp>();
        }

        [Serializable]
        private sealed class PlacedProp
        {
            public string assetId;
            public string entityId;
        }

        internal static void BeginEditableCase(string path, string script)
        {
            BeginNewIdea(script, nonInterior: false);
            CaseResource = path;
        }

        internal static bool ChangeStage(string resource)
        {
            resource ??= string.Empty;
            if (resource == CaseResource) return true;
            var prefab = string.IsNullOrEmpty(resource) ? null : Resources.Load<EditableCaseStage>(resource);
            if (!string.IsNullOrEmpty(resource) && prefab == null) return false;

            string previous = CaseResource;
            var oldLayout = CaptureEditableLayout();
            if (!EditableCaseWorkspace.TrySelect(prefab)) return false;

            if (oldLayout != null) PlayerPrefs.SetString(LayoutKey(previous), JsonUtility.ToJson(oldLayout));
            PlayerPrefs.SetString(PreviousStagePrefix + CurrentProjectId, previous);
            CaseResource = resource;
            ApplySavedLayout();
            return true;
        }

        private static void SaveEditableCase()
        {
            PlayerPrefs.SetString(CaseResourceKey, CaseResource);
            var layout = CaptureEditableLayout();
            if (layout != null) PlayerPrefs.SetString(LayoutKey(CaseResource), JsonUtility.ToJson(layout));
        }

        private static bool HasStoredStage() => !string.IsNullOrEmpty(PlayerPrefs.GetString(CaseResourceKey));

        internal static bool RestoreEditableCase()
        {
            if (!string.IsNullOrEmpty(CaseResource))
            {
                var stage = Resources.Load<EditableCaseStage>(CaseResource);
                if (stage == null || !EditableCaseWorkspace.TryOpen(stage)) return false;
            }
            ApplySavedLayout();
            return true;
        }

        private static CaseLayout CaptureEditableLayout()
        {
            var table = Object.FindAnyObjectByType<TabletopDirector>(FindObjectsInactive.Include);
            var library = GetStageShotLibrary();
            if (table == null || library == null) return null;

            var markers = SemanticMarker.All(FindObjectsInactive.Include).Where(marker =>
                marker.gameObject.scene == table.gameObject.scene && table.IsAuthorityFor(marker)).ToArray();
            var snapshot = new SceneSnapshot();
            foreach (var item in markers)
            {
                var node = item.transform;
                snapshot.actors.Add(new ActorState { actorId = item.markerId, position = node.position,
                    rotation = node.rotation, scale = node.localScale, active = item.gameObject.activeSelf });
            }

            return new CaseLayout
            {
                caseId = table.StageForQueries.Id, snapshot = snapshot, camera = library.CaptureCamera(),
                placed = markers.Select(m => m.GetComponent<StagePlacedProp>())
                    .Where(p => p != null && !string.IsNullOrEmpty(p.AssetId))
                    .Select(p => new PlacedProp { assetId = p.AssetId,
                        entityId = p.GetComponent<SemanticMarker>().markerId }).ToArray()
            };
        }

        private static void ApplySavedLayout()
        {
            var table = Object.FindAnyObjectByType<TabletopDirector>(FindObjectsInactive.Include);
            var library = GetStageShotLibrary();
            if (table == null || library == null) return;

            string raw = PlayerPrefs.GetString(LayoutKey(CaseResource), string.Empty);
            bool legacy = string.IsNullOrEmpty(raw) && !string.IsNullOrEmpty(CaseResource);
            if (legacy) raw = PlayerPrefs.GetString(CaseLayoutPrefix + CurrentProjectId, string.Empty);
            if (string.IsNullOrEmpty(raw)) return;
            CaseLayout state;
            try { state = JsonUtility.FromJson<CaseLayout>(raw); }
            catch (ArgumentException) { return; }
            if (state == null || state.caseId != table.StageForQueries.Id || state.snapshot?.actors == null) return;
            RestorePlacedProps(state, table);
            library.ApplySnapshot(state.snapshot);
            state.camera?.ApplyTo(library.ShotCamera);
        }

        private static void RestorePlacedProps(CaseLayout state, TabletopDirector table)
        {
            if (state.placed == null || state.placed.Length == 0) return;
            var browser = Object.FindAnyObjectByType<PropBrowserUI>(FindObjectsInactive.Include);
            foreach (var prop in state.placed)
            {
                if (prop == null || string.IsNullOrEmpty(prop.entityId)) continue;
                var existing = SemanticMarker.Find(prop.entityId, FindObjectsInactive.Include);
                if (existing != null && table.IsAuthorityFor(existing)) continue;
                var saved = state.snapshot.Find(prop.entityId);
                if (saved != null && browser != null &&
                    browser.TrySpawnProp(prop.assetId, saved.position, out GameObject restored, out _) &&
                    restored != null && restored.TryGetComponent<SemanticMarker>(out var marker))
                    marker.RebindId(prop.entityId);
                else Debug.LogWarning("[Stage] Could not restore project asset " + prop.assetId);
            }
        }

        internal static ShotStageAsset[] FindSavedStageAssets(string resource, StageReference stage)
        {
            var raw = PlayerPrefs.GetString(LayoutKey(resource), string.Empty);
            if (string.IsNullOrEmpty(raw)) return Array.Empty<ShotStageAsset>();
            try
            {
                var state = JsonUtility.FromJson<CaseLayout>(raw);
                if (state?.caseId != stage.Id || state.placed == null) return Array.Empty<ShotStageAsset>();
                return state.placed.Where(p => p != null)
                    .Select(p => new ShotStageAsset { assetId = p.assetId, entityId = p.entityId }).ToArray();
            }
            catch (ArgumentException) { return Array.Empty<ShotStageAsset>(); }
        }

        private static string LayoutKey(string resource) => StageLayoutPrefix + CurrentProjectId + "." + resource;

        private static ShotLibrary GetStageShotLibrary() =>
            Object.FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library;
    }
}
