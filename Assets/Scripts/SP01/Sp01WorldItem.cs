using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    // Runtime view only. The project document owns saved identity and pose.
    public sealed partial class Sp01WorldItem : MonoBehaviour
    {
        public string Source { get; private set; }
        public string Id => GetComponent<Sp01Piece>().pieceId;
        public bool Actor => Id.StartsWith("user.actor.");
        readonly Dictionary<string, Transform> variants = new();
        static readonly Dictionary<Mesh, Mesh> extras = new();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache() => extras.Clear();

        public static Sp01WorldItem Spawn(string source, string id, string title)
        {
            Transform stage = Sp01EntityRegistry.Stage;
            if (!stage || string.IsNullOrEmpty(id) || !id.StartsWith("user.")) return null;
            var go = new GameObject(title);
            go.transform.SetParent(stage, false);
            go.AddComponent<Sp01Piece>().pieceId = id;
            var item = go.AddComponent<Sp01WorldItem>();
            if (item.Use(source)) return item;
            go.GetComponent<Sp01Piece>().pieceId = "";
            go.SetActive(false);
            return null;
        }

        public bool Use(string source)
        {
            if (string.IsNullOrEmpty(source)) return false;
            if (source == "block" || source == "block1" || source == "block2")
                return UseBlock(source, source == "block" ? 0 : source == "block1" ? 1 : 2);
            if (source == "camera") return UseCamera();
            if (source.EndsWith(".glb", System.StringComparison.OrdinalIgnoreCase)) return UseGlb(source);
            if (!variants.TryGetValue(source, out var view))
            {
                if (Application.isMobilePlatform && (source == "actor" || source == "extra")
                    && TrySpawnExportedActor(source, out view))
                {
                    view.SetParent(transform, false);
                    if (!Fit(view, source)) { view.gameObject.SetActive(false); return false; }
                    variants.Add(source, view);
                }
                else
                {
                    var original = SourceRoot(source);
                    if (!original) return false;
                    view = new GameObject("Visual").transform;
                    view.SetParent(transform, false);
                    if (IsRigged(source)) CopyActor(original, view, source == "extra");
                    else CopySurfaces(original, view);
                    if (!Fit(view, source))
                    {
                        view.gameObject.SetActive(false);
                        return false;
                    }
                    variants.Add(source, view);
                }
            }
            foreach (var pair in variants) pair.Value.gameObject.SetActive(pair.Key == source);
            Source = source;
            return true;
        }

        /// <summary>外部 / AI 生成的 GLB：异步导入到 Visual，高度按目录给的沙盘高度归一。</summary>
        bool UseGlb(string path)
        {
            // 同一份 GLB 只导入一次：存档恢复会连续调用 Use（Spawn 一次 + Apply 再一次），
            // 不去重的话模型会被导三遍（2026-12-12 实测三角面 4836 → 14508）。
            if (variants.ContainsKey(path)) { Activate(path); return true; }
            var view = new GameObject("Visual").transform;
            view.SetParent(transform, false);
            variants.Add(path, view);
            Source = path;
            float h = 0.18f;
            var e = Sp01AssetCatalog.FindBySource(path);
            if (e != null && e.sandboxHeight > 0f) h = e.sandboxHeight;
            ShotField.RuntimeUI.RuntimeGltfImporter.ImportAsync(path, view, Vector3.zero,
                model =>
                {
                    if (model == null) return;
                    model.name = "Glb";
                    // 导入器把模型钉在导入那一刻的世界坐标上，而此时物件早被摆位/拖走了：
                    // 重新接地到物件原点，再按真实包围盒落回桌面（否则模型会留在舞台中心、悬空 5cm）。
                    ShotField.RuntimeUI.RuntimeGltfImporter.SnapToParentOrigin(model);
                    Sp01WorldPlacement.Land(this, FindObjectsByType<Sp01WorldItem>());
                    // 导入是异步的：落位时还没有包围盒，尺寸到位后再夹一次，避免大件伸出桌沿。
                    Sp01WorldPlacement.ClampToTable(this);
                },
                ex => { Debug.LogWarning("[SP01] GLB 导入失败：" + ex.GetType().Name + " " + ex.Message); },
                h, "sp01_lib");
            return true;
        }

        /// <summary>相机：机身 + 按需渲染的 Camera + 轨迹记录器；尺寸固定，不走 Fit。</summary>
        bool UseCamera()
        {
            // 同上：相机机身也不能叠三份（Sp01CameraItem 本身禁止重复挂，机身却会重复拼）。
            if (variants.ContainsKey("camera")) { Activate("camera"); return true; }
            var view = new GameObject("Visual").transform;
            view.SetParent(transform, false);
            Sp01CameraItem.BuildBody(view);
            gameObject.AddComponent<Sp01CameraItem>();
            variants.Add("camera", view);
            Source = "camera";
            return true;
        }

        /// <summary>只让当前 source 的那份外观亮着，其余收起来。</summary>
        void Activate(string source)
        {
            foreach (var pair in variants) pair.Value.gameObject.SetActive(pair.Key == source);
            Source = source;
        }

        /// <summary>目录里标了带骨骼就走骨骼复制；老 source（actor/extra）保持原判据。</summary>
        static bool IsRigged(string source)
        {
            var e = Sp01AssetCatalog.Find(source);
            if (e != null) return e.rigged;
            return source == "actor" || source == "extra";
        }

        static bool TrySpawnExportedActor(string source, out Transform view)
        {
            view = null;
            var lib = Resources.Load<Sp01LegacyLibrary>("Sp01LegacyLibrary");
            var prefab = lib != null ? lib.Find(source == "extra" ? "actorBlue" : "actorRed") : null;
            if (prefab == null) return false;
            var go = Instantiate(prefab, Vector3.zero, Quaternion.identity);
            go.name = "Visual";
            foreach (var sm in go.GetComponentsInChildren<SemanticMarker>(true)) Destroy(sm);
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var p in go.GetComponentsInChildren<Sp01Piece>(true)) Destroy(p);
            view = go.transform;
            return true;
        }

        internal static Transform SourceRoot(string source)
        {
            if (source == "actor" || source == "extra")
                return Sp01Projects.Example ? Sp01EntityRegistry.FindLeadActor() :
                    Sp01EntityRegistry.Stage?.Find("Set_FiveMao/Cast/LinMo");
            // 旧 SC01 预制体：走 Resources 里的引用清单（Sp01LegacyLibrary），不按路径加载。
            if (source.StartsWith("sc01."))
            {
                var lib = Resources.Load<Sp01LegacyLibrary>("Sp01LegacyLibrary");
                var legacy = lib != null ? lib.Find(source.Substring(5)) : null;
                return legacy != null ? legacy.transform : null;
            }
            string name = source switch
            {
                "ground" => "Pavement", "shop" => "A_Store_And_B_Window",
                "bag" => "RainFoodBag", "phone" => "CrackedPhone",
                "umbrella" => "CrookedUmbrella", _ => null
            };
            if (name == null) return null;
            var prefab = Resources.Load<GameObject>("DirectorCases/ConvenienceStore");
            if (!prefab) return null;
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }
    }
}
