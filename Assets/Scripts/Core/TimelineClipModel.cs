using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>1~5 层时间轴架构分层枚举：机位、演员、道具/载具、音频、灯光。</summary>
    public enum TimelineTrackLayer
    {
        Camera = 0,      // 第 1 层：机位
        Actor = 1,       // 第 2 层：演员
        PropVehicle = 2, // 第 3 层：道具/载具
        Audio = 3,       // 第 4 层：音频
        Light = 4        // 第 5 层：灯光
    }

    /// <summary>空间探针状态绑定骨架：时间切片下的空间坐标、探针置信度与绑定对象。</summary>
    [Serializable]
    public class SpatialProbeBindingDto
    {
        public TimelineTrackLayer layer = TimelineTrackLayer.Camera;
        public string targetId = "";
        public Vector3Dto position;
        public Vector3Dto rotationEuler;
        public bool isBound;
        public bool isOccluded;
        public float confidence = 1.0f;
        public string probeSummary = "";
    }

    /// <summary>
    /// 剪映式时间轴分段：一段 clip = 机位预设 + 时长 + 演员动作引用 + 空间探针绑定。
    /// 纯数据模型，不驱动播放；播放寻道由 RuntimeUI 层 ChainTimelineController 衔接 DirectorTimeline。
    /// </summary>
    [Serializable]
    public class TimelineClipDto
    {
        public string clipId = "";
        public string shotId = "";
        public int cameraPresetId = 0;
        public Vector3Dto anchor;
        public string actorId = "";
        public string actionTag = "";
        public float durationSeconds = 4.0f;
        public string intent = "";
        public TimelineTrackLayer primaryLayer = TimelineTrackLayer.Camera;
        public ActorTake actorTake;
        public string actorTakeProjectId = "";
        public string actorTakeScenePath = "";
        public List<SpatialProbeBindingDto> probeBindings = new List<SpatialProbeBindingDto>();

        public void BindProbe(TimelineTrackLayer layer, string targetId, Vector3 pos, bool bound = true)
        {
            if (probeBindings == null) probeBindings = new List<SpatialProbeBindingDto>();
            var existing = probeBindings.Find(p => p.layer == layer);
            if (existing == null)
            {
                existing = new SpatialProbeBindingDto { layer = layer };
                probeBindings.Add(existing);
            }
            existing.targetId = targetId ?? "";
            existing.position = pos;
            existing.isBound = bound;
            existing.confidence = bound ? 1.0f : 0f;
            existing.probeSummary = $"{layer}:{existing.targetId}@{pos}";
        }

        public bool TryGetProbe(TimelineTrackLayer layer, out SpatialProbeBindingDto probe)
        {
            var found = probeBindings?.Find(p => p.layer == layer);
            if (found != null && found.isBound)
            {
                probe = found;
                return true;
            }
            probe = null;
            return false;
        }
    }

    /// <summary>
    /// clip 有序列表：拼接 / 排序 / 删段 / 按时间定位分段。
    /// 每轨独立顺序累计，五轨并行播放。
    /// </summary>
    [Serializable]
    public partial class TimelineChainModel
    {
        public List<TimelineClipDto> clips = new List<TimelineClipDto>();

        public int Count => clips != null ? clips.Count : 0;

        public float TotalDuration
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < Count; i++)
                    if (clips[i] != null) total = Mathf.Max(total, StartTime(i) + ClipDuration(clips[i]));
                return total;
            }
        }

        public void Add(TimelineClipDto clip)
        {
            if (clip != null) clips.Add(clip);
        }

        public bool AddCapture(ShotData shot)
        {
            if (shot == null || clips.Exists(clip => clip?.shotId == shot.shotId)) return false;
            int draft = clips.FindIndex(clip => clip?.primaryLayer == TimelineTrackLayer.Camera &&
                clip.clipId?.StartsWith("cam_", StringComparison.Ordinal) == true);
            var replacement = new TimelineClipDto
            {
                clipId = shot.shotId,
                shotId = shot.shotId,
                primaryLayer = TimelineTrackLayer.Camera,
                durationSeconds = Mathf.Max(shot.take?.duration ?? 0f, shot.trajectory?.totalDuration > 0f
                    ? shot.trajectory.totalDuration : draft >= 0 ? ClipDuration(clips[draft]) : 5f),
                intent = shot.intent
            };
            if (draft >= 0) clips[draft] = replacement;
            else
            {
                clips.RemoveAll(clip => clip?.primaryLayer == TimelineTrackLayer.Camera &&
                    clip.clipId?.StartsWith("clip_SH_", StringComparison.Ordinal) == true);
                Add(replacement);
            }
            return true;
        }

        public bool RemoveAt(int index)
        {
            if (clips == null || index < 0 || index >= clips.Count) return false;
            clips.RemoveAt(index);
            return true;
        }

        /// <summary>上下移动排序；delta 为 -1 前移、+1 后移，越界返回 false。</summary>
        public bool Move(int index, int delta)
        {
            if (clips == null || index < 0 || index >= clips.Count) return false;
            int target = index + delta;
            if (target < 0 || target >= clips.Count) return false;
            var item = clips[index];
            clips.RemoveAt(index);
            clips.Insert(target, item);
            return true;
        }

        public void Clear() => clips.Clear();

        /// <summary>第 index 段的起始秒数。</summary>
        public float StartTime(int index)
        {
            if (index < 0 || index >= Count || clips[index] == null) return 0f;
            float t = 0f;
            var layer = clips[index].primaryLayer;
            for (int i = 0; i < index; i++)
                if (clips[i]?.primaryLayer == layer) t += ClipDuration(clips[i]);
            return t;
        }

        /// <summary>按当前时间定位分段；越界返回最近端分段，localTime 钳制在本段内。</summary>
        public int ClipAt(float time, out float localTime)
        {
            int camera = ClipAt(time, TimelineTrackLayer.Camera, out localTime);
            if (camera >= 0) return camera;
            var first = clips?.Find(clip => clip != null);
            return first != null ? ClipAt(time, first.primaryLayer, out localTime) : -1;
        }

        public int ClipAt(float time, TimelineTrackLayer layer, out float localTime)
        {
            localTime = 0f;
            int last = -1;
            float start = 0f;
            for (int i = 0; i < Count; i++)
            {
                if (clips[i]?.primaryLayer != layer) continue;
                float dur = ClipDuration(clips[i]);
                if (time < start + dur)
                {
                    localTime = Mathf.Clamp(time - start, 0f, dur);
                    return i;
                }
                start += dur;
                last = i;
            }
            if (last >= 0) localTime = ClipDuration(clips[last]);
            return last;
        }

        private static float ClipDuration(TimelineClipDto clip) => Mathf.Max(0.1f, clip.durationSeconds);
    }
}
