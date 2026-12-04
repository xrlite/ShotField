#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UObj = UnityEngine.Object;

namespace ShotField.EditorTools
{
    public static partial class FiveMaoSetBuilder
    {
        public const string ScenePath = "Assets/Scenes/Previs/FiveMaoNight.unity";
        internal const string ArtFolder = "Assets/Scenes/Previs/FiveMao";
        private static Transform root;
        internal static readonly Vector3 Scratch = new(1.10f, 1.40f, 0.008f);
        internal static readonly Vector3 Lamp = new(3.5f, 0f, -5.7f);
        internal static readonly Vector3 Phone = new(2.45f, 1.03f, 0.47f);

        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Exit Play Mode first.";
            var current = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (current.isDirty) return "Save current scene explicitly before opening FiveMaoNight.";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null) return "FiveMaoNight already exists.";
            if (AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Characters/Biped_Humanoid.fbx") == null)
                return "Biped_Humanoid.fbx is missing.";
            Folder("Assets/Scenes", "Previs");
            Folder("Assets/Scenes/Previs", "FiveMao");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            root = new GameObject("FiveMao_Night_Set").transform;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.22f, .29f, .35f);
            BuildArchitecture();
            BuildDressing();
            BuildActors();
            FiveMaoCut.CreateCameras(root);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = root.gameObject;
            return $"saved={saved}; scene={scene.path}; children={root.GetComponentsInChildren<Transform>(true).Length}; dirty={scene.isDirty}";
        }

        private static void Folder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        internal static Material Surface(string name, string hex, float smooth = .28f, float metal = 0f, float emission = 0f)
        {
            string path = ArtFolder + "/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new System.InvalidOperationException("URP Lit not found.");
            ColorUtility.TryParseHtmlString("#" + hex, out var tone);
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", tone);
            mat.SetFloat("_Smoothness", smooth);
            mat.SetFloat("_Metallic", metal);
            if (emission > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", tone.linear * emission);
            }
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        internal static Transform Group(string name, Transform parent = null)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent != null ? parent : root, false);
            return t;
        }

        internal static Transform Shape(string name, PrimitiveType kind, Vector3 p, Vector3 s, Material m, Transform parent = null)
        {
            var g = GameObject.CreatePrimitive(kind);
            g.name = name;
            g.transform.SetParent(parent != null ? parent : root, false);
            g.transform.localPosition = p;
            g.transform.localScale = s;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g.transform;
        }

        internal static Transform Box(string name, Vector3 p, Vector3 s, Material m, Transform parent = null) =>
            Shape(name, PrimitiveType.Cube, p, s, m, parent);

        internal static Transform Bar(string name, Vector3 a, Vector3 b, float thickness, Material m, Transform parent = null)
        {
            var stem = Shape(name, PrimitiveType.Cylinder, (a + b) * .5f,
                new Vector3(thickness, (b - a).magnitude * .5f, thickness), m, parent);
            stem.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            return stem;
        }

        internal static void Label(string name, string value, Vector3 p, Vector3 facing, float size, Color tone, Transform parent = null)
        {
            var t = Group(name, parent);
            t.localPosition = p;
            t.localRotation = Quaternion.LookRotation(facing);
            var text = t.gameObject.AddComponent<TextMesh>();
            text.text = value;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 96;
            text.characterSize = size * .18f;
            text.color = tone;
            var f = AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
            if (f != null) { text.font = f; t.GetComponent<MeshRenderer>().sharedMaterial = f.material; }
        }

        private static void BuildArchitecture()
        {
            var room = Group("A_Store_And_B_Window");
            var street = Group("C_Wet_Crossing");
            var plaster = Surface("WarmGreyPlaster", "888982");
            var frame = Surface("AnodizedFrames", "222B30", .46f, .35f);
            var tile = Surface("Terrazzo", "78837F", .52f);
            var road = Surface("WetAsphalt", "263541", .81f, .12f);
            var walkway = Surface("Pavement", "566565", .55f);
            var stripe = Surface("CrosswalkPaint", "B7BBB0", .47f);
            var white = Surface("WhiteTube", "CEDCE5", .25f, 0f, 2.3f);
            var amber = Surface("AmberLamp", "FFB970", .32f, 0f, 4f);
            Box("Store floor", new(0,-.08f,2), new(11.8f,.16f,4), tile,room);
            Box("Wet road", new(0,-.19f,-3), new(12,.17f,6), road,street);
            Box("Pavement", new(0,-.05f,-.63f), new(12,.14f,1.26f), walkway,street);
            Box("Back wall", new(0,1.55f,3.98f), new(12,3.10f,.16f), plaster,room);
            Box("Left return", new(-5.92f,1.55f,2), new(.16f,3.10f,4), plaster,room);
            Box("Right return", new(5.92f,1.55f,2), new(.16f,3.10f,4), plaster,room);
            Box("Ceiling", new(0,3.19f,2), new(12,.18f,4), plaster,room);
            Box("Awning", new(0,2.82f,-.75f), new(12,.13f,1.5f), frame,street);
            Box("Window header", new(2.25f,2.73f,0), new(3.50f,.27f,.12f), frame,room);
            Box("Window sill", new(2.25f,.30f,0), new(3.50f,.14f,.15f), frame,room);
            foreach (float x in new[]{-1.00f,-.91f,.50f,4.00f})
                Box("Glazing mullion", new(x,1.46f,0), new(.055f,2.42f,.11f), frame,room);
            Box("Left frontage", new(-3.5f,1.48f,0), new(4.8f,2.95f,.16f), plaster,room);
            Box("Right frontage", new(5,1.48f,0), new(2,2.95f,.16f), plaster,room);
            Box("Door lintel", new(-.22f,2.57f,0), new(1.44f,.18f,.13f), frame,room);
            Box("Shop fascia", new(.85f,2.66f,-.18f), new(4.25f,.30f,.08f), Surface("SignTrim","374D4C"), street);
            Label("24 hour sign","24H  /  CORNER MARKET",new(.85f,2.66f,-.228f),Vector3.forward,.070f,new Color(.92f,.92f,.76f),street);
            BuildGlazing(room);
            Box("Crosswalk foundation", new(.10f,-.093f,-3.40f), new(3.3f,.016f,3.95f), road,street);
            for (int i=0; i<7; i++) Box("Crosswalk bar " + i, new(.1f,-.081f,-1.70f-i*.49f), new(3.15f,.014f,.18f),stripe,street);
            Bar("Streetlamp pole", Lamp, Lamp+Vector3.up*2.95f, .085f,frame,street);
            Bar("Streetlamp arm", Lamp+Vector3.up*2.92f,Lamp+new Vector3(-.47f,2.92f,0),.075f,frame,street);
            Box("Streetlamp lantern", Lamp+new Vector3(-.47f,2.87f,0), new(.30f,.075f,.24f),amber,street);
            Box("A top strip", new(-2.7f,2.96f,2.04f), new(2.8f,.065f,.15f),white,room);
            Box("Entry top strip", new(-.15f,2.92f,.69f), new(1.55f,.055f,.11f),white,room);
            LightAt("A fluorescent",new(-2.8f,2.87f,2.04f),new(-2.4f,.8f,2f),6500,3.2f,5.5f,LightType.Point);
            LightAt("Window spill",new(2.80f,2.71f,1.75f),new(2.3f,1.2f,.7f),5800,1.85f,6,LightType.Point);
            LightAt("Streetlamp pool", Lamp+new Vector3(-.47f,2.77f,0),Lamp+new Vector3(-.58f,0,.25f),3200,7.5f,7.8f,LightType.Spot);
            LightAt("Road fill",new(-2.7f,3,-4.1f),Vector3.zero,6900,2.0f,9,LightType.Point);
            LightAt("Porch spill",new(.10f,2.6f,-.72f),Vector3.zero,5100,2.4f,5,LightType.Point);
            LightAt("Till warm edge",new(-2.6f,1.38f,2.8f),new(-2.4f,.8f,2.7f),3000,.85f,2.8f,LightType.Point);
        }

        internal static Light LightAt(string name, Vector3 p, Vector3 look, float kelvin, float intensity, float range, LightType type)
        {
            var t = Group(name, GroupOrGetLights());
            t.position = p;
            if (look != p) t.LookAt(look);
            var l = t.gameObject.AddComponent<Light>();
            l.type=type; l.useColorTemperature=true; l.colorTemperature=kelvin;
            l.intensity=intensity; l.range=range; l.spotAngle=83; l.innerSpotAngle=39;
            l.shadows=type==LightType.Spot ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        private static Transform GroupOrGetLights()
        {
            var lights = root.Find("Lighting");
            return lights != null ? lights : Group("Lighting");
        }
    }
}
#endif
