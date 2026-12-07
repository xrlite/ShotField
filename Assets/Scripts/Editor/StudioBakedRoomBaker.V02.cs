using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ShotField.Studio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ShotField.EditorTools
{
    /// <summary>
    /// Daylight 烘焙 v02（2026-12-07，格1 B 方案）。
    /// 与 v01  differences：ambient 系数 0.65→1.0；lightmapResolution 12→20、MaxSize 1024→2048；
    /// 全程输出新路径 DaylightV02/，绝不覆盖 v01 的 Room.prefab / EXR / Lightmaps.json。
    /// 源码基于 StudioBakedRoomBaker.cs，只改路径与烘焙参数，不改几何生成逻辑。
    /// </summary>
    public static class StudioBakedRoomBakerV02
    {
        private const string Output = "Assets/Art/Studio/Baked/DaylightV02";
        private const string ResourcesPath = Output + "/Resources/ShotFieldDaylightV02";
        private const string Evidence = "F:/pico/05_验证记录/2026-12/格1_烘焙光照_20261207";
        private static SceneSetup[] _previousSetup;
        private static GameObject _room;
        private static Camera _camera;

        [MenuItem("ShotField/Studio/Bake Daylight Room V02")]
        public static void Bake()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Lightmapping.isRunning)
                throw new InvalidOperationException("Exit Play Mode and wait for the current bake.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty || string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path))
                    throw new InvalidOperationException("Save or close unsaved scenes before baking.");

            _previousSetup = EditorSceneManager.GetSceneManagerSetup();
            Directory.CreateDirectory(ResourcesPath);
            Directory.CreateDirectory(Evidence);
            AssetDatabase.Refresh();
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var theme = StudioThemeDefinition.Get("daylight");
                _room = new GameObject("DaylightRoomV02");
                StudioRoomFactory.Build(theme, _room.transform, shellOnly: true);

                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = theme.Ambient * 1.0f;
                RenderSettings.fog = false;
                _camera = new GameObject("DaylightV02Camera").AddComponent<Camera>();
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = theme.SkyTint;
                _camera.transform.position = new Vector3(-5f, 1.65f, -7f);
                _camera.transform.LookAt(new Vector3(6f, 2f, 9f));
                _camera.fieldOfView = 58f;
                var sun = new GameObject("DaylightV02Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.color = theme.SunColor;
                sun.intensity = theme.SunIntensity;
                sun.shadows = LightShadows.Soft;
                sun.lightmapBakeType = LightmapBakeType.Baked;
                sun.transform.rotation = Quaternion.Euler(theme.SunElevation, theme.SunAzimuth, 0f);
                Capture("before_v02");
                PrepareShell(theme);
                Lightmapping.lightingSettings = new LightingSettings
                {
                    bakedGI = true, realtimeGI = false, lightmapResolution = 20f,
                    lightmapMaxSize = 2048, directionalityMode = LightmapsMode.NonDirectional
                };
                EditorSceneManager.SaveScene(scene, Output + "/RoomBake.unity");
                Lightmapping.bakeCompleted += Finish;
                if (!Lightmapping.BakeAsync()) throw new InvalidOperationException("Unity did not start the bake.");
                Debug.Log("[DaylightBakeV02] Started ambient=1.0 res=20 max=2048");
            }
            catch { Restore(); throw; }
        }

        private static void PrepareShell(StudioThemeDefinition theme)
        {
            var materials = new Dictionary<Material, Material>();
            foreach (var filter in _room.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = Object.Instantiate(filter.sharedMesh);
                var vertices = mesh.vertices;
                var bounds = mesh.bounds;
                mesh.uv = vertices.Select(v => new Vector2(
                    (v.x - bounds.min.x) + (v.z - bounds.min.z), v.y + v.z)).ToArray();
                Unwrapping.GenerateSecondaryUVSet(mesh);
                filter.sharedMesh = SaveAsset(mesh, Output + "/" + filter.name + ".asset");
                var old = renderer.sharedMaterial;
                if (!materials.TryGetValue(old, out var lit))
                {
                    float smoothness = filter.name == "Floor" ? theme.FloorSmoothness : 0.22f;
                    lit = StudioRoomBuilder.Lit(old.GetColor("_BaseColor"), smoothness);
                    lit = SaveAsset(lit, Output + "/DaylightV02_" + materials.Count + ".mat");
                    materials.Add(old, lit);
                }
                renderer.sharedMaterial = lit;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                GameObjectUtility.SetStaticEditorFlags(filter.gameObject, StaticEditorFlags.ContributeGI);
            }
        }

        private static T SaveAsset<T>(T value, string path) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null) { AssetDatabase.CreateAsset(value, path); return value; }
            EditorUtility.CopySerialized(value, existing);
            Object.DestroyImmediate(value);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void Finish()
        {
            try
            {
                var maps = LightmapSettings.lightmaps;
                var renderers = _room.GetComponentsInChildren<MeshRenderer>(true);
                if (maps.Length == 0 || maps.Any(map => map.lightmapColor == null) ||
                    renderers.Any(r => r.lightmapIndex < 0 || r.lightmapIndex >= maps.Length))
                    throw new InvalidOperationException("Bake did not bind every shell renderer.");

                var metadata = new StudioEnvironment.DaylightLightmaps
                {
                    count = maps.Length,
                    indices = renderers.Select(r => r.lightmapIndex).ToArray(),
                    scaleOffsets = renderers.Select(r => r.lightmapScaleOffset).ToArray()
                };
                var report = new List<string>();
                for (int i = 0; i < maps.Length; i++)
                {
                    string source = AssetDatabase.GetAssetPath(maps[i].lightmapColor);
                    string target = ResourcesPath + "/Color" + i + Path.GetExtension(source);
                    File.Copy(source, target, true);
                    if (File.Exists(target)) AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
                    if (AssetImporter.GetAtPath(target) is TextureImporter importer)
                    {
                        importer.textureType = TextureImporterType.Lightmap;
                        importer.SaveAndReimport();
                    }
                    report.Add(target + " " + new FileInfo(target).Length + " bytes");
                }
                var prefab = PrefabUtility.SaveAsPrefabAsset(_room, ResourcesPath + "/Room.prefab");
                if (prefab == null) throw new InvalidOperationException("Could not save V02 prefab.");
                Capture("after_v02");
                var mats = renderers.Select(r => r.sharedMaterial).Distinct().ToArray();
                report.Add("litMats=" + mats.Count(m => m.shader.name == "Universal Render Pipeline/Lit"));
                report.Add("unlitMats=" + mats.Count(m => m.shader.name == "Universal Render Pipeline/Unlit"));
                report.Add("ambient=1.0 lightmapResolution=20 maxSize=2048");
                File.WriteAllLines(Path.Combine(Evidence, "lightmaps_v02.txt"), report);
                File.WriteAllText(ResourcesPath + "/Lightmaps.json", JsonUtility.ToJson(metadata, true));
                AssetDatabase.Refresh();
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
                Debug.Log("[DaylightBakeV02] Completed");
            }
            finally { Restore(); }
        }

        private static void Capture(string phase)
        {
            var target = RenderTexture.GetTemporary(1600, 900, 24);
            var previous = RenderTexture.active;
            var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            try
            {
                _camera.targetTexture = target;
                _camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                File.WriteAllBytes(Path.Combine(Evidence, "Daylight_" + phase + ".png"), image.EncodeToPNG());
            }
            finally
            {
                _camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }

        private static void Restore()
        {
            Lightmapping.bakeCompleted -= Finish;
            if (_previousSetup != null) EditorSceneManager.RestoreSceneManagerSetup(_previousSetup);
            _previousSetup = null;
        }
    }
}
