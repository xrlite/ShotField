using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// ActorStageGrab 的第二半：拖动、落点校验、排演（A→B）与驱动让位。
    /// 拆 partial 只是为了让单文件保持在 200 行以内，逻辑上仍属同一个组件。
    /// </summary>
    public sealed partial class ActorStageGrab
    {
        // ---------- B · 拖动与落点预览 ----------

        private float _dragHandleY;
        private UnityEngine.AI.NavMeshPath _plannedDrag;

        /// <summary>开始拖动当前选中演员。返回 false 表示没有可拖对象（无选中 / 无代理 / 正在排演）。</summary>
        public bool BeginDrag()
        {
            if (_rehearsing || _proxy == null) return false;
            _dragging = true;
            _dragHandleY = _handle != null ? _handle.position.y : ProxyHeadY() + handleRiseAboveHead;
            _lastLegal = true;
            ApplyColor(legalColor);
            return true;
        }

        /// <summary>
        /// 拖动到某个沙盘世界点：柄保持高度不变，落点垂直投影到台面。
        /// 返回 true 表示该落点合法（NavMesh 可达且不出界）。
        /// </summary>
        public bool UpdateDrag(Vector3 tabletopWorldPoint)
        {
            if (!_dragging || _proxy == null) return false;

            // 柄只取水平位移，高度锁死
            float footY = ProxyFootY();
            _handle.position = new Vector3(tabletopWorldPoint.x, _dragHandleY, tabletopWorldPoint.z);
            _spot.position = new Vector3(tabletopWorldPoint.x, footY + 0.010f, tabletopWorldPoint.z);
            if (_line != null)
            {
                _line.SetPosition(0, _handle.position);
                _line.SetPosition(1, new Vector3(_spot.position.x, _spot.position.y + 0.002f, _spot.position.z));
            }

            _lastLegal = TestDrop(tabletopWorldPoint);
            ApplyColor(_lastLegal ? legalColor : blockColor);
            return _lastLegal;
        }

        /// <summary>
        /// 落点和演员之间必须有完整的导航路径。
        /// </summary>
        public bool TestDrop(Vector3 tabletopWorldPoint)
        {
            if (_selected == null || tabletop == null) return false;

            if (_plannedDrag == null) _plannedDrag = new UnityEngine.AI.NavMeshPath();
            return tabletop.TryPlanTabletopWalk(_selected, tabletopWorldPoint, _plannedDrag);
        }

        /// <summary>确认落点：合法则排演到该点并返回 true；非法则复位视觉并返回 false。</summary>
        public bool ConfirmDrag()
        {
            if (!_dragging) return false;
            var target = _spot != null ? _spot.position : Vector3.zero;
            _dragging = false;
            if (!_lastLegal)
            {
                ApplyColor(idleColor);
                SyncVisuals();       // 演员本身从未移动 → 位置差恒为 0
                return false;
            }
            bool ok = BeginRehearsal(target);
            if (!ok) { ApplyColor(idleColor); SyncVisuals(); }
            return ok;
        }

        public void CancelDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            ApplyColor(idleColor);
            SyncVisuals();
        }

        // ---------- C · 排演（A → B） ----------

        /// <summary>
        /// 让当前选中演员走到沙盘点 targetTabletopWorld。
        /// 期间关掉 NpcCrowdDirector 与 ActorNpcRoamController 的写入，结束后原样恢复。
        /// </summary>
        public bool BeginRehearsal(Vector3 targetTabletopWorld)
        {
            if (_rehearsing || _selected == null || tabletop == null) return false;
            if (!TestDrop(targetTabletopWorld))
            {
                LastRehearsalError = "目标不可达";
                return false;
            }
            var points = _plannedDrag.corners;
            var world = points[points.Length - 1];
            if (!tabletop.TryStartPlannedWalk(_selected, _plannedDrag, false))
            {
                LastRehearsalError = "演员暂时无法行走";
                return false;
            }

            _crowd = FindAnyObjectByType<NpcCrowdDirector>();
            _roam = _selected.GetComponent<ActorNpcRoamController>();
            _crowdWasOn = _crowd != null && _crowd.enabledScenario;
            _roamWasOn = _roam != null && _roam.freeRoamEnabled;
            if (_crowd != null) _crowd.SetScenarioEnabled(false);
            if (_roam != null) _roam.freeRoamEnabled = false;

            RehearsalSamples.Clear();
            _sampleTimer = 0f;

            // 验收要求终点误差 ≤2 cm；agent 默认 stoppingDistance=0.15 会提前刹住，故排演期压到 0.01。
            _savedStopping = _selected.stoppingDistance;
            _selected.stoppingDistance = 0.01f;
            if (_selected.agent != null) _selected.agent.stoppingDistance = 0.01f;

            _rehearsing = true;
            _rehearseActor = _selected;
            _rehearseTarget = world;
            if (_handleRoot != null) _handleRoot.SetActive(false);
            return true;
        }

        private void FinishRehearsal()
        {
            _rehearsing = false;
            _rehearseActor = null;
            RestoreDrivers();
            if (_handleRoot != null && _selected != null && _proxy != null)
            {
                _handleRoot.SetActive(true);
                ApplyColor(idleColor);
                SyncVisuals();
            }
        }

        private void RestoreDrivers()
        {
            if (_selected != null)
            {
                _selected.stoppingDistance = _savedStopping;
                if (_selected.agent != null) _selected.agent.stoppingDistance = _savedStopping;
            }
            if (_crowd != null && _crowdWasOn) _crowd.SetScenarioEnabled(true);
            if (_roam != null) _roam.freeRoamEnabled = _roamWasOn;
        }

        // ---------- 供验收查询 ----------

        /// <summary>选中演员当前 1:1 世界坐标（排演采样用）。</summary>
        public Vector3 SelectedWorldPos()
        {
            var a = _rehearseActor != null ? _rehearseActor : _selected;
            return a != null ? a.transform.position : Vector3.zero;
        }

        public Vector3 RehearsalTarget => _rehearseTarget;

        /// <summary>最近一次排演失败原因；成功时为空串。</summary>
        public string LastRehearsalError { get; private set; } = "";
        public float DistanceToTarget()
            => _rehearseActor != null ? Vector3.Distance(_rehearseActor.transform.position, _rehearseTarget) : -1f;
        }
}
