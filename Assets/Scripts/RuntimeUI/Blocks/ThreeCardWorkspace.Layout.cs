using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class ThreeCardWorkspace
    {
        private bool _hadDrawerBeforeRecord;
        private bool _hadDockBeforeRecord;

        /// <summary>一键恢复推荐空间布局（尺寸、距离与排列）。</summary>
        public void ResetLayout()
        {
            var monitorCard = GetCard(MonitorId);
            if (monitorCard != null)
            {
                monitorCard.SetSize(new Vector2(620f, 420f));
                monitorCard.SetDistance(0.90f);
            }
            var timelineCard = GetCard(TimelineId);
            if (timelineCard != null)
            {
                timelineCard.SetSize(new Vector2(780f, 560f));
                timelineCard.SetDistance(1.05f);
            }
            var drawerCard = GetCard(DrawerId);
            if (drawerCard != null)
            {
                drawerCard.SetSize(new Vector2(620f, 420f));
                drawerCard.SetDistance(0.90f);
            }
            _registry?.Layout();
            LastNote = "已恢复推荐空间布局";
            Changed?.Invoke();
        }

        /// <summary>录制态自动收起无关窗口，保留导演监视器与轻量控制。</summary>
        public void SetRecordingFocus(bool recording)
        {
            var dock = FindAnyObjectByType<DirectorDockPanel>(FindObjectsInactive.Include);
            var drawer = GetCard(DrawerId);
            if (recording)
            {
                _hadDrawerBeforeRecord = drawer != null && drawer.IsOpen;
                _hadDockBeforeRecord = dock != null && dock.gameObject.activeInHierarchy;
                if (drawer != null && drawer.IsOpen) drawer.SetOpen(false);
                if (dock != null && _hadDockBeforeRecord) dock.Close();
                ShowCard(MonitorId);
                LastNote = "录制中：已收起非必要面板";
            }
            else
            {
                if (_hadDrawerBeforeRecord && drawer != null) drawer.SetOpen(true);
                if (_hadDockBeforeRecord && dock != null) dock.OpenTab(2);
                LastNote = "录制结束：已恢复工作区";
            }
            Changed?.Invoke();
        }
    }
}
