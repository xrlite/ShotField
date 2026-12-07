using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class DirectorDockPanel
    {
        /// <summary>面板推荐阅读距离。0.925×0.478 m 在 40° 垂直视场下 1.30 m 处约占 40° 宽，
        /// 是「一臂内、不转头也能读、又不糊满视野」的大小；视场更窄的设备按比例后退。</summary>
        internal float ReadDistance()
        {
            var camera = HeadCamera();
            if (camera == null) return 0.60f;
            // 2026-12-05：沙盘模式下相机离沙盘右墙/台面只有 0.6–0.8 m，面板一旦放到 1 m 以外就会
            // 沉进沙盘几何体里被吃掉半块（染红探针实证）。所以把面板拉回到沙盘之前 0.6 m，
            // 尺寸同步缩小（见 DirectorDockPanel.Create 的 localScale），视角不变、字反而更清楚。
            float fov = Mathf.Clamp(camera.fieldOfView, 20f, 80f);
            float scale = Mathf.Tan(20f * Mathf.Deg2Rad) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            return Mathf.Clamp(0.60f * scale, 0.55f, 0.75f);
        }

        /// <summary>取真正渲染的那台相机：本工程 Camera.main 是沙盘预览机，与头显视点不是同一个。</summary>
        internal static Camera HeadCamera()
        {
            Camera best = null;
            foreach (var c in Camera.allCameras)
            {
                if (!c.enabled || c.targetTexture != null) continue;
                if (best == null || c.depth > best.depth) best = c;
            }
            if (best == null) best = Camera.main;
            return best;
        }

        internal void PlaceForEye(Vector3 eyePosition)
        {
            if (eyePosition.y < 0.30f || eyePosition.sqrMagnitude < 0.01f) return;
            // 2026-12-04：ScaleToggleCapsule 每帧都会调本方法，面板因此被钉死在固定位。
            // 用户一旦亲手抓过或点过「居中」，就把位置交还给用户，不再自动摆位。
            var grab = GetComponent<DirectorDockGrab>();
            if (grab != null && grab.ManualPlacement) return;
            var parent = transform.parent;
            var camera = HeadCamera();
            if (camera == null) return;
            // 2026-12-05：编辑器里渲染用的是 PrevisSandboxCamera，而 _head（XR 相机）在编辑器内是停用的，
            // 两者位置差四五十分米，面板按头显摆完再从渲染机位看就是斜的、还偏大。以渲染机位为准，
            // 真机里 HeadCamera 就是头显相机，行为不变。
            eyePosition = camera.transform.position;
            // 2026-12-05（UI 返修）：原来位置 = 眼 + (胶囊位置 − 眼)，也就是把胶囊到眼睛的距离直接
            // 抄给面板。胶囊在沙盘/1:1 下的距离差很大，面板会被推到 2–3 m，字小到读不出（用户 1:1 截图实证）。
            // 现在距离由面板自身可视尺寸决定，方向只借用胶囊朝向；再右偏 18°、下沉 10 cm，
            // 把视线正中的演员让出来，面板仍整块留在视野内。
            Vector3 forward = parent != null ? parent.position - eyePosition : camera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0004f) forward = camera.transform.forward;
            forward.Normalize();
            float distance = ReadDistance();
            // 2026-12-05 定案：改成「屏幕空间式」摆放——直接用相机自身的朝向做面板朝向，
            // 只在相机右方/下方各偏移一段距离。这样面板永远与画面平行，不存在任何斜切；
            // 也不再依赖胶囊朝向（沙盘/1:1 两个朝向差很大，之前斜切就是它引起的）。
            var camRot = camera.transform.rotation;
            var camRight = camRot * Vector3.right;
            var camUp = camRot * Vector3.up;
            // 2026-12-05 真因：沙盘模式下相机离沙盘台面只有 0.5–0.8 m，面板放在 1.2–1.3 m 的右下方时
            // 会整块沉进台面以下，左半被台面吃掉（染红探针实证：底板只露出右半，边界正好沿台面边缘）。
            // 所以面板改放相机右上方——那里是大厅的空腔，既不穿模，也不压沙盘主体。
            var position = eyePosition + camRot * Vector3.forward * distance
                           + camRight * (distance * 0.42f) + camUp * (distance * 0.20f);
            var rotation = camRot;
            if (IsOpen && TryGetPanelBlocker(camera, position, rotation, out var hit) &&
                hit.collider.GetComponentInParent<ActorNavigator>() != null)
                position += Vector3.up * 0.14f;
            for (int attempt = 0; attempt < 3 && IsOpen && TryGetPanelBlocker(camera, position, rotation, out _); attempt++)
                position -= camRot * Vector3.forward * 0.08f;
            position += ViewportCorrection(camera, PanelPoint(position, rotation, Vector3.zero), 0.30f, 0.66f, 0.24f, 0.80f);
            AvoidDockOcclusion(camera, ref position, rotation);
            FitInView(camera, ref position, rotation);
            rotation = camRot;
            transform.SetPositionAndRotation(position, rotation);
        }

        private void LateUpdate()
        {
            EnsureCutawayLeakSubscription();
            if (!IsOpen) return;
            var grab = GetComponent<DirectorDockGrab>();
            if (grab != null && grab.ManualPlacement) return;
            var camera = HeadCamera();
            if (camera != null) PlaceForEye(camera.transform.position);
        }

        private void AvoidDockOcclusion(Camera camera, ref Vector3 position, Quaternion rotation)
        {
            if (_panel == null) return;
            var rect = (RectTransform)_panel.transform;
            var half = new Vector2(rect.rect.width * 0.5f, rect.rect.height * 0.5f);
            GetExtents(camera, position, rotation, half, out var pMin, out var pMax, out float depth);
            var table = FindAnyObjectByType<TabletopDirector>();
            if (table != null && table.currentMode == TabletopDirector.ScaleMode.TabletopMini)
            {
                var cone = camera.WorldToViewportPoint(table.TabletopAnchor.position + Vector3.up * 0.12f);
                if (cone.z > 0.1f && pMin.x < cone.x + 0.14f && pMax.x > cone.x - 0.14f && pMin.y < cone.y + 0.12f)
                    position += camera.transform.up * ((cone.y + 0.14f - pMin.y) * depth * 0.45f)
                             + camera.transform.right * (depth * 0.16f);
            }
            foreach (var actor in ActorSelection.All)
            {
                if (actor == null || !actor.gameObject.activeInHierarchy) continue;
                var vp = camera.WorldToViewportPoint(actor.transform.position + Vector3.up * 1.1f);
                if (vp.z > 0.1f && vp.x >= pMin.x - 0.04f && vp.x <= pMax.x + 0.04f && vp.y >= pMin.y - 0.04f && vp.y <= pMax.y + 0.04f)
                    position += camera.transform.right * (vp.x < 0.5f ? depth * 0.18f : -depth * 0.18f);
            }
        }

        /// <summary>按四角投影把整块面板塞回视野内。只夹中心点的话，面板一高就会顶出上下边。</summary>
        private void FitInView(Camera camera, ref Vector3 position, Quaternion rotation)
        {
            if (_panel == null) return;
            var rect = (RectTransform)_panel.transform;
            var half = new Vector2(rect.rect.width * 0.5f, rect.rect.height * 0.5f);
            GetExtents(camera, position, rotation, half, out var min, out var max, out float z);
            const float margin = 0.05f;
            float dx = 0f, dy = 0f;
            if (max.x > 1f - margin) dx = (1f - margin) - max.x;
            else if (min.x < margin) dx = margin - min.x;
            if (max.y > 1f - margin) dy = (1f - margin) - max.y;
            else if (min.y < margin) dy = margin - min.y;
            if (Mathf.Abs(dx) < 0.001f && Mathf.Abs(dy) < 0.001f) return;
            var from = camera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, z));
            var to = camera.ViewportToWorldPoint(new Vector3(0.5f + dx, 0.5f + dy, z));
            position += to - from;
        }

        private void GetExtents(Camera camera, Vector3 position, Quaternion rotation, Vector2 half,
            out Vector2 min, out Vector2 max, out float depth)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            depth = 1f;
            for (int i = 0; i < 4; i++)
            {
                var corner = new Vector3(i < 2 ? -half.x : half.x, (i % 2 == 0) ? -half.y : half.y, 0f);
                var p = camera.WorldToViewportPoint(PanelPoint(position, rotation, corner));
                if (p.z <= 0.05f) continue;
                depth = p.z;
                min.x = Mathf.Min(min.x, p.x); max.x = Mathf.Max(max.x, p.x);
                min.y = Mathf.Min(min.y, p.y); max.y = Mathf.Max(max.y, p.y);
            }
            if (min.x > max.x) { min = Vector2.zero; max = Vector2.one; }
        }

        private Vector3 PanelPoint(Vector3 position, Quaternion rotation, Vector3 panelLocalOffset)
        {
            var point = _panel.transform.localPosition + panelLocalOffset;
            return position + rotation * Vector3.Scale(point, transform.lossyScale);
        }

        private bool TryGetPanelBlocker(Camera camera, Vector3 position, Quaternion rotation, out RaycastHit hit)
        {
            var eye = camera.transform.position;
            var rightHand = eye + camera.transform.right * 0.20f - camera.transform.up * 0.22f;
            for (int i = -1; i <= 1; i++)
            {
                var point = PanelPoint(position, rotation, new Vector3(i * 250f, -192f, 0f));
                var fromEye = point - eye;
                if (Physics.Raycast(eye, fromEye.normalized, out hit, fromEye.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
                var fromHand = point - rightHand;
                if (Physics.Raycast(rightHand, fromHand.normalized, out hit, fromHand.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
            }
            hit = default;
            return false;
        }

        internal static Vector3 ViewportCorrection(Camera camera, Vector3 center, float minY, float maxY,
            float minX = 0f, float maxX = 1f)
        {
            var projected = camera.WorldToViewportPoint(center);
            if (projected.z <= 0.1f) return Vector3.zero;
            float desiredX = Mathf.Clamp(projected.x, minX, maxX);
            float desiredY = Mathf.Clamp(projected.y, minY, maxY);
            if (Mathf.Approximately(desiredX, projected.x) && Mathf.Approximately(desiredY, projected.y))
                return Vector3.zero;
            return camera.ViewportToWorldPoint(new Vector3(desiredX, desiredY, projected.z)) - center;
        }
    }
}



