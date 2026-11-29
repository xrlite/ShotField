using System.Collections.Generic;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 沙盘代理借还器：把 TabletopProxy_* 借过来给编队摆位，用完原样还回去。
    /// 只关心「借 / 还」，不知道 spec、不知道队形——编队语义留在 NpcCrowdDirector。
    /// 不继承 MonoBehaviour：它是 director 的零件，没有自己的生命周期。
    /// </summary>
    internal sealed class NpcProxyTakeover
    {
        /// <summary>一具沙盘代理的接管记录，用于原样交还给 TabletopProxyFollower。</summary>
        private sealed class Binding
        {
            public Transform proxy;
            public TabletopProxyFollower follower;
            public Vector3 originalPosition;
            public Vector3 originalLocalPosition;
            public Quaternion originalRotation;
            public bool originalActive;
        }

        private readonly List<Binding> _bindings = new List<Binding>();
        private bool _taken;

        public int Count => _bindings.Count;
        public bool IsTakenOver => _taken;

        /// <summary>
        /// 按名字序（Ordinal）收集代理，保证 index 稳定；
        /// 不用 GetComponentsInChildren 的返回序，那是未定义的。
        /// </summary>
        public void Bind(Transform proxyRoot)
        {
            _bindings.Clear();
            _taken = false;
            if (proxyRoot == null) return;

            var found = new List<Transform>();
            for (int i = 0; i < proxyRoot.childCount; i++)
            {
                var child = proxyRoot.GetChild(i);
                if (child.name.StartsWith("TabletopProxy_")) found.Add(child);
            }
            found.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            for (int i = 0; i < found.Count; i++)
            {
                var proxy = found[i];
                _bindings.Add(new Binding
                {
                    proxy = proxy,
                    follower = proxy.GetComponent<TabletopProxyFollower>(),
                    originalPosition = proxy.position,
                    originalLocalPosition = proxy.localPosition,
                    originalRotation = proxy.rotation,
                    originalActive = proxy.gameObject.activeSelf
                });
            }
        }

        public Transform ProxyAt(int index) =>
            index >= 0 && index < _bindings.Count ? _bindings[index].proxy : null;

        /// <summary>接管前的世界位姿——编队要拿它保住台面高度（y 不改）。</summary>
        public Vector3 OriginalPositionAt(int index) =>
            index >= 0 && index < _bindings.Count ? _bindings[index].originalPosition : Vector3.zero;

        /// <summary>
        /// 接管前的**局部**坐标。Bind 发生在 Awake（早于 MrTabletopBootstrap 抬桌），
        /// 记下的世界 y 会过期；局部坐标则跟着父级（ActorTabletopProxy → TabletopAnchor）一起动，
        /// 因此编队放位应当用局部 y，而不是原始世界 y。
        /// </summary>
        public Vector3 OriginalLocalPositionAt(int index) =>
            index >= 0 && index < _bindings.Count ? _bindings[index].originalLocalPosition : Vector3.zero;

        /// <summary>接管：让 follower 停手，并保证代理可见，否则它会一直把代理拉回演员位置。</summary>
        public void Takeover()
        {
            if (_taken) return;
            _taken = true;

            for (int i = 0; i < _bindings.Count; i++)
            {
                var b = _bindings[i];
                if (b.follower != null) b.follower.enabled = false;
                if (b.proxy != null && !b.proxy.gameObject.activeSelf) b.proxy.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// 交还：还原位姿与激活态，并把 follower 重新打开。
        /// 先写回位姿再打开 follower，这样即便 follower 有绑定演员，下一帧 LateUpdate 也会自然覆盖，不会闪现一帧错位。
        /// </summary>
        public void Release()
        {
            if (!_taken) return;
            _taken = false;

            for (int i = 0; i < _bindings.Count; i++)
            {
                var b = _bindings[i];
                if (b.proxy == null) continue;
                b.proxy.position = b.originalPosition;
                b.proxy.rotation = b.originalRotation;
                if (b.follower != null) b.follower.enabled = true;
                b.proxy.gameObject.SetActive(b.originalActive);
            }
        }
    }
}
