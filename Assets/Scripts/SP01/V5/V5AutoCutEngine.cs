// V5 AI 自动粗剪内核（对标剪映 AI 粗剪的无损落入多轨时间线）：输入镜头集合 + 节奏偏好 + 目标时长，
// 确定性生成可编辑的 RoughCutTimelineDto：视频轨 Clip 入出点、转场、字幕占位、BGM 节拍。
// VR 口径：时间线是用户前方的 2.5D 弧形多轨空间带（每条轨道带 spatialDepthMeters 景深），
// 保留 sourceShotId / editable / humanEdited / locked 标记，人工随时可接管精剪。

using System;
using System.Collections.Generic;
using ShotField.SP01.Harness;
using UnityEngine;

namespace ShotField.SP01.V5
{
    [Serializable]
    public sealed class V5ShotInput
    {
        public string shotId = "";
        public string title = "";
        public string camera = "A";
        public float durationSeconds = 4f;   // 源镜头可用总时长
        public float sourceIn = 0f;          // 源入点（秒）
        public string subjectId = "";
        public string subtitle = "";         // 对白/字幕；为空时生成占位
    }

    [Serializable]
    public sealed class RoughCutClipDto
    {
        public string clipId = "";
        public string sourceShotId = "";
        public string title = "";
        public string camera = "A";
        public string subjectId = "";
        public int order;
        public float timelineStart;
        public float duration;
        public float sourceIn;
        public float sourceOut;
        public string transitionIn = "Cut";
        public float transitionDurationSeconds;
        public bool editable = true;
        public bool humanEdited;
        public bool locked;
        public float spatialLaneZ;
    }

    [Serializable]
    public sealed class RoughCutSubtitleDto
    {
        public string subtitleId = "";
        public string clipId = "";
        public string sourceShotId = "";
        public string text = "";
        public float start;
        public float duration;
        public bool placeholder = true;
        public bool editable = true;
        public bool humanEdited;
        public bool locked;
        public float spatialLaneZ;
    }

    [Serializable]
    public sealed class RoughCutBeatDto
    {
        public string beatId = "";
        public float time;
        public int index;
        public float strength = 1f;
        public bool downbeat;
        public float spatialLaneZ;
    }

    [Serializable]
    public sealed class RoughCutTrackDto
    {
        public string trackId = "";
        public string kind = "video"; // video | subtitle | audio
        public string title = "";
        public float spatialDepthMeters = -0.4f;
        public List<RoughCutClipDto> clips = new List<RoughCutClipDto>();
        public List<RoughCutSubtitleDto> subtitles = new List<RoughCutSubtitleDto>();
        public List<RoughCutBeatDto> beats = new List<RoughCutBeatDto>();
    }

    [Serializable]
    public sealed class RoughCutTimelineDto
    {
        public string timelineId = "";
        public string projectId = "";
        public string rhythm = "Balanced";
        public float targetDurationSeconds;
        public float durationSeconds;
        public float bpm = 110f;
        public int version = 1;
        public bool humanEditable = true;
        public bool locked;
        public List<RoughCutTrackDto> tracks = new List<RoughCutTrackDto>();
        public List<string> warnings = new List<string>();

        public RoughCutTrackDto TrackOf(string kind)
        {
            for (int i = 0; i < tracks.Count; i++)
                if (tracks[i] != null && tracks[i].kind == kind) return tracks[i];
            return null;
        }

        public RoughCutTrackDto VideoTrack => TrackOf("video");
        public RoughCutTrackDto SubtitleTrack => TrackOf("subtitle");
        public RoughCutTrackDto AudioTrack => TrackOf("audio");

        public RoughCutClipDto FindClip(string clipId)
        {
            var track = VideoTrack;
            if (track == null) return null;
            for (int i = 0; i < track.clips.Count; i++)
                if (track.clips[i] != null && track.clips[i].clipId == clipId) return track.clips[i];
            return null;
        }

        /// <summary>人工接管精剪：修改片段的入点/时长并标记 humanEdited（保持非破坏源镜头引用）。</summary>
        public bool MarkHumanEdited(string clipId, float newDuration, float newSourceIn)
        {
            var clip = FindClip(clipId);
            if (clip == null || !clip.editable || clip.locked) return false;
            clip.duration = Mathf.Max(0.1f, newDuration);
            clip.sourceIn = Mathf.Max(0f, newSourceIn);
            clip.sourceOut = clip.sourceIn + clip.duration;
            clip.humanEdited = true;
            return true;
        }
    }

    public static class V5AutoCutEngine
    {
        sealed class RhythmProfile
        {
            public string name;
            public float maxClip;
            public float minClip;
            public float floorClip;
            public float bpm;
            public float transitionSeconds;
            public string transition;
        }

