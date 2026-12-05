using System.Linq;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>Loads one authored set into the existing director, actor, and camera workspace.</summary>
    public sealed class EditableCaseWorkspace : MonoBehaviour
    {
        private TabletopDirector _tabletop;
        private EditableCaseStage _stage;

        internal static bool TryOpen(EditableCaseStage prefab)
        {
            var table = FindAnyObjectByType<TabletopDirector>();
            if (prefab == null || table == null || table.sceneRoot1to1 == null || table.tabletopProxyRoot == null)
                return false;

            var workspace = table.GetComponent<EditableCaseWorkspace>();
            if (workspace != null) return workspace._stage != null && workspace._stage.caseId == prefab.caseId;
            workspace = table.gameObject.AddComponent<EditableCaseWorkspace>();
            return workspace.Install(table, prefab);
        }

        private bool Install(TabletopDirector table, EditableCaseStage prefab)
        {
            if (prefab.fullScale == null || prefab.miniature == null || prefab.navigation == null ||
                prefab.navigation.navMeshData == null || prefab.entrance == null || prefab.actorMarks == null)
                return false;

            var actors = table.tabletopProxyRoot.GetComponentsInChildren<TabletopProxyFollower>(true)
                .Where(proxy => proxy.actor != null)
                .Select(proxy => proxy.actor.GetComponent<ActorNavigator>())
                .Where(actor => actor != null && actor.transform.IsChildOf(table.sceneRoot1to1))
                .Distinct()
                .OrderBy(actor => actor.GetComponent<SemanticMarker>()?.markerId ?? actor.name, System.StringComparer.Ordinal)
                .ToArray();
            if (actors.Length < prefab.actorMarks.Length) return false;

            _tabletop = table;
            var budget = table.GetComponent<TabletopActorBudget>();
            if (budget != null) budget.Apply(false);
            _stage = Instantiate(prefab, table.sceneRoot1to1, false);
            _stage.name = prefab.name;
            _stage.miniature.SetParent(table.tabletopProxyRoot, false);
            var cutaway = _stage.miniature.gameObject.AddComponent<TabletopRoomCutaway>();
            cutaway.BindObserver(table.observerCamera);
            for (int i = 0; i < _stage.miniatureWalls.Length; i++)
                cutaway.AddWall(_stage.miniatureWalls[i], _stage.miniatureWallOutwards[i]);

            HideBaseSet(actors);
            foreach (string name in new[] { "MiniSet_Living", "MiniSet_Street", "MiniSet_GenericGrid",
                "MiniSet_Space", "MiniSet_Cloud", "FilmSetDressing", "FilmSetScopeKeeper" })
            {
                var original = table.tabletopProxyRoot.Find(name);
                if (original != null) original.gameObject.SetActive(false);
            }

            var roam = FindAnyObjectByType<ActorNpcRoamController>();
            if (roam != null) roam.freeRoamEnabled = false;
            var crowd = FindAnyObjectByType<NpcCrowdDirector>();
            if (crowd != null && crowd.enabledScenario) crowd.SetScenarioEnabled(false);

            _stage.RuntimeCast = actors.Take(_stage.actorMarks.Length).ToArray();
            for (int i = 0; i < actors.Length; i++)
            {
                bool inCase = i < _stage.actorMarks.Length;
                var actor = actors[i];
                actor.gameObject.SetActive(inCase);
                if (!inCase) continue;
                var mark = _stage.actorMarks[i];
                actor.Stop("case-start");
                if (actor.agent != null && actor.agent.isActiveAndEnabled && actor.agent.isOnNavMesh)
                    actor.agent.Warp(mark.position);
                actor.transform.SetPositionAndRotation(mark.position, mark.rotation);
                ActorSelection.Register(actor);
            }
            ActorSelection.Select(actors[0]);
            if (budget != null) budget.maxVisibleInTabletop = _stage.actorMarks.Length;

            _stage.miniature.gameObject.SetActive(true);
            table.SetCaseStage(_stage);
            if (budget != null) budget.Apply(table.currentMode == TabletopDirector.ScaleMode.TabletopMini);
            PositionMiniature();
            var camera = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library?.ShotCamera;
            if (camera != null && _stage.cameraMarks?.Length > 0)
            {
                var mark = _stage.cameraMarks[0];
                camera.transform.SetPositionAndRotation(mark.position, mark.rotation);
            }
            return true;
        }

        private void HideBaseSet(ActorNavigator[] actors)
        {
            foreach (Transform child in _tabletop.sceneRoot1to1)
            {
                if (child == _stage.transform || child.GetComponent<Camera>() != null ||
                    actors.Any(actor => actor.transform == child || actor.transform.IsChildOf(child))) continue;
                if (child.GetComponentInChildren<Renderer>(true) != null ||
                    child.GetComponentInChildren<Collider>(true) != null ||
                    child.GetComponentInChildren<Light>(true) != null)
                    child.gameObject.SetActive(false);
            }
        }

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
