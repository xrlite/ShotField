using System;
using System.Collections.Generic;
using System.Linq;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>Installs the authored layout and its miniature while keeping parked sets intact.</summary>
    public sealed partial class EditableCaseWorkspace : MonoBehaviour
    {
        private TabletopDirector _tabletop;
        private EditableCaseStage _stage;
        private readonly Dictionary<string, PlacedStage> _installed = new(StringComparer.Ordinal);
        private readonly PlacedStage _indoor = new();
        private readonly Dictionary<GameObject, bool> _baseObjects = new();
        private PlacedStage _active;
        private ActorNavigator[] _actors;

        internal static bool TryOpen(EditableCaseStage prefab)
        {
            return prefab != null && TrySelect(prefab);
        }

        internal static bool TrySelect(EditableCaseStage prefab, bool temporary = false)
        {
            var table = FindAnyObjectByType<TabletopDirector>();
            if (table == null || table.sceneRoot1to1 == null || table.tabletopProxyRoot == null) return false;
            var workspace = table.GetComponent<EditableCaseWorkspace>();
            if (prefab == null && workspace == null)
            {
                if (!temporary) BindProjectStage(null);
                return true;
            }

            if (prefab != null && !ValidLayout(prefab)) return false;
            var cast = workspace != null ? workspace._actors : FindCast(table);
            if (prefab != null && cast.Length < prefab.actorMarks.Length) return false;

            if (workspace == null)
            {
                workspace = table.gameObject.AddComponent<EditableCaseWorkspace>();
                workspace._tabletop = table;
                workspace._actors = cast;
                workspace._active = workspace._indoor;
            }
            return workspace.Select(prefab, temporary);
        }

        private static bool ValidLayout(EditableCaseStage stage) =>
            stage.Stage.IsValid && stage.fullScale != null && stage.miniature != null &&
            stage.navigation != null && stage.navigation.navMeshData != null && stage.entrance != null &&
            stage.actorMarks != null && !Array.Exists(stage.actorMarks, mark => mark == null) &&
            stage.miniatureWalls != null && stage.miniatureWallOutwards != null &&
            stage.miniatureWalls.Length == stage.miniatureWallOutwards.Length &&
            !Array.Exists(stage.miniatureWalls, wall => wall == null);

        private static ActorNavigator[] FindCast(TabletopDirector table) =>
            table.tabletopProxyRoot.GetComponentsInChildren<TabletopProxyFollower>(true)
                .Where(proxy => proxy.actor != null)
                .Select(proxy => proxy.actor.GetComponent<ActorNavigator>())
                .Where(actor => actor != null && actor.transform.IsChildOf(table.sceneRoot1to1))
                .Distinct()
                .OrderBy(actor => actor.GetComponent<SemanticMarker>()?.markerId ?? actor.name, StringComparer.Ordinal)
                .ToArray();

        private bool Select(EditableCaseStage prefab, bool temporary)
        {
            // Prepare the next layout before changing the active set or its navigation.
            PlacedStage next;
            try { next = prefab == null ? _indoor : Prepare(prefab); }
            catch (Exception ex)
            {
                Debug.LogWarning("[Stage] Could not prepare stage: " + ex.Message);
                return false;
            }
            if (next == _active)
            {
                if (!temporary) BindProjectStage(_stage);
                return true;
            }

            var budget = _tabletop.GetComponent<TabletopActorBudget>();
            var previous = _active;
            // Leave the miniature budget before reading actor activation.
            if (budget != null) budget.Apply(false);
            SaveCastAndCamera(previous);
            try
            {
                SetStage(next, budget, temporary);
                if (!temporary) BindProjectStage(_stage);
                return true;
            }
            catch (Exception ex)
            {
                SetStage(previous, budget, temporary);
                Debug.LogWarning("[Stage] Restored preceding stage: " + ex.Message);
                return false;
            }
        }

        private PlacedStage Prepare(EditableCaseStage prefab)
        {
            string key = prefab.Stage.Id + ":" + prefab.Stage.Version;
            if (_installed.TryGetValue(key, out var entry)) return entry;
            var stage = Instantiate(prefab, _tabletop.sceneRoot1to1, false);
            stage.name = prefab.name;
            stage.gameObject.SetActive(false);
            stage.miniature.gameObject.SetActive(false);
            stage.miniature.SetParent(_tabletop.tabletopProxyRoot, false);
            if (stage.miniatureWalls.Length > 0)
            {
                var cutaway = stage.miniature.gameObject.AddComponent<TabletopRoomCutaway>();
                cutaway.BindObserver(_tabletop.observerCamera);
                for (int i = 0; i < stage.miniatureWalls.Length; i++)
                    cutaway.AddWall(stage.miniatureWalls[i], stage.miniatureWallOutwards[i]);
            }
            stage.RuntimeCast = _actors.Take(stage.actorMarks.Length).ToArray();
            _installed.Add(key, entry = new PlacedStage { Layout = stage });
            return entry;
        }

        private void SetStage(PlacedStage next, TabletopActorBudget budget, bool temporary)
        {
            if (_stage != null)
            {
                _stage.miniature.gameObject.SetActive(false);
                _stage.gameObject.SetActive(false);
            }
            _active = next;
            _stage = next.Layout;
            if (_stage != null)
            {
                HideBaseObjects();
                _stage.gameObject.SetActive(true);
                _stage.miniature.gameObject.SetActive(true);
                if (!temporary)
                {
                    var roam = FindAnyObjectByType<ActorNpcRoamController>();
                    if (roam != null) roam.freeRoamEnabled = false;
                    var crowd = FindAnyObjectByType<NpcCrowdDirector>();
                    if (crowd != null && crowd.enabledScenario) crowd.SetScenarioEnabled(false);
                }
            }
            else RestoreBaseObjects();

            RestoreCastAndCamera(next);
            if (budget != null) budget.maxVisibleInTabletop = next.Budget;
            _tabletop.miniScale = next.Scale;
            if (_stage != null) PositionMiniature();
            _tabletop.SetCaseStage(_stage);
            var library = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library;
            if (library != null) library.SnapshotScope = _tabletop.IsSnapshotEntity;
            if (budget != null) budget.Apply(_tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini);
        }

        private static void BindProjectStage(EditableCaseStage stage) =>
            UnifiedProjectState.Current.BindProjectStage(WelcomeHubProjectState.CurrentProjectId,
                stage != null ? stage.Stage : StageReference.IndoorLiving);

        private void LateUpdate()
        {
            if (_stage != null && _tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini)
                PositionMiniature();
        }

        private void PositionMiniature()
        {
            var projection = _stage.miniature;
            var position = _stage.fullScale.position;
            var origin = _tabletop.WorldToTabletop(position);
            var edge = _tabletop.WorldToTabletop(position + Vector3.right);
            projection.SetPositionAndRotation(origin, _tabletop.WorldToTabletopRot(_stage.fullScale.rotation));
            float parentScale = Mathf.Abs(projection.parent.lossyScale.x);
            if (parentScale > 0.0001f) projection.localScale = Vector3.one * (Vector3.Distance(edge, origin) / parentScale);
        }
    }
}
