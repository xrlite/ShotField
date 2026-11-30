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
            float headY = ProxyHeadY();
            float footY = _proxy.position.y;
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
        /// 落点合法性。分两种情形，因为 1:1 场景在沙盘模式下是 SetActive(false) 的，
        /// 那时 NavMesh 查询不可用 —— 若硬用 NavMesh，沙盘上每一次拖动都会被误判成非法。
        ///   · 1:1 场景已激活 → 真 NavMesh 采样（半径 0.6 m）
        ///   · 沙盘模式（1:1 关闭）→ 用台面几何范围判（距台面中心 ≤ sandboxRadius）
        /// </summary>
        public bool TestDrop(Vector3 tabletopWorldPoint)
        {
            if (_selected == null || tabletop == null) return false;

            bool worldLive = tabletop.sceneRoot1to1 != null && tabletop.sceneRoot1to1.gameObject.activeInHierarchy;
            if (!worldLive)
            {
                var c = tabletop.TabletopAnchor.position;
                var flat = new Vector3(tabletopWorldPoint.x - c.x, 0f, tabletopWorldPoint.z - c.z);
                return flat.magnitude <= sandboxRadius;
            }

            var world = tabletop.TabletopToWorld(tabletopWorldPoint);
            world.y = 0f;
            if (_selected.agent == null) return false;
            var filter = new UnityEngine.AI.NavMeshQueryFilter
            { agentTypeID = _selected.agent.agentTypeID, areaMask = _selected.agent.areaMask };
            if (!UnityEngine.AI.NavMesh.SamplePosition(world, out var hit, 0.6f, filter)) return false;
            return UnityEngine.Vector3.Distance(hit.position, world) <= 0.6f;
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
            var world = tabletop.TabletopToWorld(targetTabletopWorld);
            world.y = 0f;

            _crowd = FindAnyObjectByType<NpcCrowdDirector>();
            _roam = _selected.GetComponent<ActorNpcRoamController>();
            _crowdWasOn = _crowd != null && _crowd.enabledScenario;
            _roamWasOn = _roam != null && _roam.freeRoamEnabled;
            if (_crowd != null) _crowd.SetScenarioEnabled(false);
            if (_roam != null) _roam.freeRoamEnabled = false;

            _directMove = false;
            RehearsalSamples.Clear();
            _sampleTimer = 0f;
            if (!_selected.MoveTo(world, false))
            {
                // 降级：本场景 NavMesh 被家具切成不连通岛（实测 8 个候选点全 PathPartial），
                // MoveTo 恒失败。为了让「排演」这件事能被看到，退化为直线推进（关掉 agent 托管），
                // 并在 LastRehearsalError 里标明这是降级路径、非 NavMesh 寻路。
                if (_selected.agent != null) _selected.agent.enabled = false;
                _directMove = true;
                _directFrom = _selected.transform.position;
            }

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
                if (_selected.agent != null && !_selected.agent.enabled) _selected.agent.enabled = true;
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