        public static string NormalizeRhythm(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Balanced";
            string s = raw.Trim();
            if (s == "Calm" || s == "Balanced" || s == "Punchy") return s;
            string lower = s.ToLowerInvariant();
            if (lower.Contains("punch") || lower.Contains("fast") || s.Contains("快") || s.Contains("燃")
                || s.Contains("卡点") || s.Contains("动作") || s.Contains("短")) return "Punchy";
            if (lower.Contains("calm") || lower.Contains("slow") || s.Contains("慢") || s.Contains("文艺")
                || s.Contains("抒情") || s.Contains("缓") || s.Contains("静") || s.Contains("长镜头")) return "Calm";
            return "Balanced";
        }

        static RhythmProfile ProfileOf(string rhythm)
        {
            switch (NormalizeRhythm(rhythm))
            {
                case "Punchy": return new RhythmProfile { name = "Punchy", maxClip = 2.2f, minClip = 0.8f, floorClip = 0.4f, bpm = 132f, transitionSeconds = 0.12f, transition = "Cut" };
                case "Calm": return new RhythmProfile { name = "Calm", maxClip = 5.0f, minClip = 1.4f, floorClip = 0.6f, bpm = 84f, transitionSeconds = 0.6f, transition = "CrossDissolve" };
                default: return new RhythmProfile { name = "Balanced", maxClip = 3.5f, minClip = 1.0f, floorClip = 0.5f, bpm = 108f, transitionSeconds = 0.35f, transition = "Cut" };
            }
        }

