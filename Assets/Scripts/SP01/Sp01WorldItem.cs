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
            if (!Actor && V5.V5OutdoorKit.Contains(source))
            {
                if (!variants.ContainsKey(source)) variants.Add(source, V5.V5OutdoorKit.Attach(gameObject, source));
                Activate(source);
                return true;
            }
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
            Activate(source);
            return true;
        }

        string loading;
        bool UseGlb(string path)
        {
            if (loading == path) return true;
            if (variants.ContainsKey(path)) { Activate(path); return true; }
            if (!System.IO.File.Exists(path)) return false;
            var view = new GameObject("Visual").transform;
            view.SetParent(transform, false);
            loading = path;
            bool replacing = !string.IsNullOrEmpty(Source);
            if (!replacing) Source = path;
            var project = Sp01Root.SaveDirOverride;
            var e = Sp01AssetCatalog.FindBySource(path);
            float h = e != null && e.sandboxHeight > 0f ? e.sandboxHeight : .18f;
            void Failed(System.Exception error)
            {
                if (view) view.gameObject.SetActive(false);
                if (!this || loading != path) return;
                loading = null;
                GetComponent<V5.V5CharacterSwapper>()?.Failed(path);
                Debug.LogWarning("[SP01] GLB 未切换 " + error.GetType().Name);
            }
            try
            {
                ShotField.RuntimeUI.RuntimeGltfImporter.ImportAsync(path, view, Vector3.zero, model =>
                {
                    if (!this || !view || loading != path || project != Sp01Root.SaveDirOverride ||
                        (replacing && Actor && V5.V5CharacterSwapper.Locked(Id)))
                    {
                        if (model) model.SetActive(false);
                        Failed(new System.OperationCanceledException());
                        return;
                    }
                    model.name = "Glb";
                    ShotField.RuntimeUI.RuntimeGltfImporter.SnapToParentOrigin(model);
                    variants[path] = view;
                    Activate(path);
                    if (!Actor)
                    {
                        Sp01WorldPlacement.Land(this, FindObjectsByType<Sp01WorldItem>());
                        Sp01WorldPlacement.ClampToTable(this);
                    }
                }, Failed, h, "sp01_lib");
                return loading == path || variants.ContainsKey(path);
            }
            catch (System.Exception ex) { Failed(ex); return false; }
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
            loading = null;
            foreach (var pair in variants) pair.Value.gameObject.SetActive(pair.Key == source);
            Source = source;
            if (Actor) V5.V5CharacterSwapper.Bind(transform, Id).Rebind(source);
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
