using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// TabletopProxyVisual 的第二半：替换视觉体（prefab / GLB）。
    /// 原则：只换视觉子节点，**不碰 ActorNavigator、不重建代理对象**，
    /// 所以替换后走位、选中、代理跟随全部照常。
    /// </summary>
    public sealed partial class TabletopProxyVisual
    {
        private Renderer[] _originalRenderers;
        private float _originalBottomLocal = -1f;   // 原视觉底部（代理局部空间）
        [Tooltip("视觉体脚底相对原视觉底的额外抬高（世界米）。用于补偿代理沉入台面的部分。")]
        public float footLiftWorld = 0.009f;
        private bool _originalsHidden;

        /// <summary>
        /// 把当前视觉体换成 next。第一次调用时会隐藏代理自带的原始视觉（原 Capsule）。
        /// </summary>
        public void ReplaceWith(GameObject next)
        {
            if (next == null) return;

            if (!_originalsHidden)
            {
                // 只藏 renderer、不 SetActive 掉对象本身：代理身上可能还挂着 NavMeshObstacle 等组件。
                _originalRenderers = GetComponentsInChildren<Renderer>(true);
                foreach (var r in _originalRenderers)
                {
                    if (r == null) continue;
                    r.enabled = false;
                    // 原 Capsule 若自带 Collider，一并关掉，免得和新视觉打架
                    var col = r.GetComponent<Collider>();
                    if (col != null) col.enabled = false;
                }
                _originalsHidden = true;
                // 记下原视觉（Capsule）在代理局部空间的底边，供脚底对齐用
                var rb = _originalRenderers.Length > 0 && _originalRenderers[0] != null
                    ? _originalRenderers[0].bounds : new Bounds(transform.position, Vector3.zero);
                foreach (var r in _originalRenderers) if (r != null) rb.Encapsulate(r.bounds);
                _originalBottomLocal = (rb.min.y - transform.position.y) / Mathf.Max(1e-4f, transform.lossyScale.y);
            }

            if (_current != null) Destroy(_current);
            _current = next;
            next.transform.SetParent(transform, false);
            DontSaveMarker.Mark(next);   // prefab / GLB 实例同样不得入库
            next.transform.localRotation = Quaternion.identity;
            ApplyPolicyTo(next);
            AlignFeetToOrigin();
            // 原代理常常一截沉在台面里（实测 Capsule 底 0.891 / Table_Inset 顶 0.900），
            // 光贴原底会让人形脚也沉下去，所以按 footLiftWorld 补偿到台面。
            next.transform.localPosition += Vector3.up * (footLiftWorld / Mathf.Max(1e-4f, transform.lossyScale.y));
        }

        /// <summary>
        /// 按 EntityKind 摆正：竖直/水平、朝向、归一化。
        /// 走位与选中不在这里处理，本类只管「长什么样、怎么摆」。
        /// </summary>
        /// <summary>把视觉体的脚底对齐到代理原点（Capsule 中心）减去半高后的位置。</summary>
        private void AlignFeetToOrigin()
        {
            if (_current == null) return;
            var rs = _current.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            // 视觉体当前贴地用了 localPosition=0，其 bounds.min.y 就是世界里的脚底
            float delta = transform.position.y + _originalBottomLocal * transform.lossyScale.y - b.min.y;
            _current.transform.localPosition = new Vector3(0f, delta / Mathf.Max(1e-4f, transform.lossyScale.y), 0f);
        }

        private void ApplyPolicyTo(GameObject go)
        {
            var policy = EntityVisualPolicy.For(kind);
            if (!policy.Upright)
                go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // 车躺平
            else
                go.transform.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// 运行时用 GLB 替换视觉体（**异步**）。
        /// 必须走 ImportAsync：同步的 LoadFromFile 会把主线程阻塞死 —— 本轮实测用 .gltf 调同步版
        /// 直接把 Unity 编辑器卡到超时，只能重启。异步版用 LoadFromFileAsync + SynchronizationContext
        /// 回主线程，导入完成后再 Inspect 一次拿对账记录。
        /// </summary>
        public void ReplaceFromGltfAsync(string glbPath,
            System.Action<RuntimeAssetReconciliation> onDone, string assetId = "proxy")
        {
            var policy = EntityVisualPolicy.For(kind);
            // targetHeight 用世界尺度：Person 1.7m×0.05 = 0.085m
            float target = policy.SandboxExtent;

            RuntimeGltfImporter.ImportAsync(
                glbPath, transform, Vector3.zero,
                model =>
                {
                    var rec = RuntimeAssetReconciliation.Inspect(model, "tripo", assetId, glbPath, "导入成功");
                    ReplaceWith(model);
                    LastReconciliation = rec;
                    onDone?.Invoke(rec);
                },
                err =>
                {
                    Debug.LogWarning($"[TabletopProxyVisual] GLB 导入失败 {assetId}: {err?.Message}");
                    onDone?.Invoke(null);
                },
                target, assetId);
        }

        /// <summary>最近一次 GLB 导入的对账记录；未导入过为 null。</summary>
        public RuntimeAssetReconciliation LastReconciliation { get; private set; }

        /// <summary>换 prefab（下一帧或立即重建）。</summary>
        public void SetPrefab(GameObject prefab, bool rebuildNow = true)
        {
            visualPrefab = prefab;
            if (rebuildNow) Rebuild();
        }

        /// <summary>恢复代理自带视觉（调试用/回滚用）。</summary>
        public void RestoreOriginals()
        {
            if (_current != null) { Destroy(_current); _current = null; }
            if (_originalRenderers == null) return;
            foreach (var r in _originalRenderers)
            {
                if (r == null) continue;
                r.enabled = true;
                var col = r.GetComponent<Collider>();
                if (col != null) col.enabled = true;
            }
            _originalsHidden = false;
        }
    }
}