        public static RoughCutTimelineDto Build(string projectId, IList<V5ShotInput> shots, string rhythm, float targetDurationSeconds)
        {
            var profile = ProfileOf(rhythm);
            float target = float.IsNaN(targetDurationSeconds) || float.IsInfinity(targetDurationSeconds)
                ? 0f : Mathf.Clamp(targetDurationSeconds, 0f, 600f);

            var valid = new List<V5ShotInput>();
            var available = new List<float>();
            if (shots != null)
            {
                for (int i = 0; i < shots.Count; i++)
                {
                    var s = shots[i];
                    if (s == null) continue;
                    float dur = IsFinite(s.durationSeconds) ? Mathf.Max(0f, s.durationSeconds) : 0f;
                    float inPoint = IsFinite(s.sourceIn) ? Mathf.Clamp(s.sourceIn, 0f, dur) : 0f;
                    float avail = dur - inPoint;
                    if (avail <= 0.01f) continue;
                    valid.Add(s);
                    available.Add(avail);
                }
            }

            var timeline = new RoughCutTimelineDto
            {
                projectId = projectId ?? "",
                rhythm = profile.name,
                targetDurationSeconds = target,
                bpm = profile.bpm,
                humanEditable = true
            };

            var videoTrack = new RoughCutTrackDto { trackId = "track.video", kind = "video", title = "视频轨", spatialDepthMeters = 0f };
            var subtitleTrack = new RoughCutTrackDto { trackId = "track.subtitle", kind = "subtitle", title = "字幕轨", spatialDepthMeters = -0.18f };
            var audioTrack = new RoughCutTrackDto { trackId = "track.audio", kind = "audio", title = "BGM 节拍轨", spatialDepthMeters = -0.32f };
            timeline.tracks.Add(videoTrack);
            timeline.tracks.Add(subtitleTrack);
            timeline.tracks.Add(audioTrack);

            if (valid.Count == 0)
            {
                timeline.warnings.Add("没有可用镜头，未生成粗剪片段");
                timeline.timelineId = MakeTimelineId(projectId, profile.name, target, timeline);
                return timeline;
            }

            var lengths = new List<float>(valid.Count);
            float sum = 0f;
            for (int i = 0; i < valid.Count; i++)
            {
                float len = Mathf.Min(available[i], profile.maxClip);
                len = Mathf.Max(len, Mathf.Min(available[i], profile.minClip));
                lengths.Add(len);
                sum += len;
            }

            if (target > 0.01f && Mathf.Abs(sum - target) > 0.001f)
            {
                if (sum > target)
                {
                    float totalFloor = 0f;
                    for (int i = 0; i < lengths.Count; i++) totalFloor += Mathf.Min(available[i], profile.floorClip);
                    if (target <= totalFloor)
                    {
                        float k = target / Mathf.Max(1e-4f, totalFloor);
                        for (int i = 0; i < lengths.Count; i++) lengths[i] = Mathf.Min(available[i], profile.floorClip) * k;
                    }
                    else
                    {
                        float excess = sum - target;
                        float reducible = sum - totalFloor;
                        float k = reducible > 1e-4f ? Mathf.Clamp01(excess / reducible) : 0f;
                        for (int i = 0; i < lengths.Count; i++)
                        {
                            float floor = Mathf.Min(available[i], profile.floorClip);
                            lengths[i] = lengths[i] - (lengths[i] - floor) * k;
                        }
                    }
                }
                else
                {
                    float room = 0f;
                    for (int i = 0; i < lengths.Count; i++) room += available[i] - lengths[i];
                    if (room > 1e-4f)
                    {
                        float add = Mathf.Min(target - sum, room);
                        float ratio = add / room;
                        for (int i = 0; i < lengths.Count; i++)
                            lengths[i] += (available[i] - lengths[i]) * ratio;
                    }
                    else
                    {
                        timeline.warnings.Add("可用素材总时长不足目标时长，已按实际素材落轨");
                    }
                }
            }

            // 三位小数取整并做尾差回补，尽量精确贴合目标时长。
            for (int i = 0; i < lengths.Count; i++) lengths[i] = Mathf.Max(0.05f, Round3(lengths[i]));
            if (target > 0.01f)
            {
                float actual = 0f;
                for (int i = 0; i < lengths.Count; i++) actual += lengths[i];
                float diff = Round3(target - actual);
                int last = lengths.Count - 1;
                float adjusted = Mathf.Clamp(lengths[last] + diff, 0.05f, available[last]);
                lengths[last] = Round3(adjusted);
            }

            float cursor = 0f;
            string prevCamera = null;
            for (int i = 0; i < valid.Count; i++)
            {
                var src = valid[i];
                float len = lengths[i];
                float inPoint = IsFinite(src.sourceIn) ? Mathf.Max(0f, src.sourceIn) : 0f;
                string transition = "Cut";
                float transDur = 0f;
                if (i == 0)
                {
                    transition = profile.name == "Punchy" ? "Cut" : "FadeIn";
                    transDur = profile.name == "Punchy" ? 0f : Round3(Mathf.Min(0.3f, len * 0.25f));
                }
                else if (profile.name == "Calm") transition = profile.transition;
                else if (profile.name == "Balanced" && prevCamera != null && prevCamera != src.camera) transition = "CrossDissolve";
                if (transition == "CrossDissolve")
                    transDur = Round3(Mathf.Min(profile.transitionSeconds, Mathf.Min(len * 0.3f, lengths[i - 1] * 0.3f)));

                string clipId = "clip_" + (i + 1).ToString("D3");
                videoTrack.clips.Add(new RoughCutClipDto
                {
                    clipId = clipId,
                    sourceShotId = string.IsNullOrEmpty(src.shotId) ? clipId : src.shotId,
                    title = string.IsNullOrEmpty(src.title) ? "镜头 " + (i + 1) : src.title,
                    camera = string.IsNullOrEmpty(src.camera) ? "A" : src.camera,
                    subjectId = src.subjectId ?? "",
                    order = i,
                    timelineStart = Round3(cursor),
                    duration = len,
                    sourceIn = Round3(inPoint),
                    sourceOut = Round3(inPoint + len),
                    transitionIn = transition,
                    transitionDurationSeconds = transDur,
                    editable = true,
                    spatialLaneZ = 0f
                });

                bool hasRealSub = !string.IsNullOrWhiteSpace(src.subtitle);
                float subStart = Round3(cursor + Mathf.Min(0.1f, len * 0.1f));
                float subDur = Round3(Mathf.Max(0.2f, len - Mathf.Min(0.2f, len * 0.2f)));
                subtitleTrack.subtitles.Add(new RoughCutSubtitleDto
                {
                    subtitleId = "sub_" + (i + 1).ToString("D3"),
                    clipId = clipId,
                    sourceShotId = videoTrack.clips[videoTrack.clips.Count - 1].sourceShotId,
                    text = hasRealSub ? src.subtitle.Trim() : ("字幕占位 " + (i + 1).ToString("D2")),
                    start = subStart,
                    duration = subDur,
                    placeholder = !hasRealSub,
                    editable = true,
                    spatialLaneZ = subtitleTrack.spatialDepthMeters
                });

                cursor += len;
                prevCamera = src.camera;
            }

            timeline.durationSeconds = Round3(cursor);
            float beatInterval = 60f / profile.bpm;
            int beatIndex = 0;
            for (float t = 0f; t <= timeline.durationSeconds + 1e-4f && beatInterval > 0.01f; t += beatInterval)
            {
                bool downbeat = beatIndex % 4 == 0;
                audioTrack.beats.Add(new RoughCutBeatDto
                {
                    beatId = "beat_" + beatIndex.ToString("D3"),
                    time = Round3(t),
                    index = beatIndex,
                    downbeat = downbeat,
                    strength = downbeat ? 1f : 0.65f,
                    spatialLaneZ = audioTrack.spatialDepthMeters
                });
                beatIndex++;
                if (beatIndex > 512) break;
            }

            timeline.timelineId = MakeTimelineId(projectId, profile.name, target, timeline);
            return timeline;
        }

        static string MakeTimelineId(string projectId, string rhythm, float target, RoughCutTimelineDto timeline)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(projectId ?? "").Append('|').Append(rhythm).Append('|').Append(target.ToString("F2")).Append('|');
            var vt = timeline.VideoTrack;
            if (vt != null)
            {
                for (int i = 0; i < vt.clips.Count; i++)
                {
                    var c = vt.clips[i];
                    sb.Append(c.sourceShotId).Append(':').Append(c.duration.ToString("F3")).Append(':')
                      .Append(c.sourceIn.ToString("F3")).Append(';');
                }
            }
            return "autocut." + HarnessValidator.Sha256Hex(sb.ToString()).Substring(0, 10);
        }

        static float Round3(float v) => Mathf.Round(v * 1000f) / 1000f;
        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
