using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>
    /// 统一实体记录：把演员、道具与机位收口到同一张实体 ID 表，
    /// 消除 SceneEditState 与 ShotLibrary 各自维护状态的双轨漂移。
    /// </summary>
    [Serializable]
    public sealed class SceneEntityRecord
    {
        public string entityId = "";
        public string kind = "actor";
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 scale = Vector3.one;
        public bool active = true;
        public int revision;
    }

    /// <summary>
    /// 统一项目状态枢纽（不破坏 ShotPassportStore JSON 兼容与 SceneSnapshot.Clone 语义）。
    /// 任何沙盘/片场/道具改动均推进 sceneRevision 并自动标记历史镜头 isStale。
    /// </summary>
    public sealed class UnifiedProjectState
    {
        private static UnifiedProjectState _current;
        public static UnifiedProjectState Current => _current ??= new UnifiedProjectState();

        private readonly Dictionary<string, SceneEntityRecord> _entities =
            new Dictionary<string, SceneEntityRecord>(StringComparer.OrdinalIgnoreCase);

        public string ProjectId { get; private set; }
        public StageReference ActiveStage { get; private set; } = StageReference.IndoorLiving;
        public int SceneRevision { get; private set; } = 1;
        public string LastMutationReason { get; private set; } = "init";
        public IReadOnlyDictionary<string, SceneEntityRecord> Entities => _entities;

        public event Action<int, string> OnSceneRevisionChanged;

        public void BindProjectStage(string projectId, StageReference stage)
        {
            if (string.IsNullOrWhiteSpace(projectId) || stage?.IsValid != true) return;
            bool projectChanged = !string.Equals(ProjectId, projectId, StringComparison.Ordinal);
            if (!projectChanged && ActiveStage.Matches(stage)) return;

            _entities.Clear();
            ProjectId = projectId;
            ActiveStage = stage;
            SceneRevision = projectChanged ? 1 : SceneRevision + 1;
            LastMutationReason = projectChanged ? "project-opened" : "stage-changed";
            OnSceneRevisionChanged?.Invoke(SceneRevision, LastMutationReason);
        }

        public int BumpSceneRevision(ShotLibrary library = null, string reason = "scene-edit")
        {
            SceneRevision++;
            LastMutationReason = reason ?? "scene-edit";
            MarkStaleShots(library);
            OnSceneRevisionChanged?.Invoke(SceneRevision, LastMutationReason);
            return SceneRevision;
        }

        public void MarkStaleShots(ShotLibrary library)
        {
            if (library == null) return;
            var list = library.Shots;
            for (int i = 0; i < list.Count; i++)
            {
                var shot = list[i];
                if (shot != null && shot.baseSceneRevision < SceneRevision)
                    shot.isStale = true;
            }
        }

        public void UpsertEntity(string entityId, string kind, Vector3 position, Quaternion rotation, Vector3 scale, bool active = true)
        {
            if (string.IsNullOrWhiteSpace(entityId)) return;
            if (!_entities.TryGetValue(entityId, out var rec))
            {
                rec = new SceneEntityRecord { entityId = entityId };
                _entities[entityId] = rec;
            }
            rec.kind = string.IsNullOrWhiteSpace(kind) ? rec.kind : kind;
            rec.position = position;
            rec.rotation = rotation;
            rec.scale = scale;
            rec.active = active;
            rec.revision = SceneRevision;
        }

        public bool TryGetEntity(string entityId, out SceneEntityRecord record)
        {
            if (string.IsNullOrWhiteSpace(entityId))
            {
                record = null;
                return false;
            }
            return _entities.TryGetValue(entityId, out record);
        }

        public void SyncFromEditState(SceneEditStateDto dto, ShotLibrary library = null)
        {
            if (dto == null) return;
            if (dto.actors != null)
            {
                for (int i = 0; i < dto.actors.Length; i++)
                {
                    var a = dto.actors[i];
                    if (a == null || string.IsNullOrWhiteSpace(a.id)) continue;
                    UpsertEntity(a.id, "actor", a.position, Quaternion.Euler(a.eulerAngles), Vector3.one, true);
                }
            }
            if (dto.props != null)
            {
                for (int i = 0; i < dto.props.Length; i++)
                {
                    var p = dto.props[i];
                    if (p == null || string.IsNullOrWhiteSpace(p.propId)) continue;
                    UpsertEntity(p.propId, "prop", p.position, Quaternion.identity, Vector3.one, true);
                }
            }
            BumpSceneRevision(library, "scene_edit_save");
        }

        public void SyncFromSnapshot(SceneSnapshot snapshot, ShotCameraState cameraState = null)
        {
            if (snapshot?.actors != null)
            {
                for (int i = 0; i < snapshot.actors.Count; i++)
                {
                    var a = snapshot.actors[i];
                    if (a == null || string.IsNullOrWhiteSpace(a.actorId)) continue;
                    UpsertEntity(a.actorId, "actor", a.position, a.rotation, a.scale, a.active);
                }
            }
            if (cameraState != null)
            {
                UpsertEntity("ShotCamera", "camera", cameraState.position, cameraState.CameraRotation, Vector3.one, true);
            }
        }

        public SceneEditStateDto ToEditStateDto()
        {
            var actors = new List<SceneActorDto>();
            var props = new List<ScenePropDto>();
            foreach (var rec in _entities.Values)
            {
                if (string.Equals(rec.kind, "actor", StringComparison.OrdinalIgnoreCase))
                    actors.Add(new SceneActorDto(rec.entityId, rec.position, rec.rotation));
                else if (string.Equals(rec.kind, "prop", StringComparison.OrdinalIgnoreCase))
                    props.Add(new ScenePropDto(rec.entityId, rec.position));
            }
            return new SceneEditStateDto
            {
                actors = actors.ToArray(),
                props = props.ToArray()
            };
        }

        public void ResetForTest()
        {
            _entities.Clear();
            ProjectId = null;
            ActiveStage = StageReference.IndoorLiving;
            SceneRevision = 1;
            LastMutationReason = "reset";
        }
    }
}
