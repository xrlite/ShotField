using System.Collections.Generic;
using ShotField.Studio;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 沙盘建筑墙体剖视注册器：统一委托给 <see cref="DirectorCutaway"/> 进行相机作用域隔离渲染，
    /// 不再各自修改 forceRenderingOff，也不再影响 1:1 墙体或正式机位拍摄。
    /// </summary>
    internal sealed class TabletopRoomCutaway : MonoBehaviour
    {
        private readonly List<(Transform plane, Vector3 outward)> _walls = new List<(Transform, Vector3)>();
        private Transform _observer;

        public void BindObserver(Transform observer)
        {
            _observer = observer;
            if (_observer != null && DirectorCutaway.Instance != null &&
                DirectorCutaway.Instance.ObserverOverride == null && !_observer.CompareTag("MainCamera"))
                DirectorCutaway.Instance.ObserverOverride = _observer;
        }

        public void AddWall(Transform plane, Vector3 outward)
        {
            if (plane == null || outward.sqrMagnitude < 1e-6f) return;
            for (int i = 0; i < _walls.Count; i++)
                if (_walls[i].plane == plane) return;
            var dir = outward.normalized;
            _walls.Add((plane, dir));
            if (isActiveAndEnabled)
                DirectorCutaway.EnsureInstance().RegisterExplicitWall(transform, plane, dir);
        }

        private void OnEnable()
        {
            var cutaway = DirectorCutaway.EnsureInstance();
            BindObserver(_observer);
            for (int i = 0; i < _walls.Count; i++)
                cutaway.RegisterExplicitWall(transform, _walls[i].plane, _walls[i].outward);
            cutaway.Rebuild();
        }

        private void OnDisable()
        {
            if (DirectorCutaway.Instance != null && gameObject.scene.isLoaded)
                DirectorCutaway.Instance.Rebuild();
        }

        private void OnDestroy()
        {
            if (DirectorCutaway.Instance != null)
                DirectorCutaway.Instance.UnregisterExplicitOwner(transform);
        }
    }
}
