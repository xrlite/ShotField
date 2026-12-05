using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 1:1 真人演绎与基本动作关键帧面板逻辑：
    /// 1) 附身头手 30Hz 录制与回放（ActorPossessionController）；
    /// 2) 常用表演关键帧打点（走近 / 转身 / 拿取 / 对话），写入关键帧列表并驱动自然动画。
    /// </summary>
    public sealed class ActorPerformancePanel : MonoBehaviour
    {
        public string LastNote { get; private set; } = "就绪 · 可录制附身动作或打关键帧";
        public readonly List<ActorKeyframe> Keyframes = new List<ActorKeyframe>();

        private ActorPossessionController _possession;
        private PuppetRefinementController _puppet;
        private int _clipSeq = 1;

        public string TogglePossessRecord()
        {
            if (_possession == null) _possession = ActorPossessionController.FindOrCreate();
            if (_possession.IsRecording)
            {
                _possession.FinishRecording(keep: true);
                return LastNote = $"已停止录制并回放 ({_possession.activeClip?.Count ?? 0} 帧)";
            }

            var actor = ResolveTargetActor();
            if (actor == null) return LastNote = "未找到可附身演员";
            var cam = Camera.main != null ? Camera.main.transform : null;
            var left = ActorPossessionController.FindTrackedHand("XRController_Left");
            var right = ActorPossessionController.FindTrackedHand("XRController_Right");
            _possession.Possess(actor, cam, left, right);
            _possession.StartRecording($"Perf_{_clipSeq++:00}");
            return LastNote = $"正在 1:1 附身录制 [{actor.name}]… 再次点击结束并回放";
        }

        public string TriggerActionKeyframe(string actionName)
        {
            var actor = ResolveTargetActor();
            if (actor == null) return LastNote = "请先在沙盘或场内选中一个演员";

            var nav = actor.GetComponent<ActorNavigator>();
            float t = Time.time;
            if (actionName == "walk" && nav != null)
            {
                Vector3 dst = actor.transform.position + actor.transform.forward * 1.1f;
                nav.MoveTo(dst, false);
            }
            else if (actionName == "turn")
            {
                actor.transform.Rotate(0f, 90f, 0f);
            }
            else
            {
                var anim = actor.GetComponentInChildren<Animator>();
                if (anim != null && anim.HasState(0, Animator.StringToHash("Idle")))
                    anim.CrossFade("Idle", 0.15f);
            }

            Keyframes.Add(new ActorKeyframe(t, actor.transform.position, actor.transform.rotation, actionName));
            return LastNote = $"已记录动作关键帧 [{actionName}] (累计 {Keyframes.Count} 点)";
        }

        internal PuppetRefinementController PoseEditor => _puppet;
        private DirectorTimeline _poseTimeline;
        private ActorTake _poseSource;
        private Transform _poseActor;

        public string TogglePuppetRefine() => _puppet != null && _puppet.IsEditing ? SavePuppetRefine() : BeginPuppetRefine();

        internal string BeginPuppetRefine(DirectorTimeline timeline = null, Transform selectedActor = null,
            ActorTake take = null, float time = 0f)
        {
            if (_puppet != null && _puppet.IsEditing) return LastNote = "请先保存或取消当前精修";
            var actor = selectedActor != null ? selectedActor.gameObject : ResolveTargetActor();
            if (actor == null || !actor.activeInHierarchy) return LastNote = "请先在片场选中演员";
            if (HumanoidThreePointIkDriver.ForActor(actor.transform) == null)
                return LastNote = "当前演员没有可用的人形精修骨架";

            _possession = FindAnyObjectByType<ActorPossessionController>();
            if (timeline == null) timeline = FindAnyObjectByType<DirectorTimeline>();
            if (timeline == null) return LastNote = "当前片场没有时间轴";
            if (_possession?.IsRecording == true || timeline.actorPlayer?.CurrentState == ActorTakePlayer.PlayState.Recording)
                return LastNote = "请先结束演员录制";
            if (timeline.actorPlayer?.actorTransform == actor.transform) timeline.actorPlayer.StopPlayback();
            if (_possession?.possessedActor == actor) _possession.Unpossess();
            actor.GetComponent<ActorNavigator>()?.Stop("pose-refinement");

            var source = take ?? timeline.SelectTakeForRefinement(actor.transform, out time);
            var action = BuildPoseClip(actor, source);
            timeline.SetPoseEditing(true);
            if (_puppet == null) _puppet = gameObject.AddComponent<PuppetRefinementController>();
            if (!_puppet.BeginEdit(actor, action, time / action.duration))
            {
                timeline.SetPoseEditing(false);
                return LastNote = "无法打开演员精修";
            }

            if (selectedActor != null && actor.TryGetComponent<ActorNavigator>(out var navigator))
            {
                ActorSelection.Register(navigator);
                ActorSelection.Select(navigator);
            }
            _poseActor = actor.transform;
            _poseTimeline = timeline;
            _poseSource = source;
            return LastNote = "已打开表演精修";
        }

        internal string SavePuppetRefine(string script = null)
        {
            var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
            var card = workspace != null ? workspace.GetCard(ThreeCardWorkspace.TimelineId) : null;
            if (card == null || !card.TryGetComponent<TimelineCardView>(out var view) ||
                _poseActor == null || _poseTimeline == null)
                return LastNote = "当前片场没有可用的演员轨";

            var clip = _puppet?.SaveEdit();
            bool saved = false;
            if (clip != null)
            {
                var take = clip.ToActorTake();
                if (_poseSource != null)
                    for (int i = 0; i < take.Count; i++)
                    {
                        var key = take.keyframes[i];
                        key.actionTag = _poseSource.Evaluate(key.time).actionTag;
                        take.keyframes[i] = key;
                    }
                saved = view.AddRecordedTake(take, refined: true);
                if (saved) _poseTimeline.StageRefinedTake(_poseActor, take);
            }
            EndPuppetRefine();
            if (!saved) return LastNote = "姿势未写入演员轨";
            if (!WelcomeHubProjectState.SaveProjectMetadata(script ?? WelcomeHubProjectState.PendingScriptText,
                    WelcomeHubProjectState.IsNonInteriorScope))
                return LastNote = "姿势在演员轨 · 本机保存失败，请重试";
            return LastNote = "姿势已存入项目 · 可拍下当前机位";
        }

        internal void CancelPuppetRefine()
        {
            _puppet?.CancelEdit();
            EndPuppetRefine();
        }

        private void EndPuppetRefine()
        {
            if (_poseTimeline != null) _poseTimeline.SetPoseEditing(false);
            _poseTimeline = null;
            _poseActor = null;
            _poseSource = null;
        }

        private static ActorPerformanceClip BuildPoseClip(GameObject actor, ActorTake source)
        {
            var marker = actor.GetComponent<SemanticMarker>();
            var clip = new ActorPerformanceClip
            {
                actorId = source?.actorId ?? (string.IsNullOrEmpty(marker?.markerId) ? actor.name : marker.markerId),
                duration = Mathf.Max(1f / 30f, source?.duration ?? 1f)
            };
            if (source?.performanceFrames?.Count > 0)
                clip.frames.AddRange(source.performanceFrames);
            else if (source != null)
                foreach (var key in source.keyframes)
                    clip.AddFrame(RootPose(key.time, key.position, key.rotation));
            else
                clip.AddFrame(RootPose(0f, actor.transform.position, actor.transform.rotation));
            return clip;
        }

        private static PerformancePoseFrame RootPose(float time, Vector3 position, Quaternion rotation) =>
            new PerformancePoseFrame
            {
                time = time, rootPosition = position, rootRotation = rotation, hasExplicitTargets = true,
                headRotation = Quaternion.identity, leftHandRotation = Quaternion.identity, rightHandRotation = Quaternion.identity
            };

        internal static GameObject ResolveTargetActor()
        {
            var selected = ActorSelection.Current;
            if (selected != null && selected.gameObject.activeInHierarchy) return selected.gameObject;
            foreach (var actor in ActorSelection.All)
                if (actor != null && actor.gameObject.activeInHierarchy) return actor.gameObject;
            return GameObject.Find("ActorA");
        }
    }
}
