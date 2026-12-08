using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 地面走位目标：把当前选中的演员指到点击/射线落点。
    /// 选中状态统一来自 ActorSelection；inspector 绑定仅作回退。
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public sealed class ActorWalkTarget : MonoBehaviour
    {
        [SerializeField] private ActorNavigator actor;

        private XRSimpleInteractable floorInteractable;
        private TabletopDirector _tabletop;
        private bool _miniature;
        private NavMeshPath _previewPath;
        private Transform _dropMarker;
        private Material _dropMaterial;
        private XRRayInteractor[] _rays = System.Array.Empty<XRRayInteractor>();
        private float _nextRayLookup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BindTableSurface()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            var table = FindAnyObjectByType<TabletopDirector>();
            var top = GameObject.Find("Table_Inset");
            if (table == null || top == null) return;
            if (top.GetComponent<Collider>() == null && top.TryGetComponent<MeshFilter>(out var mesh))
            {
                var surface = top.AddComponent<MeshCollider>();
                surface.sharedMesh = mesh.sharedMesh;
            }
            if (top.GetComponent<Collider>() == null) return;
            var target = top.GetComponent<ActorWalkTarget>();
            if (target == null) target = top.AddComponent<ActorWalkTarget>();
            target._tabletop = table;
            target._miniature = true;
        }

        /// <summary>登记到 ActorSelection 并选为当前演员；保留旧调用签名。</summary>
        public void Bind(ActorNavigator navigator)
        {
            actor = navigator;
            if (navigator == null) return;
            ActorSelection.Register(navigator);
            ActorSelection.Select(navigator);
        }

        private void Awake()
        {
            _previewPath = new NavMeshPath();
            floorInteractable = GetComponent<XRSimpleInteractable>();
            // 只把在场的回退目标登记进选择表；不在这里改选中，否则会抢走默认选中并挡住其余演员的懒加载
            if (actor != null && actor.gameObject.activeInHierarchy) ActorSelection.Register(actor);
        }

        private void OnEnable()
        {
            if (floorInteractable != null) floorInteractable.selectEntered.AddListener(OnFloorSelected);
        }

        private void OnDisable()
        {
            if (floorInteractable != null) floorInteractable.selectEntered.RemoveListener(OnFloorSelected);
            HideDropMarker();
        }

        private void OnDestroy()
        {
            if (_dropMarker != null) Destroy(_dropMarker.gameObject);
            if (_dropMaterial != null) Destroy(_dropMaterial);
        }

        private void Update()
        {
            if (_tabletop == null) _tabletop = FindAnyObjectByType<TabletopDirector>();
            if (!CanUseSurface()) { HideDropMarker(); return; }
            if (Time.unscaledTime >= _nextRayLookup && !Application.isEditor)
            {
                _rays = FindObjectsByType<XRRayInteractor>();
                _nextRayLookup = Time.unscaledTime + 2f;
            }
            foreach (var ray in _rays)
            {
                if (ray != null && ray.isActiveAndEnabled && ray.TryGetCurrent3DRaycastHit(out var aim))
                {
                    ShowDropMarker(aim, PlanHit(aim, out _));
                    return;
                }
            }
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (!Application.isEditor || mouse == null) { HideDropMarker(); return; }
            // 点到 UI 时不误触地面走位
            if (EventSystem.current && EventSystem.current.IsPointerOverGameObject()) { HideDropMarker(); return; }
            if (_miniature && mouse.scroll.ReadValue().y != 0f)
                _tabletop.ZoomTabletop(mouse.scroll.ReadValue().y > 0f ? 1.12f : 1f / 1.12f);

            var camera = Camera.main;
            if (camera == null) return;
            var run = keyboard != null && keyboard.leftShiftKey.isPressed;
            if (Physics.Raycast(camera.ScreenPointToRay(mouse.position.ReadValue()), out var hit,
                    20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                ShowDropMarker(hit, PlanHit(hit, out _));
                if (mouse.leftButton.wasPressedThisFrame) TryWalk(hit, run);
            }
            else HideDropMarker();
        }

        private void OnFloorSelected(SelectEnterEventArgs args)
        {
            if (!CanUseSurface()) return;
            if (args.interactorObject is XRRayInteractor ray && ray.TryGetCurrent3DRaycastHit(out var hit))
                TryWalk(hit, false);
        }

        private void TryWalk(RaycastHit hit, bool run)
        {
            if (!hit.collider) return;
            var proxy = hit.collider.GetComponentInParent<TabletopProxyFollower>();
            var picked = proxy != null ? proxy.actor?.GetComponent<ActorNavigator>() :
                hit.collider.GetComponentInParent<ActorNavigator>();
            if (picked != null)
            {
                ActorSelection.Register(picked);
                ActorSelection.Select(picked);
                return;
            }
            if (!IsGroundHit(hit)) return;
            TryWalkPoint(ActorSelection.Current != null ? ActorSelection.Current : actor, hit.point, run);
        }

        public bool TryWalkPoint(ActorNavigator target, Vector3 point, bool run)
        {
            if (!TryPlanPoint(target, point, _previewPath) ||
                !_tabletop.TryStartPlannedWalk(target, _previewPath, run))
            {
                // BUG-01：以前绿落点出现但走位被静默拒绝；现在同一条通知通道明确反馈。
                FindAnyObjectByType<SpatialWorkbench>()?.Notify("落点不可达或演员不在导航网格，未移动");
                return false;
            }
            var roam = FindAnyObjectByType<ActorNpcRoamController>();
            if (roam != null) roam.freeRoamEnabled = false;
            var crowd = FindAnyObjectByType<NpcCrowdDirector>();
            if (crowd != null && crowd.enabledScenario) crowd.SetScenarioEnabled(false);
            return true;
        }

        private bool CanUseSurface() => _tabletop != null && !WelcomeHubOverlay.IsOpen &&
            _miniature == (_tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini);

        private bool PlanHit(RaycastHit hit, out ActorNavigator target)
        {
            target = ActorSelection.Current != null ? ActorSelection.Current : actor;
            return IsGroundHit(hit) && TryPlanPoint(target, hit.point, _previewPath);
        }

        private bool IsGroundHit(RaycastHit hit) =>
            hit.collider != null && hit.collider.gameObject == gameObject && hit.normal.y > 0.8f;

        public bool TryPlanPoint(ActorNavigator target, Vector3 point, NavMeshPath path) =>
            target != null && _tabletop != null && path != null && (_miniature ? _tabletop.TryPlanTabletopWalk(target, point, path) :
                target.TryPlanWalk(point, path));

        private void ShowDropMarker(RaycastHit hit, bool legal)
        {
            if (_dropMarker == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "ActorDestinationPreview";
                go.layer = 2;
                go.GetComponent<Collider>().enabled = false;
                _dropMarker = go.transform;
                _dropMarker.SetParent(transform, true);
                float diameter = _miniature ? 0.034f : 0.24f;
                var size = new Vector3(diameter, 0.002f, diameter);
                var scale = transform.lossyScale;
                _dropMarker.localScale = new Vector3(size.x / scale.x, size.y / scale.y, size.z / scale.z);
                _dropMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
                go.GetComponent<Renderer>().sharedMaterial = _dropMaterial;
            }
            _dropMarker.SetPositionAndRotation(hit.point + hit.normal * 0.005f,
                Quaternion.FromToRotation(Vector3.up, hit.normal));
            _dropMaterial.color = legal ? new Color32(78, 236, 125, 255) : new Color32(247, 76, 63, 255);
            _dropMarker.gameObject.SetActive(true);
        }

        private void HideDropMarker() { if (_dropMarker != null) _dropMarker.gameObject.SetActive(false); }
    }
}
