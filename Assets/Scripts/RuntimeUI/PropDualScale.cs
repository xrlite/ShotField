using ShotField.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 已放置道具的沙盘镜像。权威位姿只在 1:1 实例上；沙盘代理由 TabletopProxyFollower 逐帧镜像，
    /// 自身不保存状态。抓住代理松手时，经 PropPlacement 换算并写回权威，不形成第二条驱动链。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PropDualScale : MonoBehaviour
    {
        public Transform Proxy { get; private set; }
        private TabletopDirector _director;
        private bool _mirrored = true;

        /// <summary>登记并立即建好沙盘镜像。恢复项目时 1:1 实体可能处于隐藏状态，Start 不会执行，所以这里直接建。</summary>
        public static PropDualScale Ensure(GameObject prop)
        {
            if (prop == null) return null;
            var mirror = prop.GetComponent<PropDualScale>() ?? prop.AddComponent<PropDualScale>();
            if (mirror.Proxy == null) mirror.BuildProxy();
            return mirror;
        }

        private void Start()
        {
            if (Proxy == null) BuildProxy();
        }

        private void LateUpdate()
        {
            if (_mirrored) RefreshMirror();
        }

        /// <summary>暂停镜像（抓取期间代理由手驱动），松手后恢复。</summary>
        public void SetMirrored(bool mirrored)
        {
            _mirrored = mirrored;
        }

        /// <summary>把 1:1 权威位姿换算到沙盘。道具需要完整高度（会放到桌上），所以不走只跟平面的演员同步。</summary>
        public void RefreshMirror()
        {
            if (_director == null || Proxy == null) return;
            Vector3 point = _director.WorldToTabletop(transform.position);
            float scale = Vector3.Distance(point, _director.WorldToTabletop(transform.position + Vector3.right));
            Vector3 parentScale = Proxy.parent.lossyScale;
            Vector3 worldScale = transform.lossyScale * scale;
            Proxy.localScale = new Vector3(worldScale.x / parentScale.x, worldScale.y / parentScale.y, worldScale.z / parentScale.z);
            Proxy.SetPositionAndRotation(point, _director.WorldToTabletopRot(transform.rotation));
        }

        private void BuildProxy()
        {
            _director = FindAnyObjectByType<TabletopDirector>();
            if (_director == null || _director.tabletopProxyRoot == null) return;
            var proxy = Instantiate(gameObject, _director.tabletopProxyRoot);
            // 不叫 TabletopProxy_*：那个前缀会被群众演员借用逻辑当成演员代理。
            proxy.name = "PropMirror_" + name;
            proxy.SetActive(true);
            StripForMirror(proxy);
            // 代理根节点自带 0.05 缩放（与演员代理同一根），这里只沿用 1:1 的本地比例。
            proxy.transform.localScale = transform.lossyScale;
            proxy.transform.SetPositionAndRotation(_director.WorldToTabletop(transform.position),
                _director.WorldToTabletopRot(transform.rotation));
            var box = proxy.AddComponent<BoxCollider>();
            var bounds = Encapsulate(proxy);
            if (bounds.size != Vector3.zero)
            {
                box.center = proxy.transform.InverseTransformPoint(bounds.center);
                var size = bounds.size;
                var world = new Vector3(Mathf.Max(size.x * 1.2f, 0.025f), Mathf.Max(size.y, 0.012f),
                    Mathf.Max(size.z * 1.2f, 0.025f));
                var lossy = proxy.transform.lossyScale;
                box.size = new Vector3(world.x / lossy.x, world.y / lossy.y, world.z / lossy.z);
            }
            var body = proxy.GetComponent<Rigidbody>() ?? proxy.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.None;
            if (proxy.GetComponent<XRGrabInteractable>() == null) proxy.AddComponent<XRGrabInteractable>();
            var grab = proxy.GetComponent<TabletopPropGrab>() ?? proxy.AddComponent<TabletopPropGrab>();
            grab.Bind(this, _director);
            Proxy = proxy.transform;
            RefreshMirror();
        }

        /// <summary>清掉克隆体上的全部脚本与碰撞体。组件间有依赖时单遍删不干净，所以按轮次反复清。</summary>
        private static void StripForMirror(GameObject mirror)
        {
            foreach (var authorityGrab in mirror.GetComponentsInChildren<ScenePropGrab>(true))
                DestroyImmediate(authorityGrab);

            for (int pass = 0; pass < 6; pass++)
            {
                int removed = 0;
                foreach (var behaviour in mirror.GetComponentsInChildren<Behaviour>(true))
                {
                    if (behaviour != null) { DestroyImmediate(behaviour); removed++; }
                }
                foreach (var collider in mirror.GetComponentsInChildren<Collider>(true))
                {
                    if (collider != null) { DestroyImmediate(collider); removed++; }
                }
                if (removed == 0) return;
            }
        }

        private static Bounds Encapsulate(GameObject mirror)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (var renderer in mirror.GetComponentsInChildren<Renderer>(true))
            {
                if (first) { bounds = renderer.bounds; first = false; }
                else bounds.Encapsulate(renderer.bounds);
            }
            return bounds;
        }

        // 代理显隐交给沙盘根节点统一管理：1:1 实体在沙盘态会被隐藏，不能连带隐藏代理。
        private void OnDestroy() { if (Proxy != null) Destroy(Proxy.gameObject); }
    }

    /// <summary>沙盘道具代理的抓取：抓住时暂停镜像，松手时把沙盘位姿换算后写回 1:1 权威。</summary>
    public sealed class TabletopPropGrab : MonoBehaviour
    {
        public Transform Authority { get; private set; }
        private PropDualScale _owner;
        private XRGrabInteractable _grab;
        private TabletopDirector _director;
        private SemanticMarker _marker;
        private Renderer[] _renders;
        private Collider[] _hitShapes;
        private bool? _visible;

        public void Bind(PropDualScale owner, TabletopDirector director)
        {
            _owner = owner;
            Authority = owner.transform;
            _director = director;
            _marker = owner.GetComponent<SemanticMarker>();
            _renders = GetComponentsInChildren<Renderer>(true);
            _hitShapes = GetComponentsInChildren<Collider>(true);
        }

        private void LateUpdate()
        {
            if (_director == null || _marker == null || _grab == null) return;
            bool active = _director.IsAuthorityFor(_marker);
            if (_visible != active)
            {
                foreach (var renderer in _renders) renderer.forceRenderingOff = !active;
                foreach (var collider in _hitShapes) collider.enabled = active;
                _grab.enabled = active;
                _visible = active;
            }
            if (active && !_grab.isSelected) _owner.RefreshMirror();
        }

        private void OnEnable()
        {
            if (_grab == null) _grab = GetComponent<XRGrabInteractable>();
            if (_grab == null) return;
            _grab.selectEntered.AddListener(OnGrabbed);
            _grab.selectExited.AddListener(OnReleased);
        }

        private void OnDisable()
        {
            if (_grab == null) return;
            _grab.selectEntered.RemoveListener(OnGrabbed);
            _grab.selectExited.RemoveListener(OnReleased);
        }

        private void OnGrabbed(SelectEnterEventArgs args) { if (_owner != null) _owner.SetMirrored(false); }

        private void OnReleased(SelectExitEventArgs args)
        {
            if (_owner == null) return;
            _owner.SetMirrored(true);
            if (args.isCanceled) { _owner.RefreshMirror(); return; }
            if (PropPlacement.MoveFromTabletop(transform, transform.position, transform.rotation))
                ActorContextBubble.FocusProp(Authority.gameObject);
        }
    }
}
