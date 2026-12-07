using System;
using System.Collections.Generic;
using System.Linq;
using ShotField.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotField.RuntimeUI
{
    /// <summary>Stages a saved shot for a synchronous render, then returns to the author's current set.</summary>
    internal sealed class StageShotPreview : IDisposable
    {
        private readonly TabletopDirector _table;
        private readonly ShotLibrary _library;
        private readonly EditableCaseStage _previous;
        private readonly ActorNavigator _selection;
        private readonly Predicate<SemanticMarker> _previousScope;
        private readonly List<GameObject> _temporaryAssets = new();
        private bool _swapped;

        private StageShotPreview(TabletopDirector table, ShotLibrary library)
        {
            _table = table;
            _library = library;
            _previous = table.CaseStage;
            _selection = ActorSelection.Current;
            _previousScope = library.SnapshotScope;
        }

        internal static StageShotPreview Open(ShotLibrary library, ShotData shot)
        {
            var table = Object.FindAnyObjectByType<TabletopDirector>();
            if (table == null || shot.stage?.IsValid != true) return null;
            var scope = new StageShotPreview(table, library);
            try
            {
                string resource = WelcomeHubProjectState.CaseResource;
                if (!table.StageForQueries.Matches(shot.stage))
                {
                    var timeline = Object.FindAnyObjectByType<DirectorTimeline>();
                    var possession = Object.FindAnyObjectByType<ActorPossessionController>();
                    if (timeline?.isPlaying == true || possession?.IsPossessing == true ||
                        Object.FindObjectsByType<ActorNavigator>(FindObjectsInactive.Include)
                            .Any(actor => actor.IsMoving || table.IsWalkingInTabletop(actor)))
                        throw new InvalidOperationException("请先结束录制、走位或回放，再打开其他舞台的镜头。");
                    var target = FindLayout(shot.stage, out resource);
                    if (!EditableCaseWorkspace.TrySelect(target, temporary: true))
                        throw new InvalidOperationException("镜头使用的舞台无法装载。");
                    scope._swapped = true;
                }
                library.SnapshotScope = table.IsSnapshotEntity;
                var assets = shot.stageAssets?.Length > 0
                    ? shot.stageAssets : WelcomeHubProjectState.FindSavedStageAssets(resource, shot.stage);
                scope.PlaceMissingAssets(shot.snapshot, assets);
                return scope;
            }
            catch
            {
                scope.Dispose();
                throw;
            }
        }

        private static EditableCaseStage FindLayout(StageReference stage, out string resource)
        {
            resource = string.Empty;
            if (StageReference.IndoorLiving.Matches(stage)) return null;
            foreach (var root in Resources.LoadAll<GameObject>("DirectorCases"))
            {
                if (!root.TryGetComponent<EditableCaseStage>(out var layout) || !layout.Stage.Matches(stage)) continue;
                resource = "DirectorCases/" + layout.name;
                return layout;
            }
            throw new InvalidOperationException("本机缺少这个镜头的舞台或版本。");
        }

        internal static ShotStageAsset[] DescribeAssets(TabletopDirector table, SceneSnapshot snapshot)
        {
            if (snapshot == null) return Array.Empty<ShotStageAsset>();
            return Object.FindObjectsByType<StagePlacedProp>(FindObjectsInactive.Include)
                .Where(p => p.gameObject.scene == table.gameObject.scene && !string.IsNullOrWhiteSpace(p.AssetId))
                .Select(p => (prop: p, marker: p.GetComponent<SemanticMarker>()))
                .Where(p => p.marker != null && table.IsSnapshotEntity(p.marker) &&
                    snapshot.Find(p.marker.markerId) != null)
                .Select(p => new ShotStageAsset { assetId = p.prop.AssetId, entityId = p.marker.markerId })
                .ToArray();
        }

        private void PlaceMissingAssets(SceneSnapshot snapshot, ShotStageAsset[] assets)
        {
            var ids = SemanticMarker.All(FindObjectsInactive.Include)
                .Where(m => m.gameObject.scene == _library.gameObject.scene && _table.IsSnapshotEntity(m))
                .Select(m => m.markerId).ToHashSet(StringComparer.Ordinal);
            var browser = Object.FindAnyObjectByType<PropBrowserUI>(FindObjectsInactive.Include);
            foreach (var asset in assets)
            {
                var state = snapshot.Find(asset.entityId);
                if (state == null || !state.active || ids.Contains(asset.entityId)) continue;
                var prefab = browser != null ? browser.FindPrefab(asset.assetId) : null;
                if (prefab == null) continue;
                var parent = _table.CaseStage != null ? _table.CaseStage.fullScale : _table.sceneRoot1to1;
                var instance = Object.Instantiate(prefab, state.position, state.rotation, parent);
                _temporaryAssets.Add(instance);
                var marker = instance.GetComponent<SemanticMarker>() ?? instance.AddComponent<SemanticMarker>();
                marker.RebindId(asset.entityId);
                instance.transform.localScale = state.scale;
                ids.Add(asset.entityId);
            }
            if (snapshot.actors.Any(state => state.active && !ids.Contains(state.actorId)))
                throw new InvalidOperationException("镜头里的部分对象无法还原，请检查原舞台或资产。");
        }

        internal void HideLaterAssets(SceneSnapshot snapshot)
        {
            foreach (var prop in Object.FindObjectsByType<StagePlacedProp>(FindObjectsInactive.Include))
            {
                var marker = prop.GetComponent<SemanticMarker>();
                if (marker != null && marker.gameObject.scene == _library.gameObject.scene &&
                    _table.IsSnapshotEntity(marker) && snapshot.Find(marker.markerId) == null)
                    prop.gameObject.SetActive(false);
            }
        }

        public void Dispose()
        {
            foreach (var instance in _temporaryAssets)
            {
                if (instance == null) continue;
                instance.SetActive(false);
                if (Application.isPlaying) Object.Destroy(instance);
                else Object.DestroyImmediate(instance);
            }
            _temporaryAssets.Clear();
            try
            {
                if (!_swapped) return;
                _swapped = false;
                if (!EditableCaseWorkspace.TrySelect(_previous, temporary: true))
                    Debug.LogError("[Stage] Could not return to the editing stage after review.");
                if (_selection != null && _selection.gameObject.activeInHierarchy)
                    ActorSelection.Select(_selection);
            }
            finally { _library.SnapshotScope = _previousScope; }
        }
    }
}
