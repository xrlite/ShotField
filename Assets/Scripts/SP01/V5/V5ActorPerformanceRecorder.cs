using System;
using System.Collections.Generic;
using System.IO;
using ShotField.Core;
using ShotField.SP01.V5.Architecture;
using UnityEngine;

namespace ShotField.SP01.V5
{
    // Root in stage-parent space. Head and both hands in actor-root space.
    [DefaultExecutionOrder(460)]
    public sealed class V5ActorPerformanceRecorder : MonoBehaviour
    {
        [Serializable] sealed class Track
        {
            public string actor, current, original;
            public float speed = 1;
            public CreatorOwnershipScope scope;
            [NonSerialized] public V5CharacterSwapper target;
            [NonSerialized] public ActorTake take;
        }
        [Serializable] sealed class Index { public List<Track> tracks = new(); }
        const string Owner = "local.director";
        Index index = new();
        string folder, project;
        ActorPerformanceClip capture;
        V5CharacterSwapper actor;
        PerformancePoseFrame previous, rest;
        Quaternion view;
        double started;
        float previewStart;
        ActorTake preview;
        readonly Dictionary<V5CharacterSwapper, PerformancePoseFrame> homes = new();
        public bool Recording => capture != null;
        public string Message { get; private set; }
        public string ActiveId => actor ? actor.Id : null;
        public static V5ActorPerformanceRecorder Instance { get; private set; }
        void OnEnable() => Instance = this;
        void OnDisable() { ResetProject(); if (Instance == this) Instance = null; }

        public void ResetProject()
        {
            Restore();
            preview = null;
            capture = null;
            index = new Index();
            folder = project = null;
            actor = null;
        }

        string IndexPath => Path.Combine(folder, "tracks.json");
        string PathOf(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || Path.GetFileName(key) != key)
                throw new InvalidDataException("动作索引无效");
            return Path.Combine(folder, key + ".json");
        }
        void Load()
        {
            string id = V5HarnessKernel.Shared.ActiveProjectId();
            string path = Path.Combine(Sp01Root.SaveDirOverride, "ActorMotions");
            if (id == project && path == folder) return;
            ResetProject();
            var data = File.Exists(Path.Combine(path, "tracks.json"))
                ? JsonUtility.FromJson<Index>(File.ReadAllText(Path.Combine(path, "tracks.json"))) : new Index();
            foreach (var t in data.tracks)
                t.take = ActorTake.FromDto(JsonUtility.FromJson<ActorTakeDto>(File.ReadAllText(Path.Combine(path,
                    Path.GetFileName(t.current) + ".json"))));
            index = data;
            project = id;
            folder = path;
        }

        Track Find(string id) { Load(); return index.tracks.Find(x => x.actor == id); }
        public ActorTake Take(string id) => Find(id)?.take;
        public bool IsLocked(string id) => Find(id)?.scope != null;
        public float Speed(string id) => Find(id)?.speed ?? 1f;
        public string ToggleLock(string id)
        {
            var t = Find(id);
            if (t == null || Recording) return "请先录完一条表演";
            if (t.scope != null && !t.scope.MatchesOwner(Owner, project, OwnershipTarget.Performance, id, t.current))
                return "只有持有人可以解锁";
            var old = t.scope;
            t.scope = old != null ? null : new CreatorOwnershipScope {
                ownerId = Owner, projectId = project, targetKind = OwnershipTarget.Performance,
                targetId = id, baseVersion = t.current
            };
            try { SaveIndex(); } catch { t.scope = old; throw; }
            return t.scope == null ? "已解锁" : "已锁定，录其他演员时同步回放";
        }

        void SaveIndex()
        {
            string pending = IndexPath + ".writing";
            File.WriteAllText(pending, JsonUtility.ToJson(index));
            if (File.Exists(IndexPath)) File.Replace(pending, IndexPath, null);
            else File.Move(pending, IndexPath);
        }

