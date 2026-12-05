using System;
using System.IO;
using ShotField.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotField.RuntimeUI
{
    public static partial class WelcomeHubProjectState
    {
        private const string TimelineSlotPrefix = "ShotField.TimelineSlot.v1.";

        [Serializable]
        private sealed class ProjectTimelineState
        {
            public int version = 1;
            public string projectId;
            public string scenePath;
            public TimelineChainModel chain;
            public float playhead;
            public string refinedTakeId;
        }

        internal static bool HasUnsavedTimelineContent()
        {
            var clips = FindProjectTimelineView()?.Model?.clips;
            return clips != null && clips.Exists(clip =>
                clip != null && (clip.actorTake?.Count > 0 || clip.clipId?.StartsWith("manual_", StringComparison.Ordinal) == true));
        }

        private static bool SaveProjectTimeline()
        {
            var view = FindProjectTimelineView();
            if (view == null || view.Model == null) return true;
            if (!TryGetTimelineFolder(CurrentProjectId, out string folder)) return false;

            var director = view.ProjectDirector;
            var scenePath = director != null ? director.gameObject.scene.path : view.gameObject.scene.path;
            var state = new ProjectTimelineState
            {
                projectId = CurrentProjectId, scenePath = scenePath, chain = view.Model,
                playhead = director != null ? director.currentTime : 0f,
                refinedTakeId = director?.StagedRefinementId
            };
            string key = TimelineSlotPrefix + CurrentProjectId;
            int currentSlot = PlayerPrefs.GetInt(key, -1);
            int slot = currentSlot == 0 ? 1 : 0;
            try
            {
                Directory.CreateDirectory(folder);
                // Publish the slot only after its file has been closed, keeping the preceding save available.
                File.WriteAllText(TimelinePath(folder, slot), JsonUtility.ToJson(state));
                PlayerPrefs.SetInt(key, slot);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                Debug.LogWarning("[ProjectTimeline] Could not save project timeline: " + ex.GetType().Name);
                return false;
            }
        }

        private static bool HasSavedTimeline(string projectId)
        {
            if (!TryGetTimelineFolder(projectId, out string folder)) return false;
            int slot = PlayerPrefs.GetInt(TimelineSlotPrefix + projectId, -1);
            return (slot == 0 || slot == 1) &&
                (File.Exists(TimelinePath(folder, slot)) || File.Exists(TimelinePath(folder, 1 - slot)));
        }

        internal static bool RestoreProjectTimeline()
        {
            var view = FindProjectTimelineView();
            if (view == null || !TryGetTimelineFolder(CurrentProjectId, out string folder)) return false;
            int slot = PlayerPrefs.GetInt(TimelineSlotPrefix + CurrentProjectId, -1);
            if (slot != 0 && slot != 1) return false;

            var director = view.ProjectDirector;
            string scenePath = director != null ? director.gameObject.scene.path : view.gameObject.scene.path;
            var state = ReadTimelineSlot(folder, slot, scenePath) ?? ReadTimelineSlot(folder, 1 - slot, scenePath);
            if (state == null) return false;
            view.ApplyProjectTimeline(state.chain, state.playhead, state.refinedTakeId);
            return true;
        }

        private static ProjectTimelineState ReadTimelineSlot(string folder, int slot, string scenePath)
        {
            string path = TimelinePath(folder, slot);
            if (!File.Exists(path)) return null;
            try
            {
                var state = JsonUtility.FromJson<ProjectTimelineState>(File.ReadAllText(path));
                if (state == null || state.version != 1 || state.projectId != CurrentProjectId ||
                    state.scenePath != scenePath || state.chain?.clips == null) return null;
                return state;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                Debug.LogWarning("[ProjectTimeline] Could not read project timeline: " + ex.GetType().Name);
                return null;
            }
        }

        private static TimelineCardView FindProjectTimelineView() =>
            Object.FindAnyObjectByType<ThreeCardWorkspace>(FindObjectsInactive.Include)
                ?.GetCard(ThreeCardWorkspace.TimelineId)?.GetComponent<TimelineCardView>();

        private static bool TryGetTimelineFolder(string projectId, out string folder)
        {
            folder = null;
            if (!Guid.TryParseExact(projectId, "N", out var id)) return false;
            folder = Path.Combine(Application.persistentDataPath, "Projects", id.ToString("N"));
            return true;
        }

        private static string TimelinePath(string folder, int slot) => Path.Combine(folder, $"timeline.{slot}.json");
    }
}
