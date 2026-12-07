using System.Linq;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class EditableCaseWorkspace
    {
        private sealed class PlacedStage
        {
            internal EditableCaseStage Layout;
            internal ActorState[] Cast;
            internal ShotCameraState Camera;
            internal int Budget;
            internal float Scale;
        }

        private static readonly string[] BaseMiniatures =
        {
            "MiniSet_Living", "MiniSet_Street", "MiniSet_GenericGrid", "MiniSet_Space",
            "MiniSet_Cloud", "FilmSetDressing", "FilmSetScopeKeeper"
        };

        private void HideBaseObjects()
        {
            if (_baseObjects.Count != 0) return;
            foreach (Transform child in _tabletop.sceneRoot1to1)
            {
                if (child.GetComponent<EditableCaseStage>() != null || child.GetComponent<Camera>() != null ||
                    _actors.Any(actor => actor.transform == child || actor.transform.IsChildOf(child))) continue;
                if (child.GetComponentInChildren<Renderer>(true) != null ||
                    child.GetComponentInChildren<Collider>(true) != null ||
                    child.GetComponentInChildren<Light>(true) != null) ParkBaseObject(child.gameObject);
            }
            foreach (string label in BaseMiniatures)
            {
                var child = _tabletop.tabletopProxyRoot.Find(label);
                if (child != null) ParkBaseObject(child.gameObject);
            }
        }

        private void ParkBaseObject(GameObject target)
        {
            _baseObjects.Add(target, target.activeSelf);
            target.SetActive(false);
        }

        private void RestoreBaseObjects()
        {
            foreach (var item in _baseObjects)
                if (item.Key != null) item.Key.SetActive(item.Value);
            _baseObjects.Clear();
        }

        private void SaveCastAndCamera(PlacedStage slot)
        {
            slot.Cast = _actors.Select(actor => new ActorState
            {
                position = actor.transform.position, rotation = actor.transform.rotation,
                scale = actor.transform.localScale, active = actor.gameObject.activeSelf
            }).ToArray();
            var camera = FindFilmCamera();
            if (camera != null) slot.Camera = ShotCameraState.FromCamera(camera);
            var budget = _tabletop.GetComponent<TabletopActorBudget>();
            slot.Budget = budget != null ? budget.maxVisibleInTabletop : _actors.Length;
            slot.Scale = _tabletop.miniScale;
        }

        private void RestoreCastAndCamera(PlacedStage slot)
        {
            if (slot.Cast == null)
            {
                slot.Scale = _stage.Definition != null ? _stage.Definition.InitialPreviewScale : 0.05f;
                slot.Budget = _stage.actorMarks.Length;
            }
            for (int i = 0; i < _actors.Length; i++)
            {
                var actor = _actors[i];
                var saved = slot.Cast?[i];
                bool active = saved != null ? saved.active : i < slot.Budget;
                actor.Stop("stage change");
                actor.gameObject.SetActive(active);
                if (!active) continue;
                var pos = saved != null ? saved.position : _stage.actorMarks[i].position;
                var rot = saved != null ? saved.rotation : _stage.actorMarks[i].rotation;
                if (actor.agent != null && actor.agent.isActiveAndEnabled && actor.agent.isOnNavMesh)
                    actor.agent.Warp(pos);
                actor.transform.SetPositionAndRotation(pos, rot);
                if (saved != null) actor.transform.localScale = saved.scale;
                ActorSelection.Register(actor);
            }
            foreach (var actor in _actors)
                if (actor.gameObject.activeSelf) { ActorSelection.Select(actor); break; }

            var camera = FindFilmCamera();
            if (camera == null) return;
            if (slot.Camera != null) slot.Camera.ApplyTo(camera);
            else if (_stage != null && _stage.cameraMarks?.Length > 0 && _stage.cameraMarks[0] != null)
            {
                var mark = _stage.cameraMarks[0];
                camera.transform.SetPositionAndRotation(mark.position, mark.rotation);
            }
        }

        private static Camera FindFilmCamera() =>
            FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library?.ShotCamera;
    }
}
