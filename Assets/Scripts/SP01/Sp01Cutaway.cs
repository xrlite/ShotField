// 导演剖视（Dollhouse / Cutaway）服务：只改「哪台相机渲染哪一组墙」，不改任何物理状态。
//
// Observer：观察相机（沙盘外）按视点隐藏正对它的墙组，后墙保留；1:1 室内整体关闭。
// Shot    ：正式摄影机默认拍完整墙；镜头显式打开后按槽位隐藏。
// Physical：墙体始终 active —— 碰撞、导航、阴影、历史镜头与正式输出都不受影响。
//
// 迟滞：命中与退出阈值分开，避免观察者小幅移动时墙面反复闪。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01Cutaway : MonoBehaviour
    {
        [Tooltip("观察相机；留空取 Camera.main")]
        public UnityEngine.Camera observerCamera;

        [Tooltip("进入隐藏的余弦阈值（越大越容易隐藏）")]
        [Range(0f, 1f)] public float hideEnter = 0.35f;

        [Tooltip("退出隐藏的余弦阈值（必须小于 hideEnter 才有迟滞）")]
        [Range(0f, 1f)] public float hideExit = 0.15f;

        [Tooltip("1:1 片场内关闭剖视（室内看完整房间）")]
        public bool disableInOneToOne = true;

        [Tooltip("诊断：当前被观察相机隐藏的槽位")]
        public List<Sp01WallSlot> observerHidden = new List<Sp01WallSlot>();

        [Tooltip("镜头级：当前镜头显式隐藏的墙组（空 = 拍完整墙）")]
        public List<Sp01WallSlot> shotHidden = new List<Sp01WallSlot>();

        [Tooltip("镜头级：当前镜头「不进镜头」的演员/道具（观察相机仍可见，正式摄影机不拍）")]
        public List<GameObject> shotHiddenObjects = new List<GameObject>();

        readonly Dictionary<GameObject, int> m_OriginalLayers = new Dictionary<GameObject, int>();

        readonly List<Sp01WallGroup> m_Groups = new List<Sp01WallGroup>();
        readonly HashSet<Sp01WallSlot> m_ObserverHidden = new HashSet<Sp01WallSlot>();
        ScaleRig m_Scale;
        int m_ObserverBaseMask;
        bool m_ObserverCaptured;
        bool m_DeviceMode; // v62：设备端走渲染器显隐，绝不碰 SpatialAdapter 主相机 cullingMask

        public IReadOnlyList<Sp01WallGroup> Groups => m_Groups;
        public bool ObserverActive { get; private set; }

        void OnEnable()
        {
            if (Application.isMobilePlatform)
            {
                // v62 设备安全剖视：墙面复位默认层（避免 SpatialAdapter 拒绝 layer 20-27），
                // 观察者隐藏改走渲染器显隐，绝不覆写 Camera.main.cullingMask（那会白屏）。
                m_DeviceMode = true;
                foreach (var g in FindObjectsByType<Sp01WallGroup>(FindObjectsInactive.Exclude))
                    foreach (var t in g.GetComponentsInChildren<Transform>(true))
                        t.gameObject.layer = 0;
                Refresh();
                ObserverActive = false;
                return;
            }
            Refresh();
        }

        void OnDisable()
        {
            if (m_DeviceMode)
            {
                m_ObserverHidden.Clear();
                observerHidden.Clear();
                return;
            }
            var cam = observerCamera != null ? observerCamera : UnityEngine.Camera.main;
            if (cam != null && m_ObserverCaptured) cam.cullingMask = m_ObserverBaseMask;
            m_ObserverHidden.Clear();
            observerHidden.Clear();
        }

        /// <summary>重新收集当前有效舞台的墙面分组：排除失活物体（隐藏预设与镜像代理同样不会出现在这里）。</summary>
        public void Refresh()
        {
            m_Groups.Clear();
            var all = FindObjectsByType<Sp01WallGroup>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                var g = all[i];
                if (g == null || !g.isActiveAndEnabled) continue;
                m_Groups.Add(g);
            }
        }

        /// <summary>设置当前镜头显式隐藏的墙组；传 null / 空集合即恢复「拍完整墙」。</summary>
        public void SetShotHidden(IEnumerable<Sp01WallSlot> slots)
        {
            shotHidden.Clear();
            if (slots == null) return;
            foreach (var s in slots) if (!shotHidden.Contains(s)) shotHidden.Add(s);
        }

        /// <summary>把一批演员/道具标成「不进这个镜头」：挪到 SP01ShotHidden layer，观察相机照常可见。</summary>
        public void SetShotHiddenObjects(IEnumerable<GameObject> objects)
        {
            foreach (var kv in m_OriginalLayers)
                if (kv.Key != null) SetLayerRecursive(kv.Key, kv.Value);
            m_OriginalLayers.Clear();
            shotHiddenObjects.Clear();
            if (objects == null) return;

            int layer = LayerMask.NameToLayer("SP01ShotHidden");
            if (layer < 0) return;
            foreach (var go in objects)
            {
                if (go == null) continue;
                if (!m_OriginalLayers.ContainsKey(go)) m_OriginalLayers[go] = go.layer;
                SetLayerRecursive(go, layer);
                if (!shotHiddenObjects.Contains(go)) shotHiddenObjects.Add(go);
            }
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            var all = go.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++) all[i].gameObject.layer = layer;
        }

        /// <summary>把镜头设置写到正式摄影机：先把墙面 layer 全部打开，再按 shotHidden 与「不进镜头」对象剔除。</summary>
        public void ApplyShotMask(UnityEngine.Camera cam)
        {
            if (cam == null) return;
            int mask = cam.cullingMask;
            for (int i = 0; i <= (int)Sp01WallSlot.Other; i++)
            {
                int layer = LayerMask.NameToLayer(Sp01WallGroup.LayerNameOf((Sp01WallSlot)i));
                if (layer >= 0) mask |= 1 << layer;
            }
            for (int i = 0; i < shotHidden.Count; i++)
            {
                int layer = LayerMask.NameToLayer(Sp01WallGroup.LayerNameOf(shotHidden[i]));
                if (layer >= 0) mask &= ~(1 << layer);
            }
            int shotHiddenLayer = LayerMask.NameToLayer("SP01ShotHidden");
            if (shotHiddenLayer >= 0) mask &= ~(1 << shotHiddenLayer);
            cam.cullingMask = mask;
        }

        void LateUpdate()
        {
            if (m_DeviceMode) { LateUpdateDevice(); return; }
            var cam = observerCamera != null ? observerCamera : UnityEngine.Camera.main;
            if (cam == null) return;
            if (!m_ObserverCaptured) { m_ObserverBaseMask = cam.cullingMask; m_ObserverCaptured = true; }
            if (m_Scale == null) m_Scale = FindAnyObjectByType<ScaleRig>();

            bool oneToOne = disableInOneToOne && m_Scale != null && m_Scale.IsOneToOne;
            ObserverActive = !oneToOne;
            if (!ObserverActive)
            {
                if (cam.cullingMask != m_ObserverBaseMask) cam.cullingMask = m_ObserverBaseMask;
                if (m_ObserverHidden.Count > 0) { m_ObserverHidden.Clear(); observerHidden.Clear(); }
                return;
            }

            var eye = cam.transform.position;
            int mask = m_ObserverBaseMask;
            for (int i = 0; i < m_Groups.Count; i++)
            {
                var g = m_Groups[i];
                if (g == null || !g.isActiveAndEnabled) continue;
                var toEye = eye - g.CenterWorld;
                if (!g.isCeiling) toEye.y *= 0.35f;
                if (toEye.sqrMagnitude < 1e-8f) continue;

                float c = Vector3.Dot(g.OutwardWorld, toEye.normalized);
                bool was = m_ObserverHidden.Contains(g.slot);
                bool hide = was ? c > hideExit : c > hideEnter;
                if (hide)
                {
                    m_ObserverHidden.Add(g.slot);
                    int layer = LayerMask.NameToLayer(Sp01WallGroup.LayerNameOf(g.slot));
                    if (layer >= 0) mask &= ~(1 << layer);
                }
                else m_ObserverHidden.Remove(g.slot);
            }

            cam.cullingMask = mask;
            observerHidden.Clear();
            foreach (var s in m_ObserverHidden) observerHidden.Add(s);
        }

        // 设备端：观察者隐藏墙面靠渲染器显隐（不碰主相机 cullingMask，避免白屏）。
        // 1:1 时全部显示；沙盘时按视点余弦隐藏正对的墙组，碰撞与物理不受影响。
        void LateUpdateDevice()
        {
            if (m_Groups.Count == 0) Refresh();
            if (m_Scale == null) m_Scale = FindAnyObjectByType<ScaleRig>();
            bool oneToOne = disableInOneToOne && m_Scale != null && m_Scale.IsOneToOne;
            ObserverActive = !oneToOne;
            var cam = UnityEngine.Camera.main;
            var eye = cam != null ? cam.transform.position : Vector3.zero;
            for (int i = 0; i < m_Groups.Count; i++)
            {
                var g = m_Groups[i];
                bool show = true;
                if (g != null && g.isActiveAndEnabled && ObserverActive)
                {
                    var toEye = eye - g.CenterWorld;
                    if (!g.isCeiling) toEye.y *= 0.35f;
                    if (toEye.sqrMagnitude > 1e-8f)
                    {
                        float c = Vector3.Dot(g.OutwardWorld, toEye.normalized);
                        bool was = m_ObserverHidden.Contains(g.slot);
                        bool hide = was ? c > hideExit : c > hideEnter;
                        show = !hide;
                        if (hide) m_ObserverHidden.Add(g.slot); else m_ObserverHidden.Remove(g.slot);
                    }
                }
                SetRenderers(g, show);
            }
            observerHidden.Clear();
            foreach (var s in m_ObserverHidden) observerHidden.Add(s);
        }

        static void SetRenderers(Sp01WallGroup g, bool enabled)
        {
            if (g == null) return;
            var rs = g.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++) rs[i].enabled = enabled;
        }
    }
}
