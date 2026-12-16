using System;
using System.Collections.Generic;
using System.IO;
using ShotField.Core;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01
{
    /// <summary>
    /// SP01 观众实验室控制器：
    /// 管理观众试看模式、10Hz 穿玻璃视线采样（含确定性 StepSample 测试钩子）、
    /// 无碰撞体 Layer 5 空间注意力热区标牌、结构化报告生成与 JSON 落盘。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Sp01AudienceLab : MonoBehaviour
    {
        public const float SampleInterval = 0.1f;

        [Serializable]
        public struct SamplePoint
        {
            public float elapsed;
            public Vector3 origin;
            public Vector3 direction;
            public string targetId;
            public Vector3 hitPoint;
        }

        [Serializable]
        public sealed class HotspotStat
        {
            public string targetId = "";
            public string displayName = "";
            public float durationSeconds;
            public float attentionShare;
            public int hitCount;
            public string tier = "low";
        }

        [Serializable]
        public sealed class AudienceReport
        {
            public string projectId = "";
            public string createdAt = "";
            public float totalDuration;
            public int sampleCount;
            public string primaryTargetId = "";
            public float primaryFocusShare;
            public string gazeSource = "head_ray_proxy";
            public List<HotspotStat> hotspots = new List<HotspotStat>();
            public List<string> suggestions = new List<string>();
            public string savedJsonPath = "";
        }

        public static bool ActiveReviewing { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => ActiveReviewing = false;

        public bool IsReviewActive { get; private set; }
        public float ElapsedSeconds { get; private set; }
        public string PrimaryTargetId { get; private set; } = "actor.lead";
        public string CurrentTargetId { get; private set; } = "";
        public AudienceReport LastReport { get; private set; }
        public List<SamplePoint> Samples { get; } = new List<SamplePoint>();
        public Func<Ray?> RayOverride { get; set; }

        readonly Dictionary<string, float> m_TargetDurations = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> m_TargetHits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Transform> m_TargetTransforms = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Vector3> m_TargetLastHit = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
        readonly List<GameObject> m_HotspotObjects = new List<GameObject>();

        float m_StartTime;
        float m_NextSampleAt;
        bool m_HasPrevSample;
        string m_PrevHitId = "";
        bool m_SavedRailVisible = true;
        Transform m_HudRoot;
        Transform m_HotspotsRoot;
        TextMeshPro m_HudText;
        bool m_HudBuilt;

        public event Action StateChanged;

        public static Sp01AudienceLab Ensure()
        {
            var existing = FindAnyObjectByType<Sp01AudienceLab>(FindObjectsInactive.Include);
            if (existing != null) return existing;
            var go = new GameObject("[Sp01AudienceLab]");
            return go.AddComponent<Sp01AudienceLab>();
        }

        void OnDestroy()
        {
            if (IsReviewActive) ActiveReviewing = false;
            ClearHotspots();
            if (m_HudRoot != null) Destroy(m_HudRoot.gameObject);
            if (m_HotspotsRoot != null) Destroy(m_HotspotsRoot.gameObject);
        }

        public void StartAudienceReview(string primaryTargetId = "actor.lead")
        {
            PrimaryTargetId = string.IsNullOrEmpty(primaryTargetId) ? "actor.lead" : primaryTargetId;
            IsReviewActive = true;
            ActiveReviewing = true;
            ElapsedSeconds = 0f;
            CurrentTargetId = "";
            LastReport = null;
            Samples.Clear();
            m_TargetDurations.Clear();
            m_TargetHits.Clear();
            m_TargetTransforms.Clear();
            m_TargetLastHit.Clear();
            ClearHotspots();

            m_HasPrevSample = false;
            m_PrevHitId = "";
            m_StartTime = Time.unscaledTime;
            m_NextSampleAt = 0f;

            var rail = FindAnyObjectByType<Sp01ToolRail>();
            if (rail != null)
            {
                m_SavedRailVisible = rail.Visible;
                rail.SetVisible(false);
            }

            EnsureHudBuilt();
            UpdateHud();
            var ch = FindAnyObjectByType<Sp01SpatialChannel>();
            if (ch != null) ch.FeedbackText = "观众试看已开始（头向射线 10Hz 采样）";
            StateChanged?.Invoke();
        }

        public AudienceReport StopAudienceReview(bool saveReport = true)
        {
            if (!IsReviewActive) return LastReport;

            float finalElapsed = Mathf.Max(ElapsedSeconds, Time.unscaledTime - m_StartTime);
            if (m_HasPrevSample && finalElapsed > ElapsedSeconds)
            {
                AccumulateDuration(m_PrevHitId, finalElapsed - ElapsedSeconds);
                ElapsedSeconds = finalElapsed;
            }

            IsReviewActive = false;
            ActiveReviewing = false;

            var rail = FindAnyObjectByType<Sp01ToolRail>();
            if (rail != null) rail.SetVisible(m_SavedRailVisible);

            LastReport = BuildReport();
            if (saveReport) LastReport.savedJsonPath = SaveReportJson(LastReport);
            RebuildHotspots(LastReport);

            if (m_HudRoot != null) m_HudRoot.gameObject.SetActive(false);

            var ch = FindAnyObjectByType<Sp01SpatialChannel>();
            if (ch != null)
            {
                string pct = (LastReport.primaryFocusShare * 100f).ToString("F0");
                ch.FeedbackText = $"试看结束 · {Samples.Count} 采样 · 主角关注 {pct}%";
            }
            StateChanged?.Invoke();
            return LastReport;
        }

        public AudienceReport ToggleAudienceReview(string primaryTargetId = "actor.lead")
        {
            if (IsReviewActive) return StopAudienceReview(true);
            StartAudienceReview(primaryTargetId);
            return null;
        }

        /// <summary>
        /// 确定性采样步进钩子（PlayMode 测试与 10Hz 定时采样共用）。
        /// </summary>
        public void StepSample(float elapsedSeconds, Ray? overrideRay = null)
        {
            if (!IsReviewActive) return;
            if (elapsedSeconds < 0f) elapsedSeconds = 0f;

            if (m_HasPrevSample && elapsedSeconds > ElapsedSeconds)
                AccumulateDuration(m_PrevHitId, elapsedSeconds - ElapsedSeconds);

            ElapsedSeconds = Mathf.Max(ElapsedSeconds, elapsedSeconds);

            Ray ray = ResolveSampleRay(overrideRay);
            string hitId = SampleThroughGlass(ray, out Transform hitTf, out Vector3 hitPoint);

            CurrentTargetId = hitId;
            Samples.Add(new SamplePoint
            {
                elapsed = ElapsedSeconds,
                origin = ray.origin,
                direction = ray.direction,
                targetId = hitId,
                hitPoint = hitPoint
            });

            if (!string.IsNullOrEmpty(hitId))
            {
                m_TargetHits[hitId] = m_TargetHits.TryGetValue(hitId, out int c) ? c + 1 : 1;
                if (hitTf != null) m_TargetTransforms[hitId] = hitTf;
                if (hitPoint != Vector3.zero) m_TargetLastHit[hitId] = hitPoint;
            }

            m_PrevHitId = hitId;
            m_HasPrevSample = true;

            if (m_HudBuilt && m_HudRoot != null) UpdateHud();
        }

        public void ClearHotspots()
        {
            for (int i = 0; i < m_HotspotObjects.Count; i++)
                if (m_HotspotObjects[i] != null) Destroy(m_HotspotObjects[i]);
            m_HotspotObjects.Clear();
        }

        public string SaveReportJson(AudienceReport report = null)
        {
            var r = report ?? LastReport ?? BuildReport();
            if (r == null) return "";
            string baseDir = !string.IsNullOrEmpty(Sp01Root.SaveDirOverride)
                ? Sp01Root.SaveDirOverride
                : Application.persistentDataPath;
            try
            {
                Directory.CreateDirectory(baseDir);
                string fileName = $"audience_report_{DateTime.Now:yyyyMMdd_HHmmss}.json";
                string path = Path.Combine(baseDir, fileName);
                File.WriteAllText(path, JsonUtility.ToJson(r, true));
                r.savedJsonPath = path;
                Debug.Log($"[SP01LAB] saved audience report -> {path}");
                return path;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SP01LAB] save report failed: " + ex.Message);
                return "";
            }
        }

        void Update()
        {
            if (IsReviewActive)
            {
                if (Sp01CaptureIsolation.Suppressed)
                {
                    if (m_HudRoot != null && m_HudRoot.gameObject.activeSelf) m_HudRoot.gameObject.SetActive(false);
                    return;
                }
                if (m_HudBuilt && m_HudRoot != null && !m_HudRoot.gameObject.activeSelf)
                    m_HudRoot.gameObject.SetActive(true);

                float elapsed = Time.unscaledTime - m_StartTime;
                if (elapsed >= m_NextSampleAt)
                {
                    StepSample(elapsed);
                    m_NextSampleAt = elapsed + SampleInterval;
                }
                FollowHud();
            }

            UpdateHotspotsBillboard();
        }

        Ray ResolveSampleRay(Ray? overrideRay)
        {
            if (overrideRay.HasValue) return overrideRay.Value;
            if (RayOverride != null)
            {
                var custom = RayOverride();
                if (custom.HasValue) return custom.Value;
            }
            var cam = Camera.main;
            if (cam != null) return new Ray(cam.transform.position, cam.transform.forward);
            return new Ray(transform.position, transform.forward);
        }

        string SampleThroughGlass(Ray ray, out Transform resolvedTf, out Vector3 hitPoint)
        {
            resolvedTf = null;
            hitPoint = Vector3.zero;
            var hits = Physics.RaycastAll(ray, 50f, ~0, QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return "";
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col == null) continue;
                if (col.gameObject.layer == 5) continue;
                if (IsLabUiTransform(col.transform)) continue;

                string id = ResolveTargetId(col, out var tf);
                if (!string.IsNullOrEmpty(id))
                {
                    resolvedTf = tf;
                    hitPoint = hits[i].point;
                    return id;
                }

                if (!IsSeeThrough(col)) break;
            }
            return "";
        }

        static bool IsLabUiTransform(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                if (p.name == "Sp01AudienceLab" || p.name == "Sp01AudienceHotspots" ||
                    p.name == "Sp01LabPanel" || p.name == "Sp01NetworkPanel")
                    return true;
            }
            return false;
        }

        static string ResolveTargetId(Collider col, out Transform targetTf)
        {
            targetTf = null;
            var worldItem = col.GetComponentInParent<Sp01WorldItem>();
            if (worldItem != null && !string.IsNullOrEmpty(worldItem.Id))
            {
                targetTf = worldItem.transform;
                var ent = Sp01EntityRegistry.Resolve(worldItem.Id);
                return ent != null ? ent.id : worldItem.Id;
            }

            var piece = col.GetComponentInParent<Sp01Piece>();
            if (piece != null && !string.IsNullOrEmpty(piece.pieceId))
            {
                if (piece.pieceId.StartsWith("ACT_") || piece.pieceId.StartsWith("TRK_") || piece.pieceId.StartsWith("WIN_"))
                    return "";
                targetTf = piece.transform;
                var ent = Sp01EntityRegistry.Resolve(piece.pieceId);
                return ent != null ? ent.id : piece.pieceId;
            }

            var marker = col.GetComponentInParent<SemanticMarker>();
            if (marker != null && !string.IsNullOrEmpty(marker.markerId))
            {
                targetTf = marker.transform;
                var ent = Sp01EntityRegistry.Resolve(marker.markerId);
                return ent != null ? ent.id : marker.markerId;
            }
            return "";
        }

        static bool IsSeeThrough(Collider c)
        {
            var mr = c.GetComponent<MeshRenderer>();
            var m = mr != null ? mr.sharedMaterial : null;
            if (m == null) return false;
            if (m.renderQueue >= 2500) return true;
            if (m.HasProperty("_BaseColor") && m.GetColor("_BaseColor").a < 0.5f) return true;
            if (m.HasProperty("_Color") && m.GetColor("_Color").a < 0.5f) return true;
            return false;
        }

        void AccumulateDuration(string targetId, float dt)
        {
            if (string.IsNullOrEmpty(targetId) || dt <= 0f) return;
            m_TargetDurations[targetId] = m_TargetDurations.TryGetValue(targetId, out float cur) ? cur + dt : dt;
        }

        public AudienceReport BuildReport()
        {
            var report = new AudienceReport
            {
                projectId = string.IsNullOrEmpty(Sp01Projects.CurrentId) ? "SP01" : Sp01Projects.CurrentId,
                createdAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                totalDuration = ElapsedSeconds,
                sampleCount = Samples.Count,
                primaryTargetId = PrimaryTargetId,
                gazeSource = HasEyeTrackingHardware() ? "eye_tracking_or_head" : "head_ray_proxy"
            };

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in m_TargetDurations.Keys) ids.Add(k);
            foreach (var k in m_TargetHits.Keys) ids.Add(k);

            float totalDur = Mathf.Max(0.0001f, ElapsedSeconds);
            int totalHits = Mathf.Max(1, Samples.Count);

            foreach (var id in ids)
            {
                float dur = m_TargetDurations.TryGetValue(id, out float d) ? d : 0f;
                int hits = m_TargetHits.TryGetValue(id, out int h) ? h : 0;
                float share = ElapsedSeconds > 0.001f ? Mathf.Clamp01(dur / totalDur) : Mathf.Clamp01((float)hits / totalHits);
                string tier = share >= 0.35f ? "high" : share >= 0.15f ? "medium" : "low";
                report.hotspots.Add(new HotspotStat
                {
                    targetId = id,
                    displayName = FriendlyName(id),
                    durationSeconds = dur,
                    attentionShare = share,
                    hitCount = hits,
                    tier = tier
                });
            }

            report.hotspots.Sort((a, b) =>
            {
                int cmp = b.attentionShare.CompareTo(a.attentionShare);
                return cmp != 0 ? cmp : b.hitCount.CompareTo(a.hitCount);
            });

            var primaryStat = report.hotspots.Find(h => string.Equals(h.targetId, PrimaryTargetId, StringComparison.OrdinalIgnoreCase));
            if (primaryStat == null && !string.IsNullOrEmpty(PrimaryTargetId))
            {
                var resolved = Sp01EntityRegistry.Resolve(PrimaryTargetId);
                if (resolved != null)
                    primaryStat = report.hotspots.Find(h => string.Equals(h.targetId, resolved.id, StringComparison.OrdinalIgnoreCase));
            }
            report.primaryFocusShare = primaryStat != null ? primaryStat.attentionShare : 0f;

            if (report.sampleCount == 0)
            {
                report.suggestions.Add("暂无有效视线采样，请确保目标物体挂载碰撞体与标识后重测");
            }
            else
            {
                if (report.primaryFocusShare < 0.15f)
                    report.suggestions.Add($"主目标「{FriendlyName(PrimaryTargetId)}」关注度仅 {report.primaryFocusShare * 100f:F0}%，建议推近机位或补强主体照明");
                else if (report.primaryFocusShare < 0.35f)
                    report.suggestions.Add($"主目标「{FriendlyName(PrimaryTargetId)}」关注度 {report.primaryFocusShare * 100f:F0}%，可适当收窄 FOV 突出主体");
                else
                    report.suggestions.Add($"主目标「{FriendlyName(PrimaryTargetId)}」聚焦稳定（{report.primaryFocusShare * 100f:F0}%），构图引导良好");

                if (report.hotspots.Count > 0 && !string.Equals(report.hotspots[0].targetId, PrimaryTargetId, StringComparison.OrdinalIgnoreCase))
                    report.suggestions.Add($"最高注视热点落在「{report.hotspots[0].displayName}」（{report.hotspots[0].attentionShare * 100f:F0}%），建议核查是否分散主戏焦点");
            }

            return report;
        }

        static bool HasEyeTrackingHardware()
        {
            var devices = new List<UnityEngine.XR.InputDevice>();
            UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(UnityEngine.XR.InputDeviceCharacteristics.EyeTracking, devices);
            return devices.Count > 0;
        }

        static string FriendlyName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "未命名";
            if (id.Equals("actor.lead", StringComparison.OrdinalIgnoreCase)) return "主演";
            var ent = Sp01EntityRegistry.Resolve(id);
            if (ent != null && ent.Anchor != null) return ent.Anchor.name;
            return id;
        }

        void RebuildHotspots(AudienceReport report)
        {
            ClearHotspots();
            if (report == null || report.hotspots == null || report.hotspots.Count == 0) return;

            if (m_HotspotsRoot == null)
                m_HotspotsRoot = new GameObject("Sp01AudienceHotspots").transform;
            m_HotspotsRoot.gameObject.SetActive(true);

            int maxCount = Mathf.Min(5, report.hotspots.Count);
            for (int i = 0; i < maxCount; i++)
            {
                var stat = report.hotspots[i];
                Vector3 pos;
                if (m_TargetTransforms.TryGetValue(stat.targetId, out var tf) && tf != null)
                    pos = tf.position + Vector3.up * 0.24f;
                else if (m_TargetLastHit.TryGetValue(stat.targetId, out var hp))
                    pos = hp + Vector3.up * 0.16f;
                else
                    continue;

                var badge = new GameObject($"Hotspot_{i}_{stat.targetId}");
                badge.transform.SetParent(m_HotspotsRoot, false);
                badge.transform.position = pos;

                Color badgeColor = stat.attentionShare >= 0.35f ? SpatialUiKit.Success
                    : stat.attentionShare >= 0.15f ? SpatialUiKit.Warning
                    : SpatialUiKit.MistSilver;

                Sp01RailGfx.Plate("BadgePlate", badge.transform, new Vector2(0.18f, 0.068f),
                    new Color(badgeColor.r, badgeColor.g, badgeColor.b, 0.90f), 0.002f, SpatialUiKit.CornerControl);
                Sp01RailGfx.Label(badge.transform, $"{stat.displayName}\n{stat.attentionShare * 100f:F0}%",
                    0.17f, 0.060f, Sp01RailGfx.Role.Caption, SpatialUiKit.GoldText);

                // 热区标牌严禁挂载 Collider，防止阻挡后续视线/点击射线。
                foreach (var c in badge.GetComponentsInChildren<Collider>(true)) Destroy(c);
                if (!Application.isMobilePlatform)
                {
                    foreach (var r in badge.GetComponentsInChildren<Renderer>(true))
                        r.gameObject.layer = 5;
                }
                if (Application.isMobilePlatform) Sp01DeviceRegister.Ensure(badge);
                m_HotspotObjects.Add(badge);
            }
        }

        void UpdateHotspotsBillboard()
        {
            if (m_HotspotsRoot == null) return;
            bool suppress = Sp01CaptureIsolation.Suppressed;
            if (m_HotspotsRoot.gameObject.activeSelf == suppress) m_HotspotsRoot.gameObject.SetActive(!suppress);
            if (suppress) return;

            var cam = Camera.main;
            if (cam == null) return;
            for (int i = 0; i < m_HotspotObjects.Count; i++)
            {
                var go = m_HotspotObjects[i];
                if (go == null) continue;
                Vector3 dir = go.transform.position - cam.transform.position;
                if (dir.sqrMagnitude > 1e-4f)
                    go.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }
        }

        void EnsureHudBuilt()
        {
            if (!m_HudBuilt)
            {
                m_HudBuilt = true;
                var go = new GameObject("Sp01AudienceLab");
                m_HudRoot = go.transform;

                Sp01RailGfx.Plate("Plate", m_HudRoot, new Vector2(0.64f, 0.12f), SpatialUiKit.Window, 0.006f, SpatialUiKit.CornerCard);
                var labelRoot = new GameObject("HudLabel").transform;
                labelRoot.SetParent(m_HudRoot, false);
                labelRoot.localPosition = new Vector3(-0.075f, 0f, 0f);
                Sp01RailGfx.Label(labelRoot, "观众试看实验室", 0.45f, 0.095f, Sp01RailGfx.Role.Caption, SpatialUiKit.TextPrimary);
                m_HudText = labelRoot.GetComponentInChildren<TextMeshPro>(true);
                if (m_HudText != null) m_HudText.textWrappingMode = TextWrappingModes.Normal;

                Sp01RailGfx.Chip(m_HudRoot, "Btn_StopReview", new Vector3(0.230f, 0f, 0f), new Vector2(0.130f, 0.048f),
                    "结束试看", "ACT_LAB_AUDIENCE_STOP", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Primary);

                if (!Application.isMobilePlatform)
                {
                    foreach (var r in m_HudRoot.GetComponentsInChildren<Renderer>(true))
                        r.gameObject.layer = 5;
                }
                if (Application.isMobilePlatform) Sp01DeviceRegister.Ensure(m_HudRoot.gameObject);
            }
            m_HudRoot.gameObject.SetActive(true);
            FollowHud(true);
        }

        void UpdateHud()
        {
            if (m_HudText == null) return;
            string target = string.IsNullOrEmpty(CurrentTargetId) ? "（无目标）" : FriendlyName(CurrentTargetId);
            string gazeNote = HasEyeTrackingHardware() ? "眼动/头向融合采样" : "当前使用头向射线近似注视（无真机眼动硬件）";
            m_HudText.text = $"观众试看 {ElapsedSeconds:F1}s ｜ 采样 {Samples.Count} ｜ 注视：{target}\n{gazeNote}";
        }

        void FollowHud(bool instant = false)
        {
            var cam = Camera.main;
            if (cam == null || m_HudRoot == null) return;
            var eye = Sp01UiAnchor.Of(cam) ?? cam.transform;
            // Editor 桌面视口下 MainCamera 在 SpatialCamera 盒外，代理头被夹到盒顶前沿；
            // 若继续沿用 +0.18m 上偏会顶出视口上沿，改用紧凑偏移停在 Sp01StatusLine 上方且完整入画。
            bool clampedProxy = Vector3.Distance(eye.position, cam.transform.position) > 0.25f;
            float yOffset = clampedProxy ? 0.095f : 0.18f;
            Vector3 want = Sp01UiAnchor.Clamp(eye.position + eye.forward * 0.72f + eye.up * yOffset, 0.08f);
            Vector3 dir = want - eye.position;
            Quaternion rot = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : eye.rotation;
            if (instant)
                m_HudRoot.SetPositionAndRotation(want, rot);
            else
            {
                m_HudRoot.position = Vector3.Lerp(m_HudRoot.position, want, 0.35f);
                m_HudRoot.rotation = Quaternion.Slerp(m_HudRoot.rotation, rot, 0.35f);
            }
        }
    }
}
