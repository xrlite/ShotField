using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public static partial class WelcomeHubProjectState
    {
        private const string RecentShotsKey = "ShotField.RecentProjectShots.v1";
        private static readonly Regex PassportId = new(@"\ASC[0-9]+-S[0-9]+\z");
        private static RecentShotIndex _recentShots;

        [Serializable]
        private sealed class RecentShotIndex
        {
            public List<SavedShot> shots = new();
        }

        [Serializable]
        private sealed class SavedShot
        {
            public string id;
            public int revision;
        }

        private static void StartRecentShotIndex() => _recentShots = new RecentShotIndex();

        private static RecentShotIndex GetSavedShotIndex()
        {
            if (!PlayerPrefs.HasKey(RecentShotsKey)) return null;
            try { return JsonUtility.FromJson<RecentShotIndex>(PlayerPrefs.GetString(RecentShotsKey)) ?? new RecentShotIndex(); }
            catch (ArgumentException) { return new RecentShotIndex(); }
        }

        public static void RegisterSavedShot(ShotData shot)
        {
            if (shot == null || shot.savedRevision < 1 || !PassportId.IsMatch(shot.shotId ?? "")) return;
            _recentShots ??= GetSavedShotIndex() ?? new RecentShotIndex();
            _recentShots.shots ??= new List<SavedShot>();
            var existing = _recentShots.shots.Find(item => item != null && item.id == shot.shotId);
            if (existing != null) existing.revision = shot.savedRevision;
            else _recentShots.shots.Add(new SavedShot { id = shot.shotId, revision = shot.savedRevision });
        }

        private static int ReadIndexedPassports(RecentShotIndex index, ShotLibrary library)
        {
            if (index.shots == null) return 0;
            string folder = ShotPassportStore.ProjectFolder;
            int count = 0;
            foreach (var entry in index.shots)
            {
                if (entry == null || entry.revision < 1 || !PassportId.IsMatch(entry.id ?? "")) continue;
                try
                {
                    var passport = ShotPassportStore.Load(Path.Combine(folder, entry.id, $"rev{entry.revision:D3}.json"));
                    if (passport.shot_id != entry.id) continue;
                    if (library == null) return 1;
                    if (library.Find(entry.id) == null) library.AddLoaded(passport.ToShot());
                    count++;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
                catch (FormatException) { }
            }
            return count;
        }
    }
}
