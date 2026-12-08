using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
#if XR_HAND
using UnityEngine.XR.Hands;
#endif

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// World Orb 双手与裸手掌心吸附桥：
    /// 接近吸附（脉动 + 触感 + 悬浮标签）→ 显式抓取/捏合保持 → 移动到桌面区松手才展开，
    /// 彻底修复在桌面高度误触发自动展开的缺陷。
    /// </summary>
    [DefaultExecutionOrder(205)]
    public sealed partial class WorldOrbHandBridge : MonoBehaviour
    {
        public static WorldOrbHandBridge Instance { get; private set; }

        public Transform HandOverride;
        public float SnapRadius = 0.30f;
        public float TableY = 0.89f;
        public float DropTolerance = 0.16f;
        public float TabletopZoneRadius = 0.68f;

        public string State { get; private set; } = "idle";
        public string OrbId { get; private set; } = "";
        public string ActiveHandSide { get; private set; } = "";
        public float HandDistance { get; private set; } = 99f;
        public int SnapCount { get; private set; }

        private SceneOrb _snapped;
        private Vector3 _homeLocal, _homeScale, _homeWorld;
        private float _pulse;
        private bool _holding, _manualHold, _xrPinching;
        private Transform _leftCtrl, _rightCtrl, _rigOrigin;
        private HapticImpulsePlayer _leftHaptics, _rightHaptics;
        private TabletopDirector _tabletop;
        private float _nextRefScan;
#if XR_HAND
        private static readonly List<XRHandSubsystem> HandSubsystems = new List<XRHandSubsystem>();
        private XRHandSubsystem _xrHands;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            if (Instance != null) return;
            Instance = new GameObject("[WorldOrbBridge]").AddComponent<WorldOrbHandBridge>();
        }

        private void Awake() { if (Instance == null) Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void LateUpdate()
        {
            ResolveTabletopAndTableY();
            if (_tabletop != null && _tabletop.currentMode != TabletopDirector.ScaleMode.TabletopMini)
            {
                if (_snapped != null) Release();
                return;
            }
            if (_snapped == null) { TrySnapNearest(); return; }

            if (!ResolveActiveHand(out var handPos, out var grabActive)) { Release(); return; }
            _pulse += Time.deltaTime * 6f;
            float s = 1f + 0.06f * Mathf.Sin(_pulse);
            _snapped.transform.localScale = _homeScale * s;
            _snapped.transform.position = handPos;
            HandDistance = 0f;

            if (grabActive && !_holding) { _holding = true; State = "holding"; }
            else if (_holding && !grabActive) ReleaseToTable();
            else if (!_holding && Vector3.Distance(handPos, _homeWorld) > SnapRadius * 1.85f) Release();
        }

        private void TrySnapNearest()
        {
            var orbs = FindObjectsByType<SceneOrb>(FindObjectsInactive.Exclude);
            if (orbs.Length == 0) { HandDistance = 99f; return; }
            SceneOrb best = null;
            string bestSide = "";
            float bestDist = SnapRadius;
            foreach (var orb in orbs)
            {
                if (orb == null) continue;
                CheckHand(orb.transform.position, ref bestDist, ref best, ref bestSide, orb);
            }
            HandDistance = bestDist;
            if (best != null) Snap(best, bestSide);
        }

        private void Snap(SceneOrb orb, string side)
        {
            _snapped = orb;
            _homeLocal = orb.transform.localPosition;
            _homeScale = orb.transform.localScale;
            _homeWorld = orb.transform.position;
            OrbId = orb.orbId;
            ActiveHandSide = side;
            _holding = _manualHold || orb.IsSelected;
            State = _holding ? "holding" : "snapped";
            SnapCount++;
            orb.SetLabelVisible(true);
            SendHaptic(side, 0.35f, 0.06f);
            Debug.Log("[WorldOrb] Snap " + orb.orbId + " hand=" + side);
        }

        public void BeginHold()
        {
            _manualHold = true;
            if (_snapped != null) { _holding = true; State = "holding"; }
        }

        public bool ReleaseToTable()
        {
            _manualHold = false;
            if (_snapped == null) return false;
            if (IsOverTabletopZone(_snapped.transform.position)) { Expand(); return true; }
            Release();
            return false;
        }

        internal bool IsHandling(SceneOrb orb) => orb != null && _snapped == orb;

        internal bool TryNotifyGrabbed(SceneOrb orb, Transform interactor)
        {
            if (orb == null) return false;
            if (_snapped != orb)
            {
                string side = interactor != null && interactor.name.IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0
                    ? "left" : "right";
                Snap(orb, HandOverride != null ? "override" : side);
            }
            _holding = true;
            State = "holding";
            return true;
        }

        internal void NotifyGrabReleased(SceneOrb orb)
        {
            if (_snapped == orb && _holding) ReleaseToTable();
        }

        private void Expand()
        {
            var orb = _snapped;
            string side = ActiveHandSide;
            _snapped = null;
            _holding = false;
            _manualHold = false;
            if (orb == null) return;
            orb.transform.localScale = _homeScale;
            orb.transform.localPosition = _homeLocal;
            orb.SetLabelVisible(false);
            State = "expanded";
            SendHaptic(side, 0.55f, 0.08f);
            if (orb.director != null) orb.director.Activate(orb);
            Debug.Log("[WorldOrb] Expand " + orb.orbId + " -> tabletop");
        }

        public void Release()
        {
            _holding = false;
            _manualHold = false;
            _xrPinching = false;
            if (_snapped != null)
            {
                _snapped.transform.localScale = _homeScale;
                _snapped.transform.localPosition = _homeLocal;
                _snapped.SetLabelVisible(false);
                _snapped = null;
            }
            ActiveHandSide = "";
            State = "idle";
        }

        private bool IsOverTabletopZone(Vector3 pos)
        {
            if (pos.y > TableY + DropTolerance) return false;
            if (_tabletop == null || _tabletop.tabletopAnchor == null) return true;
            var a = _tabletop.tabletopAnchor.position;
            float dx = pos.x - a.x, dz = pos.z - a.z;
            return dx * dx + dz * dz <= TabletopZoneRadius * TabletopZoneRadius;
        }

        private void ResolveTabletopAndTableY()
        {
            if (_tabletop == null) _tabletop = FindAnyObjectByType<TabletopDirector>();
            TableY = _tabletop != null && _tabletop.tabletopAnchor != null
                ? _tabletop.tabletopAnchor.position.y : 0.89f;
        }
    }
}
