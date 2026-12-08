using System.IO;
using ByteDance.PICO.SpatialAdapter;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// SP01_MVP 场景生成器：一个 Stage 容器 + 白模展柜 + 一张 WorldSpace SpatialUI 面板 + 唯一 SpatialCamera。
/// 光照全部离线烘在 base map 里（见 SpatialMvpBake），场景内 0 个 Light。
/// 只新建/覆盖本脚本自己的产物，不动 SC01_Main。
/// </summary>
public static class SpatialMvpBuilder
{
    const string ScenePath = "Assets/Scenes/SP01_MVP.unity";

    [MenuItem("ShotField/Spatial/Build SP01 MVP Scene")]
    public static void BuildMvpScene()
    {
        Directory.CreateDirectory(SpatialMvpBake.ArtDir);
        var mBackdrop = SpatialMvpBake.Mat("M_Backdrop", SpatialMvpBake.Tex("T_Backdrop", SpatialMvpBake.Backdrop));
        var mFloor = SpatialMvpBake.Mat("M_Floor", SpatialMvpBake.Tex("T_Floor", SpatialMvpBake.FloorBake));
        var mFront = SpatialMvpBake.Mat("M_CaseFront", SpatialMvpBake.Tex("T_CaseFront", (u, v) => SpatialMvpBake.Shade(u, v, 0.30f)));
        var mSide = SpatialMvpBake.Mat("M_CaseSide", SpatialMvpBake.Tex("T_CaseSide", (u, v) => SpatialMvpBake.Shade(u, v, 0.22f)));
        var mTop = SpatialMvpBake.Mat("M_CaseTop", SpatialMvpBake.Tex("T_CaseTop", (u, v) => SpatialMvpBake.Shade(u, v, 0.62f)));
        var mBack = SpatialMvpBake.Mat("M_CaseBack", SpatialMvpBake.Tex("T_CaseBack", (u, v) => SpatialMvpBake.Shade(u, v, 0.14f)));
        var mExhibit = SpatialMvpBake.Mat("M_Exhibit", SpatialMvpBake.Tex("T_Exhibit", (u, v) => SpatialMvpBake.Shade(u, v, 0.62f, true)));

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Color.black;

        var stage = new GameObject("Stage").transform;
        Quad("Backdrop", stage, new Vector3(0f, 0.06f, 0.18f), Vector3.zero, 1.10f, 0.62f, mBackdrop);
        Quad("Floor", stage, new Vector3(0f, -0.24f, -0.02f), new Vector3(90f, 0f, 0f), 1.10f, 0.70f, mFloor);
        Quad("FloorPool", stage, new Vector3(0f, -0.238f, -0.05f), new Vector3(90f, 0f, 0f), 0.70f, 0.46f, mFloor);
        BuildCase("PlinthCase", stage, new Vector3(0f, -0.02f, -0.05f), new Vector3(0.34f, 0.18f, 0.24f),
            mFront, mSide, mTop, mBack);
        BuildCase("Exhibit", stage, new Vector3(0f, 0.12f, -0.05f), new Vector3(0.10f, 0.10f, 0.10f),
            mExhibit, mExhibit, mExhibit, mExhibit);
        BuildPanel(stage);

        var runtime = new GameObject("SpatialAdapter").AddComponent<SpatialAdapterRuntime>();
        runtime.EnableSpatialAdapter = true;
        runtime.autoCreateSpatialCamera = false;
        runtime.disableUnlitTonemapping = true;

        // Spatial 场景必须自己带一个真实 Camera 出图；SpatialCamera 只是空间窗口体积描述，不是渲染相机。
        var eye = new GameObject("MainCamera", typeof(Camera)).GetComponent<Camera>();
        eye.tag = "MainCamera";
        eye.clearFlags = CameraClearFlags.SolidColor;
        eye.backgroundColor = new Color(0.043f, 0.038f, 0.034f, 1f);
        eye.nearClipPlane = 0.02f;
        eye.farClipPlane = 20f;
        eye.fieldOfView = 55f;
        eye.transform.position = new Vector3(0f, 0.06f, -0.62f);
        eye.transform.rotation = Quaternion.identity;

        var cam = new GameObject("SpatialCamera").AddComponent<SpatialCamera>();
        var config = Resources.Load<SpatialCameraConfiguration>("Default Spatial Camera Configuration");
        if (config != null) cam.OutputConfiguration = config;
        cam.OpenWindowOnLoad = true;
        FitCamera(cam, stage);

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();

        int lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include).Length;
        var canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
        Debug.Log("[SP01] saved=" + saved + " path=" + ScenePath + " lights=" + lights
            + " canvases=" + canvases.Length
            + " renderMode=" + (canvases.Length > 0 ? canvases[0].renderMode.ToString() : "none")
            + " config=" + (config != null ? config.name : "null")
            + " dimensions=" + cam.Dimensions + " pos=" + cam.transform.position);
    }

    static void BuildCase(string name, Transform parent, Vector3 c, Vector3 s,
        Material front, Material side, Material top, Material back)
    {
        var root = new GameObject(name).transform;
        root.SetParent(parent, false);
        float hx = s.x * 0.5f, hy = s.y * 0.5f, hz = s.z * 0.5f;
        Quad("Front", root, c + new Vector3(0f, 0f, -hz), Vector3.zero, s.x, s.y, front);
        Quad("Back", root, c + new Vector3(0f, 0f, hz), new Vector3(0f, 180f, 0f), s.x, s.y, back);
        Quad("Left", root, c + new Vector3(-hx, 0f, 0f), new Vector3(0f, 90f, 0f), s.z, s.y, side);
        Quad("Right", root, c + new Vector3(hx, 0f, 0f), new Vector3(0f, -90f, 0f), s.z, s.y, side);
        Quad("Top", root, c + new Vector3(0f, hy, 0f), new Vector3(90f, 0f, 0f), s.x, s.z, top);
        Quad("Bottom", root, c + new Vector3(0f, -hy, 0f), new Vector3(-90f, 0f, 0f), s.x, s.z, back);
    }

    static void BuildPanel(Transform parent)
    {
        var go = new GameObject("SpatialPanel", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0.285f, 0.16f);
        go.transform.localEulerAngles = Vector3.zero;
        go.transform.localScale = Vector3.one * 0.001f;
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        go.GetComponent<RectTransform>().sizeDelta = new Vector2(440f, 170f);

        var bg = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bg.transform.SetParent(go.transform, false);
        var bgRt = bg.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero; bgRt.offsetMax = Vector2.zero;
        bg.GetComponent<Image>().color = new Color(0.078f, 0.063f, 0.055f, 0.88f);

        Label("Title", go.transform, "镜场 SHOTFIELD", 32, new Vector2(0f, 22f));
        Label("Sub", go.transform, "SP01 MVP · SpatialAdapter 单栈", 19, new Vector2(0f, -22f));
    }

    static void Label(string name, Transform parent, string content, int size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(420f, 60f);
        rt.anchoredPosition = pos;
        var t = go.GetComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text = content; t.fontSize = size; t.alignment = TextAnchor.MiddleCenter;
        t.color = new Color32(0xED, 0xE3, 0xD2, 0xFF);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
    }

    static void FitCamera(SpatialCamera cam, Transform stage)
    {
        var renderers = stage.GetComponentsInChildren<Renderer>(false);
        var dims = new Vector3(1.5f, 1.5f, 1.5f);
        cam.transform.position = Vector3.zero;
        if (renderers.Length > 0)
        {
            var b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            float edge = Mathf.Min(Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) + 0.2f, 25f);
            dims = new Vector3(edge, edge, edge);
            cam.transform.position = b.center;
        }
        cam.transform.rotation = Quaternion.identity;
        cam.transform.localScale = Vector3.one;
        var so = new SerializedObject(cam);
        so.FindProperty("Dimensions").vector3Value = dims;
        so.ApplyModifiedProperties();
    }

    static GameObject Quad(string name, Transform parent, Vector3 pos, Vector3 euler, float w, float h, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = new Vector3(w, h, 1f);
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }
}
