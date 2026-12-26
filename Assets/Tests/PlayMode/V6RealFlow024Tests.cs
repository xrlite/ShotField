// V6 0.2.4 真实创作全流程与稳定性专项（Editor PlayMode 实测，不使用预制示例冒充实拍）。
// 用例一：以《雨夜末班车》新建真实项目，实拍 3 个镜头（第 2 镜重拍保留 2 版），选非最新版本回看/剪辑/导出，并验证重启恢复与原始表演不被覆盖。
// 用例二：连续 10 轮录制→停拍→回看→剪辑台→交付压力测试。
// 说明：PlayMode 测试程序集不引用 Assembly-CSharp，所有 SP01/V5/Harness 类型经反射调用（与既有 V5 测试同口径）。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace ShotField.Tests.PlayMode
{
    [TestFixture]
    public sealed class V6RealFlow024Tests
    {
        // Never replace an earlier audit's evidence on a later run.
        static readonly string OutDir = Environment.GetEnvironmentVariable("SHOTFIELD_TEST_OUTPUT")
            ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../..", "05_验证记录",
                DateTime.Now.ToString("yyyy-MM"), DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_v6_flow"));
        string _createdProject;
        object _priorOfflineChoice;
        bool _restoredChoice;
        bool _priorIgnoreLogs;
        Application.LogCallback _logHandler;
        readonly List<string> _unexpectedErrors = new List<string>();
        int _allowedNoise;

        [Serializable] sealed class TakeInfo
        {
            public string cam, shotId, takeId, file, sha256;
            public int revision, trajSamples, actorFrames;
            public float recordSeconds, trajDuration;
            public int actors, props;
        }
        [Serializable] sealed class RealFlowEvidence
        {
            public string projectId, projectTitle, setKey, startedAt;
            public List<TakeInfo> takes = new List<TakeInfo>();
            public int selectedTakeB, selectedTakeA;
            public int reviewTake, reviewRevision;
            public float reviewDuration, reviewWallSeconds, reviewRefreshHz;
            public int reviewRenderedFrames;
            public string timelineClips = "";
            public bool timelineUsesSelectedB, timelineUsesLatestA, timelineExcludesNewerB;
            public string aspectResult = "";
            public int aspectW, aspectH;
            public string exportDir = "";
            public bool exportFilesReadable;
            public string exportPassportShot = "";
            public int exportPassportRevision;
            public float exportPassportDuration, exportPassportAspect;
            public bool restartProjectRestored, restartATrajRestored, restartBSelectedTrajRestored, restartSequenceRestored;
            public bool restartFilesIntact, restartTimelineRestored, restartAspectRestored, restartActorsRestored;
            public bool originalPerformanceUnchanged;
            public float idleFrameP50Ms, idleFrameP95Ms, idleFrameP99Ms;
            public int deskPreviewRendersDuringPlay; public float deskPlaySeconds, deskPlayHz;
            public long gcMemoryBefore, gcMemoryAfter;
            public float openDeskMs, playBackMs, autoCutMs, deliverMs;
        }
        [Serializable] sealed class StressEvidence
        {
            public int rounds;
            public List<float> roundMs = new List<float>();
            public List<int> revisions = new List<int>();
            public int deliverOk;
            public long memBefore, memAfter;
            public int itemsBefore, itemsAfter;
            public int unexpectedErrors;
            public float frameP50Ms, frameP95Ms, frameP99Ms;
        }
        [Serializable] sealed class ClipMirror
        {
            public string clipId, sourceShotId, title, camera;
            public float duration, sourceIn, sourceOut;
        }
        [Serializable] sealed class TrackMirror
        {
            public string kind, title;
            public List<ClipMirror> clips = new List<ClipMirror>();
        }
        [Serializable] sealed class TimelineMirror
        {
            public string timelineId, projectId, rhythm;
            public float durationSeconds;
            public List<TrackMirror> tracks = new List<TrackMirror>();
            public TrackMirror VideoTrack => tracks.FirstOrDefault(t => t != null && t.kind == "video");
        }
        [Serializable] sealed class PlanMirror
        {
            public string shotId, takeId, path;
            public float durationSeconds;
        }

        static bool IsKnownNoise(string condition, string stack)
        {
            if (string.IsNullOrEmpty(condition)) return false;
            if (condition.Contains("SpatialAdapter Play-to-Device") && condition.Contains("failed to send")) return true;
            if (condition.Contains("RenderTextures are not supported by Play-to-PICO")) return true;
            if (condition == "Assertion failed" && !string.IsNullOrEmpty(stack)
                && stack.Contains("ByteDance.PICO.SpatialAdapter.VideoPlayerMetaData")) return true;
            return false;
        }
        static Type T(string name)
        {
            var t = PlayModeTestHelpers.FindTypeByName(name);
            Assert.IsNotNull(t, "Missing type " + name);
            return t;
        }
        static object Get(Type t, object target, string name)
        {
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            if (p != null) return p.GetValue(target);
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            return f != null ? f.GetValue(target) : null;
        }
        static void SetField(Type t, object target, string name, object value)
        {
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            Assert.IsNotNull(f, "Missing field " + t.Name + "." + name);
            f.SetValue(target, value);
        }
        static object Call(Type t, object target, string name, params object[] args)
        {
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
            {
                if (m.Name != name || m.GetParameters().Length != (args != null ? args.Length : 0)) continue;
                return m.Invoke(target, args);
            }
            Assert.Fail("Missing method " + t.Name + "." + name + "/" + (args != null ? args.Length : 0));
            return null;
        }
        static object New(string typeName) => Activator.CreateInstance(T(typeName));
        static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
        }
        static float Pct(List<float> values, float p)
        {
            if (values == null || values.Count == 0) return 0f;
            var sorted = new List<float>(values);
            sorted.Sort();
            int idx = Mathf.Clamp(Mathf.RoundToInt((sorted.Count - 1) * p), 0, sorted.Count - 1);
            return sorted[idx] * 1000f;
        }
        static IEnumerator WaitFrames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static float SessionDuration() => (float)Get(T("Sp01Session"), null, "Duration");
        static float SessionPlayhead() => (float)Get(T("Sp01Session"), null, "Playhead");
        static int MonitorRendered() => (int)Get(T("Sp01MonitorStill"), null, "RenderedCount");
        static void ResetMonitorCounters() => Call(T("Sp01MonitorStill"), null, "ResetCounters");

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _unexpectedErrors.Clear();
            _allowedNoise = 0;
            _priorIgnoreLogs = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            _logHandler = (condition, stack, type) =>
            {
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                if (IsKnownNoise(condition, stack)) { _allowedNoise++; return; }
                if (_unexpectedErrors.Count < 10) _unexpectedErrors.Add("[" + type + "] " + condition);
            };
            Application.logMessageReceived += _logHandler;
            var guideT = PlayModeTestHelpers.FindTypeByName("Sp01GuideCard");
            var choice = guideT?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
            if (choice != null)
            {
                _priorOfflineChoice = choice.GetValue(null);
                choice.SetValue(null, true);
                _restoredChoice = true;
            }
            LabFeatureFlags.SetOfflineDemo(true);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_logHandler != null) { Application.logMessageReceived -= _logHandler; _logHandler = null; }
            LogAssert.ignoreFailingMessages = true;
            try
            {
                LabFeatureFlags.SetOfflineDemo(false);
                if (_restoredChoice)
                {
                    var guideT = PlayModeTestHelpers.FindTypeByName("Sp01GuideCard");
                    var choice = guideT?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
                    choice?.SetValue(null, _priorOfflineChoice);
                    _restoredChoice = false;
                }
                var projectsT = T("Sp01Projects");
                if (!string.IsNullOrEmpty(_createdProject))
                {
                    try { Call(projectsT, null, "Archive", _createdProject); } catch { }
                    _createdProject = null;
                }
                yield return WaitFrames(4);
            }
            finally
            {
                LogAssert.ignoreFailingMessages = _priorIgnoreLogs;
            }
        }

        IEnumerator OpenRainProject()
        {
            // The test runner keeps static state across fixtures. Start at the same home as a fresh launch.
            var projectsT = T("Sp01Projects");
            Call(projectsT, null, "Reset");
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
            yield return WaitFrames(8);
            Assert.IsTrue((bool)Get(projectsT, null, "Home"), "must start at home");
            var chanT = T("Sp01SpatialChannel");
            var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
            Assert.IsNotNull(channel, "SpatialChannel missing");
            Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
            float deadline = Time.realtimeSinceStartup + 25f;
            while ((bool)Get(projectsT, null, "Home") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse((bool)Get(projectsT, null, "Home"), "must leave home");
            string projectId = (string)Get(projectsT, null, "CurrentId");
            StringAssert.StartsWith("idea-", projectId, "expected the new rain project");
            _createdProject = projectId;
            yield return WaitFrames(2);
            var stageT = T("Sp01ProjectStage");
            var stageComp = UnityEngine.Object.FindAnyObjectByType(stageT, FindObjectsInactive.Include);
            Assert.IsNotNull(stageComp);
            while (stageComp != null && (bool)Get(stageT, stageComp, "IsSeedingIdea") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse((bool)Get(stageT, stageComp, "IsSeedingIdea"), "rain project not ready");
            yield return WaitFrames(8);
        }

        IEnumerator RecordViaChannel(object channel, Type chanT, object rig, Type rigT, string cam, float seconds, List<TakeInfo> sink)
        {
            Call(chanT, channel, "HandleActionTap", "ACT_START");
            Assert.AreEqual("开始：录制中", (string)Get(chanT, channel, "LastFeedback"), "ACT_START feedback");
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < seconds) yield return null;
            Call(chanT, channel, "HandleActionTap", "ACT_STOP");
            float wall = Time.realtimeSinceStartup - t0;
            Assert.AreEqual("停止：已保存", (string)Get(chanT, channel, "LastFeedback"), "ACT_STOP feedback");
            yield return WaitFrames(4);

            var dto = (ShotPassportDto)Call(rigT, rig, "LoadShot", cam, 0);
            Assert.IsNotNull(dto, "take dto missing for " + cam);
            Assert.IsNotNull(dto.cameraTrajectory, "cameraTrajectory missing");
            Assert.IsNotNull(dto.actorTake, "actorTake missing");
            string folder = (string)Get(T("Sp01Root"), null, "SaveDirOverride");
            string file = Path.Combine(folder, dto.shot_id, "rev" + dto.revision.ToString("D3") + ".json");
            Assert.IsTrue(File.Exists(file), "passport file must exist: " + file);
            Assert.Greater(dto.cameraTrajectory.samples.Count, 5, "trajectory samples");
            Assert.Greater(dto.actorTake.keyframes.Count, 5, "actor keyframes");
            Assert.AreEqual(Mathf.Clamp(wall, 0.05f, 1000f), dto.cameraTrajectory.duration, 0.75f, "record duration must match passport duration");
            sink.Add(new TakeInfo
            {
                cam = cam, shotId = dto.shot_id, revision = dto.revision, takeId = dto.actorTake.takeId,
                file = file, sha256 = Sha256(file), recordSeconds = wall, trajDuration = dto.cameraTrajectory.duration,
                trajSamples = dto.cameraTrajectory.samples.Count, actorFrames = dto.actorTake.keyframes.Count,
                actors = dto.actors != null ? dto.actors.Count : 0, props = dto.props != null ? dto.props.Count : 0
            });
        }

        IEnumerator SampleFrames(float seconds, List<float> frames)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end)
            {
                frames.Add(Time.unscaledDeltaTime);
                yield return null;
            }
        }

        // Reload may enumerate the same entities in a different order. IDs survive save/restore.
        Dictionary<string, Vector3> StagePositions(bool actors)
        {
            var wiT = T("Sp01WorldItem");
            var positions = new Dictionary<string, Vector3>();
            foreach (var o in UnityEngine.Object.FindObjectsByType(wiT, FindObjectsInactive.Exclude))
            {
                var c = o as Component;
                if (c == null || (bool)Get(wiT, c, "Actor") != actors) continue;
                string id = (string)Get(wiT, c, "Id");
                Assert.IsNotEmpty(id);
                positions.Add(id, c.transform.localPosition);
            }
            return positions;
        }
        static void CheckRestored(Dictionary<string, Vector3> before, Dictionary<string, Vector3> after)
        {
            CollectionAssert.AreEquivalent(before.Keys, after.Keys, "missing or unexpected entities after reload");
            float maxDelta = 0f;
            foreach (var pair in before)
            {
                float delta = Vector3.Distance(pair.Value, after[pair.Key]);
                Assert.Less(delta, .08f, $"{pair.Key} moved on reload: {pair.Value} -> {after[pair.Key]}");
                maxDelta = Mathf.Max(maxDelta, delta);
            }
            Debug.Log($"[V6FLOW] restored entities={before.Count} orderChanged={!before.Keys.SequenceEqual(after.Keys)} maxDelta={maxDelta:F5}");
        }

        [UnityTest]
        public IEnumerator RealFlow_ThreeShots_Retake_SelectOldTake_Review_Edit_Export_Restart_AllPass()
        {
            LogAssert.ignoreFailingMessages = true;
            Directory.CreateDirectory(OutDir);
            yield return OpenRainProject();
            var ev = new RealFlowEvidence
            {
                projectId = _createdProject,
                startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                gcMemoryBefore = GC.GetTotalMemory(false)
            };
            var projectsT = T("Sp01Projects");
            var meta = Call(projectsT, null, "ReadMeta", _createdProject);
            Assert.IsNotNull(meta, "missing rain project metadata for " + _createdProject);
            ev.projectTitle = (string)Get(meta.GetType(), meta, "title") ?? "";
            ev.setKey = (string)Get(meta.GetType(), meta, "setKey");
            Assert.IsTrue(ev.projectTitle.Contains("雨夜末班车") || ev.setKey == "bus", "project must be 雨夜末班车, got title=" + ev.projectTitle + " setKey=" + ev.setKey);

            var chanT = T("Sp01SpatialChannel");
            var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
            var rootT = T("Sp01Root");
            var root = Get(rootT, null, "Instance");
            var rigT = T("Sp01ShotRig");
            var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
            var dirT = T("Sp01TakeDirector");
            var director = UnityEngine.Object.FindAnyObjectByType(dirT);
            var perfT = T("Sp01Performance");
            var perf = UnityEngine.Object.FindAnyObjectByType(perfT);
            var bridgeT = T("Sp01ExportBridge");
            var bridge = UnityEngine.Object.FindAnyObjectByType(bridgeT);
            var deskT = T("Sp01EditDesk");
            var desk = UnityEngine.Object.FindAnyObjectByType(deskT, FindObjectsInactive.Include);
            var seqT = T("Sp01Sequence");
            var prodT = T("V5ProductionAspectAndDeliver");
            Assert.IsNotNull(channel); Assert.IsNotNull(root); Assert.IsNotNull(rig); Assert.IsNotNull(director);
            Assert.IsNotNull(perf); Assert.IsNotNull(bridge); Assert.IsNotNull(desk);

            // 0) 基线帧时间（静止 1 秒）
            var idleFrames = new List<float>();
            yield return SampleFrames(1.0f, idleFrames);
            ev.idleFrameP50Ms = Pct(idleFrames, 0.50f);
            ev.idleFrameP95Ms = Pct(idleFrames, 0.95f);
            ev.idleFrameP99Ms = Pct(idleFrames, 0.99f);

            var actorsBefore = StagePositions(true);
            Assert.GreaterOrEqual(actorsBefore.Count, 2, "rain project must have both actors");

            // 1) 镜头1：A 机实拍
            var takes = new List<TakeInfo>();
            yield return RecordViaChannel(channel, chanT, rig, rigT, "A", 1.2f, takes);
            Assert.AreEqual("SC01-S01", takes[0].shotId);
            Assert.AreEqual(1, takes[0].revision);

            // 2) 镜头2：切 B 机实拍 rev1
            var sw = Stopwatch.StartNew();
            Call(dirT, director, "Adjust", "swap", null, 5f);
            Assert.AreEqual("B", (string)Get(dirT, director, "Active"), "swap to B");
            yield return WaitFrames(4);
            yield return RecordViaChannel(channel, chanT, rig, rigT, "B", 1.5f, takes);
            Assert.AreEqual("SC01-S02", takes[1].shotId);
            Assert.AreEqual(1, takes[1].revision);
            string bRev1Sha = takes[1].sha256;

            // 3) 镜头2 重拍：B 机 rev2（保留 rev1）
            yield return RecordViaChannel(channel, chanT, rig, rigT, "B", 2.2f, takes);
            Assert.AreEqual("SC01-S02", takes[2].shotId);
            Assert.AreEqual(2, takes[2].revision);
            Assert.IsTrue(File.Exists(takes[1].file), "B rev1 must be kept after retake");
            Assert.AreEqual(bRev1Sha, Sha256(takes[1].file), "B rev1 must not be overwritten by retake");
            Assert.Greater(takes[2].trajDuration, takes[1].trajDuration + 0.3f, "retake should have distinct longer duration");

            // 4) 镜头3：切回 A 机实拍 rev2（A 也保留两版）
            Call(dirT, director, "Adjust", "swap", null, 5f);
            Assert.AreEqual("A", (string)Get(dirT, director, "Active"), "swap back to A");
            yield return WaitFrames(4);
            yield return RecordViaChannel(channel, chanT, rig, rigT, "A", 1.8f, takes);
            Assert.AreEqual("SC01-S01", takes[3].shotId);
            Assert.AreEqual(2, takes[3].revision);
            Assert.AreEqual(takes[0].sha256, Sha256(takes[0].file), "A rev1 must not be overwritten by rev2");
            ev.takes = takes;
            Assert.GreaterOrEqual(takes.Count, 4, "3 shots with 1 retake = 4 takes");
            Assert.Greater(takes[0].actors, 0, "passport must record actors");

            // 5) 剪辑台：排序列 + 用「换 Take」选非最新版（B 选 rev1），并验证机位真的载入该版本
            sw.Restart();
            if (!(bool)Get(deskT, desk, "IsOpen")) Call(deskT, desk, "Toggle");
            yield return WaitFrames(6);
            ev.openDeskMs = (float)sw.Elapsed.TotalMilliseconds;
            Call(deskT, desk, "Handle", "ACT_DESK_SEQ_CLEAR");
            Call(deskT, desk, "Handle", "ACT_DESK_SEQ_ADD_A");
            Call(deskT, desk, "Handle", "ACT_DESK_SEQ_ADD_B");
            string takeNote = (string)Call(deskT, desk, "Handle", "ACT_DESK_SEQ_TAKE");
            Debug.Log("[V6FLOW] desk take note=" + takeNote);
            Assert.AreEqual(1, (int)Call(seqT, null, "SelectedTakeFor", "B"), "B selected take must cycle to older rev1");
            Assert.AreEqual(0, (int)Call(seqT, null, "SelectedTakeFor", "A"), "A selected take remains latest");
            ev.selectedTakeB = 1; ev.selectedTakeA = 0;
            var bRev1 = (ShotPassportDto)Call(rigT, rig, "LoadShot", "B", 1);
            var bRev2 = (ShotPassportDto)Call(rigT, rig, "LoadShot", "B", 0);
            Assert.IsNotNull(bRev1); Assert.IsNotNull(bRev2);
            Assert.AreEqual(1, bRev1.revision); Assert.AreEqual(2, bRev2.revision);
            var trajB = (CameraTrajectory)Call(rigT, rig, "TrajectoryOf", "B");
            Assert.AreEqual(bRev1.cameraTrajectory.duration, trajB.totalDuration, 0.15f, "edit desk must load selected B rev1 into rig");
            Assert.AreEqual(bRev1.cameraTrajectory.duration, SessionDuration(), 0.15f, "session duration must follow selected B rev1");

            // 6) 回看选中的非最新版本（B rev1）：时长/帧/表演都对应 rev1，而不是 rev2
            var lead = Get(perfT, perf, "lead") as Transform;
            Assert.IsNotNull(lead, "missing lead before review");
            var itemType = T("Sp01WorldItem");
            string leadId = (string)Get(itemType, lead.GetComponent(itemType), "Id");
            Assert.AreEqual(bRev1.actorTake.actorId, leadId, "review must use the recorded lead");
            var leadBeforeReplay = lead.localPosition;
            ResetMonitorCounters();
            sw.Restart();
            bool replayStarted = (bool)Call(dirT, director, "PlayBack", "B", -1);
            ev.playBackMs = (float)sw.Elapsed.TotalMilliseconds;
            Assert.IsTrue(replayStarted, "PlayBack B must start");
            Assert.AreEqual(1, (int)Get(dirT, director, "LastReplayTake"), "replay take must be selected older take");
            Assert.AreEqual(1, (int)Get(dirT, director, "LastReplayRevision"), "replay revision must be rev1");
            float replayDur = (float)Get(dirT, director, "LastReplayDuration");
            Assert.AreEqual(bRev1.cameraTrajectory.duration, replayDur, 0.1f, "replay duration must equal rev1 duration");
            Assert.Greater(bRev2.cameraTrajectory.duration - replayDur, 0.3f, "must not replay latest rev2");
            float replayT0 = Time.realtimeSinceStartup;
            float waitDeadline = replayT0 + replayDur + 4f;
            while (Time.realtimeSinceStartup < waitDeadline && SessionPlayhead() < replayDur - 0.05f) yield return null;
            float replayWall = Time.realtimeSinceStartup - replayT0;
            yield return WaitFrames(2);
            ev.reviewTake = (int)Get(dirT, director, "LastReplayTake");
            ev.reviewRevision = (int)Get(dirT, director, "LastReplayRevision");
            ev.reviewDuration = replayDur;
            ev.reviewWallSeconds = replayWall;
            ev.reviewRenderedFrames = MonitorRendered();
            ev.reviewRefreshHz = replayWall > 0.01f ? ev.reviewRenderedFrames / replayWall : 0f;
            Assert.AreEqual(replayDur, replayWall, 0.9f, "actual review time must correspond to take duration");
            Assert.Greater(ev.reviewRenderedFrames, 2, "monitor must actually refresh during replay");
            Debug.Log($"[V6FLOW] review take={ev.reviewTake} rev={ev.reviewRevision} dur={replayDur:F2}s wall={replayWall:F2}s frames={ev.reviewRenderedFrames} hz={ev.reviewRefreshHz:F1}");

            // 回看结束时演员应落在 rev1 表演轨末帧，停止后回到原位
            var lastKey = bRev1.actorTake.keyframes[bRev1.actorTake.keyframes.Count - 1];
            if (lead != null)
            {
                var keyPos = new Vector3(lastKey.px, lastKey.py, lastKey.pz);
                Assert.Less(Vector3.Distance(lead.localPosition, keyPos), 0.08f, "actor must be posed at rev1 take end frame");
            }
            Call(chanT, channel, "HandleActionTap", "ACT_EXITREVIEW");
            yield return WaitFrames(4);
            Assert.IsFalse((bool)Get(dirT, director, "IsReplaying"), "exit review must stop replay");
            if (lead != null)
                Assert.Less(Vector3.Distance(lead.localPosition, leadBeforeReplay), 0.08f, "actor must restore after replay");
            if ((bool)Get(deskT, desk, "IsOpen")) Call(deskT, desk, "Toggle");
            yield return WaitFrames(4);

            // 7) 粗剪：timeline.autocut 必须引用真实选中的 Take（B rev1，而不是最新 rev2）
            var kernelT = T("V5HarnessKernel");
            var kernel = Get(kernelT, null, "Shared");
            string proj = _createdProject;
            var intent = New("HarnessIntent");
            var intentT = intent.GetType();
            SetField(intentT, intent, "tool", "timeline.autocut");
            SetField(intentT, intent, "rhythm", "Balanced");
            SetField(intentT, intent, "targetDurationSeconds", 12f);
            string ver = (string)Call(kernelT, kernel, "CurrentVersion", proj);
            var state = Get(kernelT, kernel, "State");
            Call(state.GetType(), state, "IssueApproval", proj, ver, intent, 1, 300);
            var req = New("HarnessRequest");
            var reqT = req.GetType();
            SetField(reqT, req, "protocol", "sf.draft.1");
            SetField(reqT, req, "projectId", proj);
            SetField(reqT, req, "taskId", "v6_flow");
            SetField(reqT, req, "requestId", "v6_flow_autocut");
            SetField(reqT, req, "baseVersion", ver);
            SetField(reqT, req, "intent", intent);
            sw.Restart();
            var receipt = Call(kernelT, kernel, "Execute", req);
            ev.autoCutMs = (float)sw.Elapsed.TotalMilliseconds;
            var recT = receipt.GetType();
            bool recOk = (bool)Get(recT, receipt, "ok");
            var err = Get(recT, receipt, "error");
            string errMsg = err != null ? (string)Get(err.GetType(), err, "code") + " " + (string)Get(err.GetType(), err, "message") : "";
            Assert.IsTrue(recOk, "autocut must succeed: " + errMsg);
            var resultData = Get(recT, receipt, "resultData");
            var timeline = JsonUtility.FromJson<TimelineMirror>(JsonUtility.ToJson(resultData));
            Assert.IsNotNull(timeline); Assert.IsNotNull(timeline.VideoTrack);
            Assert.GreaterOrEqual(timeline.VideoTrack.clips.Count, 2, "rough cut must include real takes");
            var clipsText = new StringBuilder();
            foreach (var c in timeline.VideoTrack.clips)
            {
                clipsText.Append(c.sourceShotId).Append("[").Append(c.sourceIn.ToString("F2")).Append("-").Append(c.sourceOut.ToString("F2")).Append("] ");
                Assert.IsFalse(string.IsNullOrEmpty(c.sourceShotId), "clip must reference real source shot");
            }
            ev.timelineClips = clipsText.ToString();
            string bRev1Key = "SC01-S02|B|r1";
            string bRev2Key = "SC01-S02|B|r2";
            string aRev2Key = "SC01-S01|A|r2";
            ev.timelineUsesSelectedB = timeline.VideoTrack.clips.Any(c => c.sourceShotId == bRev1Key);
            ev.timelineExcludesNewerB = !timeline.VideoTrack.clips.Any(c => c.sourceShotId == bRev2Key);
            ev.timelineUsesLatestA = timeline.VideoTrack.clips.Any(c => c.sourceShotId == aRev2Key);
            Assert.IsTrue(ev.timelineUsesSelectedB, "rough cut must use selected B rev1: " + ev.timelineClips);
            Assert.IsTrue(ev.timelineExcludesNewerB, "rough cut must not silently use newer B rev2: " + ev.timelineClips);
            Assert.IsTrue(ev.timelineUsesLatestA, "rough cut must include A rev2: " + ev.timelineClips);
            var vaultT = T("V5SubjectVault");
            string timelinePath = Path.Combine((string)Call(vaultT, null, "ProjectDirectory", proj), "roughcut_timeline.json");
            Assert.IsTrue(File.Exists(timelinePath), "timeline file must persist: " + timelinePath);
            var timelineDisk = JsonUtility.FromJson<TimelineMirror>(File.ReadAllText(timelinePath));
            Assert.IsTrue(timelineDisk != null && timelineDisk.VideoTrack != null && timelineDisk.VideoTrack.clips.Any(c => c.sourceShotId == bRev1Key),
                "timeline on disk must reference selected B rev1");

            // 8) 画幅调整 + 导出（使用选中的 B rev1 与 2.39:1 画幅）
            string aspectNote = (string)Call(prodT, null, "SetFormat", "2.39:1");
            ev.aspectResult = aspectNote;
            ev.aspectW = (int)Get(prodT, null, "Width");
            ev.aspectH = (int)Get(prodT, null, "Height");
            Assert.AreEqual(2390, ev.aspectW); Assert.AreEqual(1000, ev.aspectH);
            Assert.IsTrue(File.Exists(Path.Combine((string)Get(rootT, null, "SaveDirOverride"), "production.json")), "production.json must persist aspect");
            var camA = Get(rigT, rig, "cameraA") as Camera;
            Assert.IsNotNull(camA);
            Assert.AreEqual(2390f / 1000f, camA.aspect, 0.01f, "camera aspect applied");

            sw.Restart();
            string deliverNote = (string)Call(prodT, null, "Deliver", bridge, null);
            ev.deliverMs = (float)sw.Elapsed.TotalMilliseconds;
            Assert.IsTrue(deliverNote.StartsWith("已导出到 Exports/"), "deliver must succeed: " + deliverNote);
            string exports = (string)Get(bridgeT, bridge, "ExportRoot");
            var hybridDir = new DirectoryInfo(exports).GetDirectories("Hybrid_*").OrderByDescending(d => d.LastWriteTimeUtc).FirstOrDefault();
            Assert.IsNotNull(hybridDir, "hybrid export dir must exist");
            ev.exportDir = hybridDir.FullName;
            string[] required = { "plan.json", "passport.json", "sequence.json", "prompt.txt", "first.png", "last.png", "performance.anim" };
            bool allReadable = true;
            foreach (var name in required)
            {
                string p = Path.Combine(hybridDir.FullName, name);
                if (!File.Exists(p) || new FileInfo(p).Length < 16) { allReadable = false; Debug.LogError("[V6FLOW] export file missing/empty: " + p); }
            }
            ev.exportFilesReadable = allReadable;
            Assert.IsTrue(allReadable, "all export files must exist and be readable");
            var plan = JsonUtility.FromJson<PlanMirror>(File.ReadAllText(Path.Combine(hybridDir.FullName, "plan.json")));
            Assert.AreEqual("SC01-S02", plan.shotId, "export must be for shot 2");
            Assert.AreEqual(bRev1.cameraTrajectory.duration, plan.durationSeconds, 0.15f, "export duration must be selected B rev1");
            var exportedPassport = JsonUtility.FromJson<ShotPassportDto>(File.ReadAllText(Path.Combine(hybridDir.FullName, "passport.json")));
            ev.exportPassportShot = exportedPassport.shot_id;
            ev.exportPassportRevision = exportedPassport.revision;
            ev.exportPassportDuration = exportedPassport.cameraTrajectory.duration;
            ev.exportPassportAspect = exportedPassport.cameraExtras != null ? exportedPassport.cameraExtras.aspect : 0f;
            Assert.AreEqual(1, exportedPassport.revision, "export passport must be selected non-latest rev1");
            Assert.AreEqual(2390f / 1000f, ev.exportPassportAspect, 0.01f, "export passport must carry 2.39 aspect");
            Debug.Log($"[V6FLOW] exported {hybridDir.FullName} rev={exportedPassport.revision} dur={exportedPassport.cameraTrajectory.duration:F2} aspect={ev.exportPassportAspect:F3}");

            // 9) 重启恢复：记录重启前场景状态 -> 重载场景 -> 核对项目/Take/版本/选中版本/剪辑/画幅/演员
            var actorsBeforeRestart = StagePositions(true);
            var propsBeforeRestart = StagePositions(false);
            CollectionAssert.AreEquivalent(actorsBefore.Keys, actorsBeforeRestart.Keys);
            Assert.IsNotEmpty(propsBeforeRestart);
            string saveDir = (string)Get(rootT, null, "SaveDirOverride");
            string docPath = Path.Combine(saveDir, "project_doc.json");
            Assert.IsTrue(File.Exists(docPath), "project_doc.json must exist");
            string docText = File.ReadAllText(docPath);
            var projectDoc = JsonUtility.FromJson<ProjectDocumentDto>(docText);
            Assert.IsTrue(projectDoc != null && !string.IsNullOrEmpty(projectDoc.sequenceJson)
                && projectDoc.sequenceJson.Contains("\"take\":1"), "sequence selected take must be persisted");

            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
            yield return WaitFrames(10);
            float deadline2 = Time.realtimeSinceStartup + 25f;
            while ((Get(rootT, null, "Instance") == null || UnityEngine.Object.FindAnyObjectByType(rigT) == null) && Time.realtimeSinceStartup < deadline2) yield return null;
            var stageT = T("Sp01ProjectStage");
            var stageReload = UnityEngine.Object.FindAnyObjectByType(stageT, FindObjectsInactive.Include);
            while (stageReload != null && (bool)Get(stageT, stageReload, "IsSeedingIdea") && Time.realtimeSinceStartup < deadline2) yield return null;
            yield return WaitFrames(10);

            var rig2 = UnityEngine.Object.FindAnyObjectByType(rigT);
            var perf2 = UnityEngine.Object.FindAnyObjectByType(perfT);
            Assert.IsNotNull(rig2); Assert.IsNotNull(perf2);
            ev.restartProjectRestored = (string)Get(projectsT, null, "CurrentId") == proj && !(bool)Get(projectsT, null, "Home");
            var meta2 = Call(projectsT, null, "ReadMeta", proj);
            string title2 = meta2 != null ? (string)Get(meta2.GetType(), meta2, "title") : "";
            Assert.IsTrue(ev.restartProjectRestored, "project must restore after restart, current=" + Get(projectsT, null, "CurrentId"));
            Assert.IsTrue(title2.Contains("雨夜末班车"), "project meta must survive restart: " + title2);
            var trajA2 = (CameraTrajectory)Call(rigT, rig2, "TrajectoryOf", "A");
            var trajB2 = (CameraTrajectory)Call(rigT, rig2, "TrajectoryOf", "B");
            ev.restartATrajRestored = Mathf.Abs(trajA2.totalDuration - takes[3].trajDuration) < 0.2f;
            ev.restartBSelectedTrajRestored = Mathf.Abs(trajB2.totalDuration - bRev1.cameraTrajectory.duration) < 0.2f;
            Assert.IsTrue(ev.restartATrajRestored, "A rev2 trajectory must restore; got " + trajA2.totalDuration + " expected " + takes[3].trajDuration);
            Assert.IsTrue(ev.restartBSelectedTrajRestored, "selected B rev1 trajectory must restore (not newest rev2); got " + trajB2.totalDuration + " expected " + bRev1.cameraTrajectory.duration);
            var seqAfter = Call(seqT, null, "Load");
            var segs = Get(seqAfter.GetType(), seqAfter, "segments") as System.Collections.IList;
            ev.restartSequenceRestored = segs != null && segs.Count == 2 && (int)Call(seqT, null, "SelectedTakeFor", "B") == 1;
            Assert.IsTrue(ev.restartSequenceRestored, "sequence + selected take must restore after restart");

            bool filesIntact = true;
            foreach (var t in takes)
            {
                if (!File.Exists(t.file) || Sha256(t.file) != t.sha256) { filesIntact = false; Debug.LogError("[V6FLOW] take file changed/missing: " + t.file); }
            }
            ev.restartFilesIntact = filesIntact;
            ev.originalPerformanceUnchanged = filesIntact;
            Assert.IsTrue(filesIntact, "all original take files (incl. older versions) must remain byte-identical");
            Assert.IsTrue(File.Exists(timelinePath), "timeline file must survive restart");
            var timelineAfter = JsonUtility.FromJson<TimelineMirror>(File.ReadAllText(timelinePath));
            ev.restartTimelineRestored = timelineAfter != null && timelineAfter.VideoTrack != null
                && timelineAfter.VideoTrack.clips.Any(c => c.sourceShotId == bRev1Key);
            Assert.IsTrue(ev.restartTimelineRestored, "rough-cut timeline state must restore");
            string prodText = File.ReadAllText(Path.Combine((string)Get(rootT, null, "SaveDirOverride"), "production.json"));
            ev.restartAspectRestored = prodText.Contains("2390") && prodText.Contains("1000");
            Assert.IsTrue(ev.restartAspectRestored, "aspect state must restore after restart");

            var lead2 = Get(perfT, perf2, "lead") as Transform;
            Assert.IsNotNull(lead2, "lead not restored");
            Assert.AreEqual(leadId, Get(itemType, lead2.GetComponent(itemType), "Id"), "lead identity changed");
            CheckRestored(actorsBeforeRestart, StagePositions(true));
            CheckRestored(propsBeforeRestart, StagePositions(false));
            ev.restartActorsRestored = true;

            ev.gcMemoryAfter = GC.GetTotalMemory(false);
            File.WriteAllText(Path.Combine(OutDir, "real_flow_evidence.json"), JsonUtility.ToJson(ev, true), new UTF8Encoding(false));
            Debug.Log($"[V6FLOW] DONE takes={takes.Count} selectedB={ev.selectedTakeB} reviewRev={ev.reviewRevision} reviewDur={ev.reviewDuration:F2}s wall={ev.reviewWallSeconds:F2}s hz={ev.reviewRefreshHz:F1} exportRev={ev.exportPassportRevision} aspect={ev.aspectW}x{ev.aspectH} restartOK={ev.restartProjectRestored && ev.restartBSelectedTrajRestored && ev.restartTimelineRestored && ev.restartFilesIntact}");
            Assert.IsEmpty(_unexpectedErrors, "unexpected errors during real flow:\n" + string.Join("\n", _unexpectedErrors));
        }

        [UnityTest]
        public IEnumerator Review_Pause_Seek_Hide_Hold_And_Replay_AreIndependent()
        {
            LogAssert.ignoreFailingMessages = true; // SetUp captures unexpected errors separately.
            yield return OpenRainProject();
            var channelType = T("Sp01SpatialChannel");
            var channel = UnityEngine.Object.FindAnyObjectByType(channelType);
            var rigType = T("Sp01ShotRig");
            var rig = UnityEngine.Object.FindAnyObjectByType(rigType);
            var dirType = T("Sp01TakeDirector");
            var director = UnityEngine.Object.FindAnyObjectByType(dirType);
            var hostType = T("Sp01WorkspaceHost");
            var host = UnityEngine.Object.FindAnyObjectByType(hostType);
            var barType = T("Sp01ReviewBar");
            var bar = UnityEngine.Object.FindAnyObjectByType(barType);
            var session = T("Sp01Session");
            void Tap(string id) => Call(channelType, channel, "HandleActionTap", id);
            int Samples() => (int)Get(dirType, director, "m_ReplayRefreshes");
            bool Playing() => (bool)Get(session, null, "Playing");
            yield return RecordViaChannel(channel, channelType, rig, rigType, "A", 2.5f, new List<TakeInfo>());
            ResetMonitorCounters();
            Tap("ACT_REPLAY");
            float firstFrames = Time.realtimeSinceStartup + 1.5f;
            while (Samples() < 2 && Time.realtimeSinceStartup < firstFrames) yield return null;
            Assert.IsTrue(Playing());
            Assert.Greater(Samples(), 1);
            Assert.AreEqual(Samples(), MonitorRendered(), "one render per sample, including first frame");
            Tap("ACT_PAUSE");
            yield return WaitFrames(3);
            int frozen = MonitorRendered();
            float head = SessionPlayhead();
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.AreEqual(head, SessionPlayhead());
            Assert.AreEqual(frozen, MonitorRendered(), "pause must not issue readbacks");
            Assert.IsNull(GameObject.Find("Sp01StatusLinePlate"), "toast must stay outside review");
            Call(barType, bar, "Seek", .2f);
            yield return WaitFrames(4);
            Assert.AreEqual(head + .2f, SessionPlayhead(), .01f);
            Assert.AreEqual(frozen + 1, MonitorRendered(), "a paused seek should submit exactly one pose");
            Tap("ACT_MON_TOGGLE");
            yield return WaitFrames(3);
            Assert.IsFalse((bool)Get(hostType, host, "MonitorVisible"));
            Call(barType, bar, "Seek", .15f);
            yield return WaitFrames(3);
            Assert.AreEqual(frozen + 1, MonitorRendered(), "hidden monitor must not render");
            Tap("ACT_MON_TOGGLE");
            yield return WaitFrames(4);
            Assert.IsTrue((bool)Get(hostType, host, "MonitorVisible"));
            Assert.AreEqual(frozen + 2, MonitorRendered(), "reopen must show the current paused position once");
            for (int run = 1; run <= 3; ++run)
            {
                int before = MonitorRendered();
                Tap("ACT_PLAY");
                float deadline = Time.realtimeSinceStartup + SessionDuration() + 4f;
                while (Playing() && Time.realtimeSinceStartup < deadline) yield return null;
                yield return WaitFrames(3);
                Assert.IsFalse(Playing());
                Assert.AreEqual(SessionDuration(), SessionPlayhead(), .001f);
                Assert.IsTrue((bool)Get(dirType, director, "m_ReplayDone"));
                Assert.AreEqual(run, (int)Get(dirType, director, "m_ReplayRun"));
                Assert.Greater(Samples(), 2);
                Assert.AreEqual(0, (int)Get(dirType, director, "m_ReplayFailures"));
                if (run > 1) Assert.AreEqual(MonitorRendered() - before, Samples(), "replay count must reset");
                double gap = (double)Get(dirType, director, "m_ReplayMaxGap");
                Assert.Less(gap, 1.2, "must exclude pause / idle between runs");
                var card = (SpatialBlockCard)Get(hostType, host, "Monitor");
                Assert.IsTrue(card.CleanMode, "keep the last frame unobstructed");
                int held = MonitorRendered();
                yield return new WaitForSecondsRealtime(1.3f);
                Assert.AreEqual(held, MonitorRendered(), "idle at the end must not render");
                Debug.Log($"[V6REVIEW] run={run} samples={Samples()} maxGapMs={gap * 1000:F0} idleRenders={MonitorRendered() - held}");
            }
            Tap("ACT_EXITREVIEW");
            yield return WaitFrames(4);
            Assert.IsFalse((bool)Get(dirType, director, "IsReplaying"));
            Assert.IsFalse((bool)Get(barType, bar, "Visible"));
            Assert.AreEqual(0f, SessionPlayhead());
            Assert.IsEmpty(_unexpectedErrors, string.Join("\n", _unexpectedErrors));
        }

        [UnityTest]
        public IEnumerator Framing_Idle_Seek_Sectors_Reopen_OnlyRenderChanges()
        {
            // Unity resets this flag between SetUp and the test. The fixture listener still
            // collects unexpected errors and the assertion below fails on them.
            LogAssert.ignoreFailingMessages = true;
            yield return OpenRainProject();
            var deskType = T("Sp01EditDesk");
            var desk = UnityEngine.Object.FindAnyObjectByType(deskType);
            Assert.IsNotNull(desk);
            int Renders() => (int)Get(deskType, desk, "PreviewRenderCount");
            void Act(string command) => Call(deskType, desk, "Handle", command);
            int baseline = Renders();
            Act("ACT_DESK_FRAME");
            yield return WaitFrames(5);
            Assert.IsTrue((bool)Get(deskType, desk, "IsOpen"));
            Assert.AreEqual(baseline + 1, Renders(), "flat view should capture once on open");
            yield return new WaitForSecondsRealtime(1.4f);
            Assert.AreEqual(baseline + 1, Renders(), "idle framing must not repeatedly render");
            Act("ACT_DESK_END");
            yield return WaitFrames(5);
            Assert.AreEqual(SessionDuration(), SessionPlayhead(), .001f);
            Assert.AreEqual(baseline + 2, Renders(), "seek must refresh once");
            Act("ACT_DESK_FRAME_180");
            yield return WaitFrames(5);
            Assert.AreEqual(baseline + 5, Renders(), "three sector views must render once each");
            yield return new WaitForSecondsRealtime(.8f);
            Assert.AreEqual(baseline + 5, Renders(), "do not poll a static panorama");
            Act("ACT_DESK_FRAME_FLAT");
            yield return WaitFrames(4);
            Assert.AreEqual(baseline + 6, Renders(), "return to flat view");
            Act("ACT_DESK_CLOSE");
            yield return WaitFrames(4);
            Assert.IsFalse((bool)Get(deskType, desk, "IsOpen"));
            Act("ACT_DESK_FRAME");
            yield return WaitFrames(5);
            Assert.AreEqual(baseline + 7, Renders(), "reopen must refresh on the same playhead");
            Act("ACT_DESK_PLAY");
            yield return new WaitForSecondsRealtime(.6f);
            Assert.Greater(Renders(), baseline + 8, "playback should advance the live preview");
            if ((bool)Get(T("Sp01Session"), null, "Playing")) Act("ACT_DESK_PLAY");
            yield return WaitFrames(4);
            int paused = Renders();
            yield return new WaitForSecondsRealtime(.8f);
            Assert.AreEqual(paused, Renders(), "paused preview must hold its last frame");
            Act("ACT_DESK_CLOSE");
            yield return WaitFrames(3);
            Assert.IsEmpty(_unexpectedErrors, string.Join("\n", _unexpectedErrors));
            Debug.Log($"[V6FRAME] flat=1 idle=0 seek=1 sectors=3 return=1 reopen=1 playAndPause={paused - baseline - 7} paused=0");
        }

        [UnityTest]
        public IEnumerator Monitor_Aspect_Guides_And_FrameDrag_RespectLayout()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return OpenRainProject();
            var production = T("V5ProductionAspectAndDeliver");
            var session = T("Sp01Session");
            var oldLayout = Get(session, null, "Layout");
            var root = (RectTransform)new GameObject("V6MonitorLayout", typeof(RectTransform)).transform;
            root.sizeDelta = new Vector2(800, 450);
            void CheckPreview(string layout, float aspect)
            {
                bool review = layout == "Review";
                SetField(session, null, "Layout", Enum.Parse(oldLayout.GetType(), layout));
                Assert.IsTrue((bool)Call(T("Sp01MonitorStill"), null, "Apply", root));
                var size = ((RectTransform)root.Find("Still")).sizeDelta;
                var fit = (Vector2)Call(production, null, "Fit", review ? 800f : 656f, review ? 450f : 368f);
                Assert.AreEqual(fit.x, size.x, 1f);
                Assert.AreEqual(fit.y, size.y, 1f);
                Assert.AreEqual(aspect, size.x / size.y, .005f);
                for (int i = 0; i < 4; i++)
                    Assert.AreEqual(!review, root.Find("SafeEdge" + i).gameObject.activeSelf);
            }
            try
            {
                Call(production, null, "SetFormat", "16:9");
                CheckPreview("Scene", 16f / 9);
                Call(production, null, "SetFormat", "9:16");
                CheckPreview("Scene", 9f / 16);
                CheckPreview("Review", 9f / 16);
                CheckPreview("Scene", 9f / 16);
            }
            finally
            {
                SetField(session, null, "Layout", oldLayout);
                UnityEngine.Object.Destroy(root.gameObject);
            }

            var desk = UnityEngine.Object.FindAnyObjectByType(T("Sp01EditDesk"));
            Call(desk.GetType(), desk, "Handle", "ACT_DESK_FRAME");
            yield return WaitFrames(5);
            var grip = GameObject.Find("FrameGrip3").transform;
            var drag = grip.GetComponent(T("Sp01ControlDrag"));
            var start = grip.position;
            var end = start + .10f * grip.right;
            void Feed(UnityEngine.InputSystem.TouchPhase phase, Vector3 p) => Call(drag.GetType(), drag, "Feed", phase, p);
            float Aspect() => (float)Get(production, null, "Aspect");
            Feed(UnityEngine.InputSystem.TouchPhase.Began, start);
            Feed(UnityEngine.InputSystem.TouchPhase.Moved, end);
            Assert.AreEqual(9f / 16, Aspect(), .001f, "drag should only preview");
            Feed(UnityEngine.InputSystem.TouchPhase.Canceled, end);
            Assert.AreEqual(9f / 16, Aspect(), .001f, "cancel must preserve original aspect");
            Feed(UnityEngine.InputSystem.TouchPhase.Began, start);
            Feed(UnityEngine.InputSystem.TouchPhase.Ended, end);
            Assert.Greater(Aspect(), 1f, "release should commit the new frame");
            Debug.Log($"[V6ASPECT] landscape=16:9 portrait=9:16 review=800x450 guides=4/0/4 cancel=9:16 drag={Aspect():F3}");
            Call(desk.GetType(), desk, "Handle", "ACT_DESK_CLOSE");
            yield return WaitFrames(3);
            Assert.IsEmpty(_unexpectedErrors, string.Join("\n", _unexpectedErrors));
        }

        [UnityTest]
        public IEnumerator Stress_10Rounds_Record_Stop_Review_Edit_Deliver_NoLeak()
        {
            LogAssert.ignoreFailingMessages = true;
            Directory.CreateDirectory(OutDir);
            yield return OpenRainProject();
            var chanT = T("Sp01SpatialChannel");
            var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
            var rigT = T("Sp01ShotRig");
            var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
            var dirT = T("Sp01TakeDirector");
            var director = UnityEngine.Object.FindAnyObjectByType(dirT);
            var bridgeT = T("Sp01ExportBridge");
            var bridge = UnityEngine.Object.FindAnyObjectByType(bridgeT);
            var deskT = T("Sp01EditDesk");
            var desk = UnityEngine.Object.FindAnyObjectByType(deskT, FindObjectsInactive.Include);
            var prodT = T("V5ProductionAspectAndDeliver");
            var wiT = T("Sp01WorldItem");
            Assert.IsNotNull(channel); Assert.IsNotNull(rig); Assert.IsNotNull(director);
            Assert.IsNotNull(bridge); Assert.IsNotNull(desk);

            GC.Collect();
            var ev = new StressEvidence
            {
                rounds = 10,
                memBefore = GC.GetTotalMemory(true),
                itemsBefore = UnityEngine.Object.FindObjectsByType(wiT, FindObjectsInactive.Exclude).Length
            };
            var frames = new List<float>();
            for (int r = 0; r < 10; r++)
            {
                float roundStart = Time.realtimeSinceStartup;
                var before = (ShotPassportDto)Call(rigT, rig, "LoadShot", "A", 0);
                int beforeRev = before != null ? before.revision : 0;

                Call(chanT, channel, "HandleActionTap", "ACT_START");
                Assert.AreEqual("开始：录制中", (string)Get(chanT, channel, "LastFeedback"), "round " + r + " start");
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < 0.3f) { frames.Add(Time.unscaledDeltaTime); yield return null; }
                Call(chanT, channel, "HandleActionTap", "ACT_STOP");
                Assert.AreEqual("停止：已保存", (string)Get(chanT, channel, "LastFeedback"), "round " + r + " stop");
                yield return WaitFrames(3);
                var after = (ShotPassportDto)Call(rigT, rig, "LoadShot", "A", 0);
                Assert.IsNotNull(after, "round " + r + " take missing");
                Assert.Greater(after.revision, beforeRev, "round " + r + " revision must increase");
                ev.revisions.Add(after.revision);

                // 回看（选中 take 0=最新）
                Assert.IsTrue((bool)Call(dirT, director, "PlayBack", "A", -1), "round " + r + " PlayBack");
                float replayDur = (float)Get(dirT, director, "LastReplayDuration");
                float deadline = Time.realtimeSinceStartup + replayDur + 4f;
                while (Time.realtimeSinceStartup < deadline && SessionPlayhead() < replayDur - 0.05f) { frames.Add(Time.unscaledDeltaTime); yield return null; }
                yield return WaitFrames(1);
                Call(chanT, channel, "HandleActionTap", "ACT_EXITREVIEW");
                yield return WaitFrames(2);

                // 剪辑台开关 + 页签切换
                if (!(bool)Get(deskT, desk, "IsOpen")) Call(deskT, desk, "Toggle");
                yield return WaitFrames(3);
                Call(deskT, desk, "Handle", "ACT_DESK_TAB_1");
                Call(deskT, desk, "Handle", "ACT_DESK_TAB_0");
                yield return WaitFrames(2);
                if ((bool)Get(deskT, desk, "IsOpen")) Call(deskT, desk, "Toggle");
                yield return WaitFrames(2);

                // 交付
                string deliver = (string)Call(prodT, null, "Deliver", bridge, null);
                if (deliver.StartsWith("已导出到 Exports/")) ev.deliverOk++;
                yield return WaitFrames(2);
                ev.roundMs.Add((float)((Time.realtimeSinceStartup - roundStart) * 1000.0));
            }
            GC.Collect();
            ev.memAfter = GC.GetTotalMemory(true);
            ev.itemsAfter = UnityEngine.Object.FindObjectsByType(wiT, FindObjectsInactive.Exclude).Length;
            ev.unexpectedErrors = _unexpectedErrors.Count;
            ev.frameP50Ms = Pct(frames, 0.50f);
            ev.frameP95Ms = Pct(frames, 0.95f);
            ev.frameP99Ms = Pct(frames, 0.99f);
            File.WriteAllText(Path.Combine(OutDir, "stress_10rounds_evidence.json"), JsonUtility.ToJson(ev, true), new UTF8Encoding(false));

            Assert.AreEqual(10, ev.revisions.Count, "10 rounds must produce 10 takes");
            Assert.AreEqual(10, ev.deliverOk, "all 10 rounds must deliver");
            Assert.AreEqual(ev.itemsBefore, ev.itemsAfter, "no leaked world items after 10 rounds");
            Assert.Less(Math.Abs(ev.memAfter - ev.memBefore), 80L * 1024 * 1024, "managed memory growth must stay bounded (<80MB)");
            Assert.IsEmpty(_unexpectedErrors, "unexpected errors during stress:\n" + string.Join("\n", _unexpectedErrors));
            Debug.Log($"[V6STRESS] rounds=10 revisions={ev.revisions[ev.revisions.Count - 1]} deliverOk={ev.deliverOk} memDelta={(ev.memAfter - ev.memBefore) / (1024 * 1024)}MB p50={ev.frameP50Ms:F1}ms p95={ev.frameP95Ms:F1}ms p99={ev.frameP99Ms:F1}ms");
        }
    }
}
