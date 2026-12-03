using System.Collections.Generic;
using ShotField.Core;
using ShotField.Constraints;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 把 AI 提案里的机位建议（及其三镜语义）真正落到 ShotData.camera。
    /// 旧链路只按镜头序号取固定预设，镜3 因此拍到沙发背；这里按角色/道具实时位置算朝向与焦点。
    /// </summary>
    public static class AiShotFraming
    {
        public static int PresetIdFor(CameraStyle style) => style switch
        {
            CameraStyle.Rail => (int)CameraPresetId.Side,
            CameraStyle.Handheld => (int)CameraPresetId.Front,
            CameraStyle.Fixed => (int)CameraPresetId.Front,
            _ => (int)CameraPresetId.Current
        };

        public static CameraStyle SuggestionStyle(ProposalContractDto proposal, int index)
        {
            if (proposal?.cameraSuggestions == null || proposal.shots == null || index >= proposal.shots.Count)
                return CameraStyle.Undecided;
            string shotId = proposal.shots[index]?.shotId ?? "";
            for (int i = 0; i < proposal.cameraSuggestions.Count; i++)
            {
                var s = proposal.cameraSuggestions[i];
                if (s != null && (string.Equals(s.shotId, shotId, System.StringComparison.Ordinal) ||
                                  string.Equals(s.shotId, "S" + (index + 1).ToString("00"), System.StringComparison.Ordinal)))
                    return s.style;
            }
            return index < proposal.cameraSuggestions.Count
                ? proposal.cameraSuggestions[index]?.style ?? CameraStyle.Undecided
                : CameraStyle.Undecided;
        }

        /// <summary>给已创建的镜头写入语义机位，并做主体入画校验。</summary>
        public static void Apply(ProposalContractDto proposal, ShotLibrary library)
        {
            if (proposal?.shots == null || library == null || library.Count == 0) return;
            // 提案落场后要定格排演：否则 NPC 自由漫游会在规划与拍摄之间把演员挪走。
            var roam = Object.FindAnyObjectByType<ActorNpcRoamController>();
            if (roam != null) roam.freeRoamEnabled = false;
            var crowd = Object.FindAnyObjectByType<NpcCrowdDirector>();
            if (crowd != null) crowd.SetScenarioEnabled(false);

            var actors = ActiveActors();
            if (actors.Count == 0) return;

            var entrance = GameObject.Find("ImmersiveEntrance")?.transform;
            Vector3 forward = entrance != null ? entrance.forward : Vector3.forward;
            Vector3 right = entrance != null ? entrance.right : Vector3.right;
            var tea = FindMarker(new[] { "Tea", "茶杯", "茶" });
            Vector3 propPos = tea != null && tea.gameObject.activeInHierarchy
                ? tea.transform.position : ActiveTablePosition(actors[0].transform.position);

            int count = Mathf.Min(proposal.shots.Count, library.Count);
            for (int i = 0; i < count; i++)
            {
                var shot = library.Shots[i];
                if (shot == null) continue;
                var style = SuggestionStyle(proposal, i);
                var state = BuildState(i, style, actors, propPos, entrance, forward, right, out var focusId);
                shot.camera = state;
                shot.intent = (shot.intent ?? "") + "｜机位建议=" + CameraPreset.DisplayName((CameraPresetId)PresetIdFor(style));
                ValidateSubject(shot, focusId);
                Debug.Log($"[AiShotFraming] {shot.shotId} pos={state.position:F3} fov={state.fieldOfView:F1} focus={focusId}");
            }
        }

        private static List<ActorNavigator> ActiveActors()
        {
            var list = new List<ActorNavigator>();
            var all = Object.FindObjectsByType<ActorNavigator>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].gameObject.activeInHierarchy) list.Add(all[i]);
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            if (list.Count > 2) list.RemoveRange(2, list.Count - 2);
            return list;
        }

        private static SemanticMarker FindMarker(string[] keywords)
        {
            var markers = SemanticMarker.All(FindObjectsInactive.Include);
            for (int i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                if (m == null) continue;
                for (int k = 0; k < keywords.Length; k++)
                    if (!string.IsNullOrEmpty(keywords[k]) &&
                        (m.markerId == keywords[k] || m.gameObject.name.IndexOf(keywords[k], System.StringComparison.Ordinal) >= 0))
                        return m;
            }
            return null;
        }

        private static ShotCameraState BuildState(int index, CameraStyle style,
            List<ActorNavigator> actors, Vector3 propPos, Transform entrance,
            Vector3 forward, Vector3 right, out string focusId)
        {
            var a = actors[0].transform.position + Vector3.up * 1.15f;
            var b = actors.Count > 1 ? actors[1].transform.position + Vector3.up * 1.15f : a;
            string actorAId = MarkerIdOf(actors[0]);
            string actorBId = actors.Count > 1 ? MarkerIdOf(actors[1]) : actorAId;
            Vector3 focus;
            Vector3 pos;
            float fov;
            switch (index)
            {
                case 0: // 递茶中景：两人 + 茶几都在画幅内；从入口内侧起机位，避免拍到墙背
                    pos = entrance != null
                        ? entrance.TransformPoint(new Vector3(-0.8f, 1.55f, 0.15f))
                        : (a + b) * 0.5f - forward * 2.2f + Vector3.up * 0.4f;
                    // 用两名演员方向的角平分线定焦点，而不是空间中点；否则靠左的红演员会掉出画幅。
                    var dirA = (a - pos).normalized;
                    var dirB = (b - pos).normalized;
                    var bisector = (dirA + dirB).normalized;
                    if (bisector.sqrMagnitude < 0.01f) bisector = (propPos - pos).normalized;
                    focus = pos + bisector * 2.6f;
                    focus.y = Mathf.Min(focus.y, (a.y + b.y) * 0.5f);
                    fov = 70f; // 广角把两人与茶几信封一起收进画幅
                    focusId = actorAId;
                    break;
                case 1: // 接杯特写：接茶人上半身（含头部）与茶几焦点
                    focus = b + Vector3.up * 0.20f; // b 已含 1.15m 躯干偏移
                    pos = entrance != null ? entrance.TransformPoint(new Vector3(0.55f, 1.25f, 1.42f))
                        : b - forward * 1.6f + right * 0.25f;
                    fov = 42f;
                    focusId = actorBId;
                    break;
                default: // 对视近景：接茶人脸/上半身，绝不拍沙发背
                    focus = b + Vector3.up * 0.30f; // 头部略高于躯干中心
                    pos = entrance != null ? entrance.TransformPoint(new Vector3(0.68f, 1.45f, 1.50f))
                        : b - forward * 1.4f + right * 0.30f;
                    fov = 38f;
                    focusId = actorBId;
                    break;
            }
            if (style == CameraStyle.Fixed) fov -= 3f;
            if (style == CameraStyle.Rail) fov += 4f;
            // 不把摄影机推到墙外；夹回片场范围后重算朝向。
            pos.x = Mathf.Clamp(pos.x, -2.8f, 2.8f);
            pos.y = Mathf.Clamp(pos.y, 0.45f, 2.4f);
            pos.z = Mathf.Clamp(pos.z, -1.0f, 3.8f);
            var state = new ShotCameraState
            {
                position = pos,
                rotation = Quaternion.LookRotation((focus - pos).normalized, Vector3.up),
                fieldOfView = fov,
                aspect = ShotCameraState.DefaultAspect,
                usesUnityCameraRotation = true,
                nearClip = 0.05f,
                farClip = 100f,
                heightAboveFloor = pos.y
            };
            // 夹取位置后重算朝向；镜1再压平俯角，避免角平分线把相机仰/俯到天花板或地面。
            state.rotation = Quaternion.LookRotation((focus - pos).normalized, Vector3.up);
            if (index == 0)
                state.rotation = Quaternion.Euler(7f,
                    entrance != null ? entrance.eulerAngles.y - 7.6f : 44f, 0f);
            return state;
        }

        private static Vector3 ActiveTablePosition(Vector3 fallback)
        {
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].name == "CoffeeTable") return all[i].position;
            return fallback;
        }

        private static string MarkerIdOf(ActorNavigator actor)
        {
            var marker = actor != null ? actor.GetComponent<SemanticMarker>() : null;
            return marker != null && !string.IsNullOrEmpty(marker.markerId) ? marker.markerId : actor.name;
        }

        /// <summary>复用 FramingConstraint 判主体水平入画；再补一条垂直安全区判据。</summary>
        private static void ValidateSubject(ShotData shot, string focusId)
        {
            if (string.IsNullOrEmpty(focusId)) return;
            var probeGo = new GameObject("[AiFramingProbe]") { hideFlags = HideFlags.DontSave };
            var probe = probeGo.AddComponent<FramingConstraint>();
            probe.subjectId = focusId;
            probe.minViewportX = 0.05f;
            probe.maxViewportX = 0.95f;
            var result = probe.Evaluate(shot, null);
            var marker = SemanticMarker.Find(focusId, FindObjectsInactive.Include);
            bool vertical = marker != null &&
                shot.camera.TryProjectToViewport(marker.transform.position + Vector3.up * 1.2f, out var vp) &&
                vp.y >= 0.05f && vp.y <= 0.95f;
            Debug.Log($"[AiShotFraming] {shot.shotId} framing={result.status} vertical={vertical} note={result.detail}");
            if (Application.isPlaying) Object.Destroy(probeGo); else Object.DestroyImmediate(probeGo);
        }
    }
}
