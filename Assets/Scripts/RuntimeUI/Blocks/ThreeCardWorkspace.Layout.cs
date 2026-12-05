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

        internal bool IsRecordingFocus => _recordingFocus;

        /// <summary>一键恢复推荐空间布局（尺寸、距离与排列）。</summary>
        public void ResetLayout()
        {
            var monitorCard = GetCard(MonitorId);
            if (monitorCard != null)
            {
                monitorCard.SetSize(new Vector2(620f, 420f));
                monitorCard.RestoreDefaultDistance(0.90f);
            }
            var timelineCard = GetCard(TimelineId);
            if (timelineCard != null)
            {
                timelineCard.SetSize(new Vector2(780f, 560f));
                timelineCard.RestoreDefaultDistance(1.05f);
            }
            var drawerCard = GetCard(DrawerId);
            if (drawerCard != null)
            {
                drawerCard.SetSize(new Vector2(620f, 420f));
                drawerCard.RestoreDefaultDistance(0.90f);
            }
            _registry?.Layout();
            LastNote = "已恢复推荐空间布局";
            Changed?.Invoke();
        }

        /// <summary>录制态自动收起无关窗口，保留导演监视器与轻量控制。</summary>
        public void SetRecordingFocus(bool recording)
        {
            if (_recordingFocus == recording) return;
            _recordingFocus = recording;
            var dock = FindAnyObjectByType<DirectorDockPanel>(FindObjectsInactive.Include);
            var drawer = GetCard(DrawerId);
            var timelineCard = GetCard(TimelineId);
            var monitorCard = GetCard(MonitorId);
            if (recording)
            {
                _hadDrawerBeforeRecord = drawer != null && drawer.IsOpen;
                _hadTimelineBeforeRecord = timelineCard != null && timelineCard.IsOpen;
                _hadMonitorBeforeRecord = monitorCard != null && monitorCard.IsOpen;
                _hadDockBeforeRecord = dock != null && dock.IsOpen;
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
                if (_hadTimelineBeforeRecord && timelineCard != null) timelineCard.SetOpen(true);
                if (_hadDockBeforeRecord && dock != null && !dock.IsOpen) dock.Toggle();
                LastNote = "录制结束：已恢复工作区";
            }
            AnyOpen = IsOpen(MonitorId) || IsOpen(TimelineId) || IsOpen(DrawerId);
            _registry?.Layout();
            Changed?.Invoke();
        }
    }
}
