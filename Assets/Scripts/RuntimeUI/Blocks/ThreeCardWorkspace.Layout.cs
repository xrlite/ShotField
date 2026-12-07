using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class ThreeCardWorkspace
    {
        private bool _recordingFocus;
        private bool _hadDrawerBeforeRecord;
        private bool _hadDockBeforeRecord;
        private bool _hadTimelineBeforeRecord;
        private bool _hadMonitorBeforeRecord;
        private bool _hadInspectorBeforeRecord;

        internal bool IsRecordingFocus => _recordingFocus;

        /// <summary>一键恢复推荐空间布局（尺寸、距离与排列）。</summary>
        public void ResetLayout()
        {
            var monitorCard = GetCard(MonitorId);
            if (monitorCard != null)
            {
                monitorCard.SetSize(new Vector2(800f, 500f));
                monitorCard.RestoreDefaultDistance(monitorCard.DefaultDistance());
            }
            var timelineCard = GetCard(TimelineId);
            if (timelineCard != null)
            {
                timelineCard.SetSize(new Vector2(860f, 580f));
                timelineCard.RestoreDefaultDistance(timelineCard.DefaultDistance());
            }
            var drawerCard = GetCard(DrawerId);
            if (drawerCard != null)
            {
                drawerCard.SetSize(new Vector2(680f, 520f));
                drawerCard.RestoreDefaultDistance(drawerCard.DefaultDistance());
            }
            _registry?.Layout();
            LastNote = "已恢复推荐空间布局";
            Changed?.Invoke();
        }

        /// <summary>录制态自动收起无关窗口，保留导演监视器与轻量控制。</summary>
        public void SetRecordingFocus(bool recording)
        {
            if (_recordingFocus == recording) return;
            if (recording && IsReviewing) ExitReview();
            _recordingFocus = recording;
            var dock = FindAnyObjectByType<DirectorDockPanel>(FindObjectsInactive.Include);
            var drawer = GetCard(DrawerId);
            var timelineCard = GetCard(TimelineId);
            var monitorCard = GetCard(MonitorId);
            var inspector = GetCard(InspectorId);
            if (recording)
            {
                _hadDrawerBeforeRecord = drawer != null && drawer.IsOpen;
                _hadTimelineBeforeRecord = timelineCard != null && timelineCard.IsOpen;
                _hadMonitorBeforeRecord = monitorCard != null && monitorCard.IsOpen;
                _hadDockBeforeRecord = dock != null && dock.IsOpen;
                _hadInspectorBeforeRecord = inspector != null && inspector.IsOpen;
                if (_hadInspectorBeforeRecord) inspector.SetOpen(false);
                if (_hadDrawerBeforeRecord) drawer.SetOpen(false);
                if (_hadTimelineBeforeRecord) timelineCard.SetOpen(false);
                if (_hadDockBeforeRecord) dock.Close();
                ShowCard(MonitorId);
                LastNote = "录制中：已收起非必要面板";
            }
            else
            {
                if (monitorCard != null && !_hadMonitorBeforeRecord) monitorCard.SetOpen(false);
                if (_hadDrawerBeforeRecord && drawer != null) drawer.SetOpen(true);
                if (_hadInspectorBeforeRecord && inspector != null) inspector.SetOpen(true);
                if (_hadTimelineBeforeRecord && timelineCard != null) timelineCard.SetOpen(true);
                if (_hadDockBeforeRecord && dock != null && !dock.IsOpen) dock.Toggle();
                LastNote = "录制结束：已恢复工作区";
            }
            AnyOpen = IsOpen(MonitorId) || IsOpen(TimelineId) || IsOpen(DrawerId) || IsOpen(InspectorId);
            _registry?.Layout();
            Changed?.Invoke();
        }

        private static Vector3 AvoidSceneOcclusion(Vector3 eye, Vector3 flatForward, Vector3 cardPos,
            ref Vector3 direction, float y, float distance)
        {
            if (!IsSceneTargetOccluded(eye, cardPos, out float worstDot)) return cardPos;
            float baseYaw = Vector3.SignedAngle(flatForward, direction, Vector3.up);
            float[] deltas = { 14f, -14f, 24f, -24f, 34f, -34f, 44f - baseYaw, -44f - baseYaw };
            float bestYaw = Mathf.Clamp(baseYaw, -44f, 44f);
            float bestDot = worstDot;
            foreach (float delta in deltas)
            {
                float candidateYaw = Mathf.Clamp(baseYaw + delta, -44f, 44f);
                Vector3 candDir = Quaternion.AngleAxis(candidateYaw, Vector3.up) * flatForward;
                Vector3 candPos = eye + candDir * distance + Vector3.up * y;
                if (!IsSceneTargetOccluded(eye, candPos, out float candDot))
                {
                    direction = candDir;
                    return candPos;
                }
                if (candDot < bestDot) { bestDot = candDot; bestYaw = candidateYaw; }
            }
            direction = Quaternion.AngleAxis(bestYaw, Vector3.up) * flatForward;
            return eye + direction * distance + Vector3.up * Mathf.Max(y, 0.18f);
        }

        private static bool IsSceneTargetOccluded(Vector3 eye, Vector3 cardPos, out float maxDot)
        {
            maxDot = -1f;
            bool occluded = false;
            Vector3 toCard = (cardPos - eye).normalized;
            var table = FindAnyObjectByType<TabletopDirector>();
            bool mini = table != null && table.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            if (mini)
            {
                Vector3 cone = table.TabletopAnchor.position + Vector3.up * 0.08f - eye;
                if (cone.sqrMagnitude > 0.01f)
                {
                    float d = Vector3.Dot(cone.normalized, toCard);
                    maxDot = Mathf.Max(maxDot, d);
                    if (d > 0.90f && Mathf.Abs(table.TabletopAnchor.position.y + 0.08f - cardPos.y) < 0.36f)
                        occluded = true;
                }
            }
            foreach (var actor in ActorSelection.All)
            {
                if (actor == null || !actor.gameObject.activeInHierarchy) continue;
                Vector3 center = mini ? table.WorldToTabletop(actor.transform.position) + Vector3.up * 0.06f
                    : actor.transform.position + Vector3.up * 1.15f;
                Vector3 toActor = center - eye;
                if (toActor.sqrMagnitude < 0.01f) continue;
                float dot = Vector3.Dot(toActor.normalized, toCard);
                if (dot > maxDot) maxDot = dot;
                if (dot > 0.85f && Mathf.Abs(center.y - cardPos.y) < (mini ? 0.32f : 0.65f)) occluded = true;
            }
            return occluded;
        }
    }
}