        public string Save(ActorTake take, float speed, bool original = false)
        {
            var old = Find(take.actorId);
            if (old?.scope != null || V5CharacterSwapper.Locked(take.actorId)) return "表演或演员已锁定";
            Directory.CreateDirectory(folder);
            take.takeId = "SP01_Local_" + Guid.NewGuid().ToString("N");
            File.WriteAllText(PathOf(take.takeId), JsonUtility.ToJson(take.ToDto()));
            var track = new Track { actor = take.actorId, current = take.takeId, take = take,
                speed = speed, original = original || old == null ? take.takeId : old.original };
            int i = index.tracks.IndexOf(old);
            if (i < 0) index.tracks.Add(track); else index.tracks[i] = track;
            try { SaveIndex(); }
            catch { if (i < 0) index.tracks.Remove(track); else index.tracks[i] = old; throw; }
            return $"已存 {take.performanceFrames.Count} 帧 · {take.duration:0.00} 秒";
        }

        public string Revert(string id)
        {
            var t = Find(id);
            if (t == null || Recording) return "请先录完一条表演";
            return Save(ActorTake.FromDto(JsonUtility.FromJson<ActorTakeDto>(File.ReadAllText(PathOf(t.original)))), 1);
        }

        void Remember(V5CharacterSwapper target)
        {
            if (!homes.ContainsKey(target)) homes.Add(target, target.Sample(0));
        }
        public void Restore()
        {
            foreach (var pair in homes)
                if (pair.Key) { pair.Key.Pose(pair.Value); pair.Key.EndPose(); }
            homes.Clear();
            preview = null;
        }

        public string Begin(V5CharacterSwapper target)
        {
            Load();
            if (!target || Recording || IsLocked(target.Id) || V5CharacterSwapper.Locked(target.Id))
                return "请选未锁定的演员";
            Restore();
            actor = target;
            Remember(actor);
            rest = previous = actor.Sample(0);
            view = UnityEngine.Camera.main ? UnityEngine.Camera.main.transform.rotation : Quaternion.identity;
            capture = new ActorPerformanceClip { actorId = target.Id };
            capture.AddFrame(rest);
            started = Time.timeAsDouble;
            V5ElasticCrewRoster.Shared.ClaimActor(V5ElasticCrewRoster.LocalDirectorId, target.Id, target.name, true);
            return "正在录表演 · 30 Hz";
        }

        public string Stop()
        {
            if (!Recording) return "没有正在录制的表演";
            if (actor) Tick();
            var clip = capture;
            capture = null;
            Restore();
            if (!actor || clip.Count < 2 || project != V5HarnessKernel.Shared.ActiveProjectId())
                return "未录到有效片段";
            string res = Message = Save(clip.ToActorTake(), 1, true);
            V5ElasticCrewRoster.Shared.MarkTakeRecorded(actor.Id, true, V5ElasticCrewRoster.LocalDirectorId);
            return res;
        }

        public string Preview(V5CharacterSwapper target)
        {
            if (Recording) return "请先停录";
            Restore();
            preview = Take(target.Id);
            if (preview == null) return "还没有表演";
            actor = target;
            previewStart = Time.time;
            return "回放表演";
        }

        void Tick()
        {
            float elapsed = (float)(Time.timeAsDouble - started);
            ApplyTracks(elapsed, true);
            actor.ApplyProxy(rest, view);
            var next = actor.Sample(elapsed);
            while (capture.Count / 30f <= elapsed)
            {
                float time = capture.Count / 30f;
                var frame = PerformancePoseFrame.Lerp(previous, next, Mathf.InverseLerp(previous.time, elapsed, time));
                frame.time = time;
                capture.AddFrame(frame);
            }
            previous = next;
        }

        void LateUpdate()
        {
            if (!Recording && preview == null) return;
            if (!actor || !actor.isActiveAndEnabled || project != V5HarnessKernel.Shared.ActiveProjectId()
                || Sp01Projects.Home) { ResetProject(); return; }
            if (Recording) Tick();
            else if (Time.time - previewStart > preview.duration) Restore();
            else ApplyTracks(Time.time - previewStart, true);
        }

        public void ApplyTracks(float seconds, bool partnersOnly = false)
        {
            Load();
            foreach (var t in index.tracks)
            {
                if (partnersOnly && (t.actor == ActiveId ? Recording : t.scope == null)) continue;
                if (!t.target)
                    t.target = V5CharacterSwapper.Bind(Sp01EntityRegistry.Resolve(t.actor)?.Anchor, t.actor);
                if (!t.target || !t.target.gameObject.activeInHierarchy || !t.take.TrySamplePose(seconds, out var frame)) continue;
                Remember(t.target);
                t.target.Pose(frame);
            }
        }
    }
}
