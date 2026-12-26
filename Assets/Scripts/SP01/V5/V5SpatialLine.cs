// V5 空间连线：用预导出的 ModelBlock 细长块（设备端）/ URP Unlit Quad（编辑器）拼成线段，
// 彻底替换 SpatialAdapter 6.3.0 明确「Not supported」的 LineRenderer。
// 着色统一走 Sp01RailGfx.BlockMaterial（内部 Sp01DeviceMaterial.Register 登记）与 Sp01DeviceRegister.Ensure 补登记，
// 不使用 MaterialPropertyBlock / 全局 Shader 属性。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5SpatialLine : MonoBehaviour
    {
        readonly List<Transform> m_Segments = new List<Transform>();
        Color m_Color = Color.white;
        float m_Width = 0.004f;
        float m_Depth = 0.004f;
        bool m_MaterialDirty;

        public int SegmentCount => m_Segments.Count;

        public static V5SpatialLine Create(Transform parent, string name, Color color, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<V5SpatialLine>();
            line.m_Color = color;
            line.m_Width = Mathf.Max(0.001f, width);
            V5SpatialKit.SetLayer(go, 5);
            return line;
        }

        public void SetColor(Color color)
        {
            m_Color = color;
            m_MaterialDirty = true;
            ApplyMaterial();
        }

        void ApplyMaterial()
        {
            if (!m_MaterialDirty) return;
            m_MaterialDirty = false;
            var mat = Sp01RailGfx.BlockMaterial(m_Color);
            for (int i = 0; i < m_Segments.Count; i++)
            {
                var seg = m_Segments[i];
                if (seg == null) continue;
                var mr = seg.GetComponent<MeshRenderer>();
                if (mr != null && mat != null) mr.sharedMaterial = mat;
            }
        }

        /// <summary>两点一线：编辑器与设备端同一套块缩放，长度/朝向按相机朝向自动摆正。</summary>
        public void SetSegment(Vector3 a, Vector3 b)
        {
            var seg = EnsureSegment(0);
            if (seg == null) return;
            Place(seg, a, b, m_Width);
            for (int i = 1; i < m_Segments.Count; i++) SetSegActive(i, false);
            ApplyMaterial();
        }

        /// <summary>折线/多段线：逐段拼接，画血缘光束与箭头 V 形。</summary>
        public void SetPolyline(IList<Vector3> points)
        {
            int n = points != null ? points.Count : 0;
            int segCount = Mathf.Max(0, n - 1);
            for (int i = 0; i < segCount; i++)
            {
                var seg = EnsureSegment(i);
                if (seg == null) continue;
                Place(seg, points[i], points[i + 1], m_Width);
            }
            for (int i = segCount; i < m_Segments.Count; i++) SetSegActive(i, false);
            ApplyMaterial();
        }

        Transform EnsureSegment(int index)
        {
            while (m_Segments.Count <= index)
            {
                var seg = Sp01RailGfx.Quad("Seg_" + m_Segments.Count, transform, Vector2.one, m_Color, 0f);
                if (seg == null) return null;
                seg.name = "Seg_" + m_Segments.Count;
                if (m_Segments.Count == 0) m_Depth = seg.localScale.z > 1e-4f ? seg.localScale.z : 0.004f;
                seg.gameObject.layer = 5;
                m_Segments.Add(seg);
                m_MaterialDirty = true;
                if (Application.isMobilePlatform) Sp01DeviceRegister.Ensure(seg.gameObject);
            }
            var target = m_Segments[index];
            SetSegActive(index, true);
            return target;
        }

        void SetSegActive(int index, bool active)
        {
            if (index < 0 || index >= m_Segments.Count) return;
            var seg = m_Segments[index];
            if (seg != null && seg.gameObject.activeSelf != active) seg.gameObject.SetActive(active);
        }

        void Place(Transform seg, Vector3 a, Vector3 b, float width)
        {
            Vector3 delta = b - a;
            float len = delta.magnitude;
            if (len < 1e-4f)
            {
                seg.position = (a + b) * 0.5f;
                seg.localScale = new Vector3(0.001f, width, m_Depth);
                return;
            }
            Vector3 dir = delta / len;
            Vector3 mid = (a + b) * 0.5f;
            var cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : mid + Vector3.forward * 0.5f;
            Vector3 toEye = eye - mid;
            if (toEye.sqrMagnitude < 1e-6f) toEye = Vector3.forward;
            toEye.Normalize();
            Vector3 normal = Vector3.Cross(dir, toEye);
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.Cross(dir, Vector3.up);
            normal.Normalize();
            // 局部 Z 朝相机、局部 X 沿线方向、局部 Y 为线宽方向，保证块面完整朝向观察者。
            Vector3 zAxis = -normal;
            Vector3 yAxis = Vector3.Cross(zAxis, dir);
            if (yAxis.sqrMagnitude < 1e-6f) yAxis = Vector3.up;
            seg.SetPositionAndRotation(mid, Quaternion.LookRotation(zAxis, yAxis.normalized));
            seg.localScale = new Vector3(len, width, m_Depth);
        }
    }
}
