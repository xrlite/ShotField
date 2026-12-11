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

            var director = view.ProjectDirector;
            var scenePath = director != null ? director.gameObject.scene.path : view.gameObject.scene.path;
            var state = new ProjectTimelineState
            {
                projectId = CurrentProjectId, scenePath = scenePath, chain = view.Model,
                playhead = director != null ? director.currentTime : 0f,
                refinedTakeId = director?.StagedRefinementId
            };
            try
            {
                // 时间轴降为 ProjectDoc 的子件：不再单写 Projects/<id>/timeline.<slot>.json。
                var doc = ProjectDocumentStore.LoadOrCreate();
                doc.timelineJson = JsonUtility.ToJson(state);
                ProjectDocumentStore.Save(doc);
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
            if (TryReadProjectDocTimeline(out var state) && state.projectId == projectId) return true;
            if (!TryGetTimelineFolder(projectId, out string folder)) return false;
            int slot = PlayerPrefs.GetInt(TimelineSlotPrefix + projectId, -1);
            return (slot == 0 || slot == 1) &&
                (File.Exists(TimelinePath(folder, slot)) || File.Exists(TimelinePath(folder, 1 - slot)));
        }

        internal static bool RestoreProjectTimeline()
        {
            var view = FindProjectTimelineView();
            if (view == null) return false;

            var director = view.ProjectDirector;
            string scenePath = director != null ? director.gameObject.scene.path : view.gameObject.scene.path;
            ProjectTimelineState state = null;
            if (TryReadProjectDocTimeline(out var docState) &&
                docState.projectId == CurrentProjectId && docState.scenePath == scenePath) state = docState;

            if (state == null)
            {
                // 旧档只读兜底：ProjectDoc 里还没有时间轴段落时读一次双槽文件。
                if (!TryGetTimelineFolder(CurrentProjectId, out string folder)) return false;
                int slot = PlayerPrefs.GetInt(TimelineSlotPrefix + CurrentProjectId, -1);
                if (slot != 0 && slot != 1) return false;
                state = ReadTimelineSlot(folder, slot, scenePath) ?? ReadTimelineSlot(folder, 1 - slot, scenePath);
            }
            if (state == null) return false;
            view.ApplyProjectTimeline(state.chain, state.playhead, state.refinedTakeId);
            return true;
        }

        private static bool TryReadProjectDocTimeline(out ProjectTimelineState state)
        {
            state = null;
            if (!ProjectDocumentStore.TryLoad(out var doc) || string.IsNullOrEmpty(doc.timelineJson)) return false;
            try
            {
                state = JsonUtility.FromJson<ProjectTimelineState>(doc.timelineJson);
                return state != null && state.version == 1 && state.chain?.clips != null;
            }
            catch (ArgumentException)
            {
                return false;
            }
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
