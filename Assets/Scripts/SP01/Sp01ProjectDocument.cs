// ProjectDoc 的 SP01 适配层：实体收集 / 套用 / 旧档一次性只读迁移。
//
// 三条写入端收敛到一处：
//   Drop 落位   → SaveFromScene()          （替代 sp01_layout.json 写入）
//   启动套用    → LoadAndApply()           （ProjectDoc 优先，旧档兜底）
//   场景编辑流  → 也走同一份 DTO（SceneEditStateStore.SyncFromEditState 只更新内存）
// 旧 sp01_layout.json 不再写，只在 ProjectDoc 不存在时读一次并转存，读完即止。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public static class Sp01ProjectDocument
    {
        /// <summary>按注册表抓一份项目文档快照（每个实体一条，基准坐标 + 水平朝向）。</summary>
        public static ProjectDocumentDto Capture()
        {
            var doc = ProjectDocumentStore.LoadOrCreate();
            var previous = doc.entities;
            doc.entities = new System.Collections.Generic.List<ProjectEntityDto>();
            doc.sceneRevision = Mathf.Max(doc.sceneRevision + 1, UnifiedProjectState.Current.SceneRevision);
            var all = Sp01EntityRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                var t = e.Anchor;
                if (t == null) continue;
                if (e.id.StartsWith("user.", System.StringComparison.Ordinal))
                {
                    var live = t.GetComponent<Sp01WorldItem>();
                    if (!live || string.IsNullOrEmpty(live.Source)) continue;
                    var item = new ProjectEntityDto { id=e.id, kind=live.Actor ? "actor" : "prop", assetRef=live.Source };
                    item.displayName = t.name;
                    item.stageLocal = t.localPosition;
                    item.localRotation = t.localRotation;
                    item.localScale = t.localScale;
                    item.position = Sp01EntityRegistry.ToBase(t.position);
                    item.yaw = Sp01EntityRegistry.BaseRotation(t).eulerAngles.y;
                    item.active = t.gameObject.activeSelf;
                    doc.entities.Add(item);
                    continue;
                }
                var yaw = Sp01EntityRegistry.BaseRotation(t).eulerAngles.y;
                doc.entities.Add(new ProjectEntityDto
                {
                    id = e.id,
                    kind = e.kind.ToString().ToLowerInvariant(),
                    position = Sp01EntityRegistry.ToBase(t.position),
                    yaw = Mathf.Repeat(yaw + 180f, 360f) - 180f,
                    active = t.gameObject.activeSelf
                });
            }
            // Preserve unavailable imports rather than losing them when saving an unrelated move.
            foreach (var old in previous)
                if (old != null && !string.IsNullOrEmpty(old.assetRef) && !doc.entities.Exists(x => x.id == old.id))
                    doc.entities.Add(old);
            return doc;
        }

        /// <summary>抓快照 → 写 project_doc.json → 同时推进内存状态。返回文件路径，失败返回空串。</summary>
        public static string SaveFromScene()
        {
            var doc = Capture();
            if (doc.entities.Count == 0 && Sp01Projects.Home) return string.Empty;
            var path = ProjectDocumentStore.Save(doc);
            if (V5.V5AtollJellyCase.Instance is { } island) island.Life.SaveLayout();
            Sp01EntityRegistry.Publish(UnifiedProjectState.Current, "project-doc-save");
            Debug.Log($"[PROJDOC] saved entities={doc.entities.Count} rev={doc.sceneRevision} -> {path}");
            return path;
        }

        /// <summary>把一份文档套回场景（按语义 id；旧名也认）。返回套用条数。</summary>
        public static int Apply(ProjectDocumentDto doc)
        {
            if (doc == null || doc.entities == null) return 0;
            int n = 0;
            for (int i = 0; i < doc.entities.Count; i++)
            {
                var e = doc.entities[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                if (!string.IsNullOrEmpty(e.assetRef) && e.id.StartsWith("user.", System.StringComparison.Ordinal))
                {
                    var t = Sp01EntityRegistry.Resolve(e.id)?.Anchor;
                    if (!t)
                    {
                        var live = Sp01WorldItem.Spawn(e.assetRef, e.id, e.displayName ?? "场景对象");
                        if (live) t = live.transform;
                    }
                    if (!t || t.parent != Sp01EntityRegistry.Stage) continue;
                    if (!t.TryGetComponent<Sp01WorldItem>(out var item) || !item.Use(e.assetRef)) continue;
                    t.name = e.displayName ?? t.name;
                    t.SetLocalPositionAndRotation(e.stageLocal, e.localRotation);
                    t.localScale = e.localScale;
                    t.gameObject.SetActive(e.active);
                    n++;
                    continue;
                }
                if (Sp01EntityRegistry.ApplyBasePose(e.id, e.position, e.yaw)) n++;
            }
            Debug.Log($"[PROJDOC] applied entities={n}/{doc.entities.Count} rev={doc.sceneRevision}");
            return n;
        }

        /// <summary>启动套用：ProjectDoc 优先；没有就迁移一次旧 sp01_layout.json 并转存。</summary>
        public static int LoadAndApply()
        {
            if (ProjectDocumentStore.TryLoad(out var doc)) return Apply(doc);
            if (SceneEditStateStore.ProjectFolderOverride != null) return 0;
            int n = ImportLegacyLayout();
            if (n > 0) SaveFromScene();
            return n;
        }

        /// <summary>旧 sp01_layout.json（Stage 本地坐标 + yaw）→ 基准位姿。读完不再写回。</summary>
        public static int ImportLegacyLayout()
        {
            if (!Sp01LayoutStore.TryLoad(out var map)) return 0;
            var stage = Sp01EntityRegistry.Stage;
            int n = 0;
            foreach (var kv in map)
            {
                var e = Sp01EntityRegistry.Resolve(kv.Key);
                if (e == null) continue;
                Vector3 local = kv.Value.Position;
                Vector3 world = stage != null ? stage.TransformPoint(local) : local;
                if (Sp01EntityRegistry.ApplyBasePose(e.id, Sp01EntityRegistry.ToBase(world), kv.Value.yaw)) n++;
            }
            Debug.Log($"[PROJDOC] legacy sp01_layout imported={n}（旧档只读，已转存 project_doc.json）");
            return n;
        }
    }
}
