using System.Globalization;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;
using Production = ShotField.SP01.V5.V5ProductionAspectAndDeliver;
using Kit = ShotField.SP01.V5.V5SpatialKit;
using Phase = UnityEngine.InputSystem.TouchPhase;

namespace ShotField.SP01
{
    public sealed partial class Sp01EditDesk
    {
        const float Width = .736f, Height = .414f;
        static readonly string[] Formats = { "16:9", "9:16", "2.39:1", "1:1", "4:3" };
        static readonly float[] Ratios = { 16f / 9, 9f / 16, 2.39f, 1f, 4f / 3 };
        readonly Transform[] corners = new Transform[4], guides = new Transform[8], views = new Transform[3];
        readonly Texture2D[] sectors = new Texture2D[3];
        Transform studio, monitor, panorama, output, guideRoot, image, indicator;
        Texture2D flat;
        TextMeshPro heading, ratioText, timeText, previewLabel, playLabel;
        bool framing, spatial, draggingFrame;
        Vector2 initialCorner, initialTouch;
        float ratio;
        int format, activeGrip;
        int frameRenderStart, frameTenth = -1;
        float frameDuration;

        static Transform FrameFace(string name, Transform parent, Vector2 size, Color color, float z, float radius = -1f)
        {
            // 设备端必须走预导出底板（SpawnBlock/SpawnUiPlate）：运行时网格直挂材质会被后端判为
            // INVALID_OBJECT 并显示成棋盘格（v121 实测构图底板整片棋盘格 + 51 条错误）。
            return radius >= 0f ? Sp01RailGfx.Plate(name, parent, size, color, z, radius)
                : Sp01RailGfx.Quad(name, parent, size, color, z);
        }

        void BuildFraming()
        {
            studio = Child(m_Root, "Framing", Vector3.zero);
            monitor = Child(studio, "Monitor", new Vector3(0, .054f, 0));
            FrameFace("Backing", monitor, new Vector2(.826f, .488f), DeskWindowColor, .008f, 25);
            image = FrameFace("Live", monitor, new Vector2(Width, Height), kSlot, -.002f);
            guideRoot = Child(monitor, "Crop", Vector3.zero);
            var gold = new Color32(10, 132, 255, 255);
            var guideGray = new Color32(190, 190, 200, 255);
            for (int i = 0; i < guides.Length; i++)
                guides[i] = FrameFace("Guide" + i, guideRoot, Vector2.one,
                    i < 4 ? gold : guideGray, -.012f);

            for (int i = 0; i < corners.Length; i++)
            {
                int index = i;
                var grip = Child(guideRoot, "FrameGrip" + i, Vector3.zero);
                corners[i] = grip;
                grip.gameObject.AddComponent<Sp01Piece>().pieceId = "ACT_DESK_FRAME_GRIP" + i;
                var drag = grip.gameObject.AddComponent<Sp01ControlDrag>();
                drag.Bind(monitor, (phase, p) => DragCorner(index, phase, p));
                if (Application.isMobilePlatform)
                {
                    // Spatial Input targets a registered mesh. Keep the two luminous strokes in front of it.
                    Sp01RailGfx.SpawnPad(grip, "Hit_FrameGrip" + i, new Vector2(.058f, .058f), DeskWindowColor);
                }
                if (!grip.GetComponentInChildren<Collider>())
                    grip.gameObject.AddComponent<BoxCollider>().size = new Vector3(.058f, .058f, .010f);
                Vector2 sign = Sign(i);
                FrameFace("Horizontal", grip, new Vector2(.031f,.006f), gold, -.005f)
                    .localPosition = new Vector3(-sign.x * .0125f, 0, -.005f);
                FrameFace("Vertical", grip, new Vector2(.006f,.031f), gold, -.005f)
                    .localPosition = new Vector3(0, -sign.y * .0125f, -.005f);
            }

            panorama = Child(studio, "SingleEye180", new Vector3(0, .052f, 0));
            for (int i = 0; i < 3; i++)
            {
                int side = i - 1;
                var face = Child(panorama, "Sector" + i, new Vector3(side * .261f, 0, side == 0 ? 0 : -.072f));
                face.localRotation = Quaternion.Euler(0, side * 30f, 0);
                FrameFace("Backing", face, new Vector2(.272f, .340f), DeskWindowColor, .008f, 20);
                views[i] = FrameFace("View", face, new Vector2(.264f, .264f), kSlot, -.002f);
                views[i].localPosition = new Vector3(0, .024f, -.002f);
                Caption(face, "Yaw", new[] { "左 60°", "正前方", "右 60°" }[i], .25f, 0, -.136f);
            }

            Transform Key(Transform row, string cmd, string label, float x, float y, float w, bool primary = false) =>
                Kit.AddChip(row, cmd, new Vector3(x, y, -.006f), new Vector2(w, .059f), label,
                    cmd.StartsWith("ACT_") ? cmd : "ACT_DESK_FRAME_" + cmd, primary, false, 27);

            FrameFace("HeadingPlate", studio, new Vector2(.60f, .059f), DeskWindowColor, .006f, 24)
                .localPosition = new Vector3(0, .332f, .006f);
            heading = Caption(studio, "Heading", "", .60f, 0, .332f);
            heading.color = SpatialUiKit.TextPrimary;
            Key(studio, "EDIT", "时间轴", -.378f, .332f, .122f);
            Key(studio, "ACT_DESK_CLOSE", "收起", .378f, .332f, .122f);
            var row = Child(studio, "FormatRing", new Vector3(0, -.239f, -.018f));
            FrameFace("RingPlate", row, new Vector2(.79f, .077f), DeskWindowColor, .005f, 36);
            FrameFace("SelectedFormat", row, new Vector2(.185f, .056f),
                new Color32(10, 132, 255, 255), 0, 28).localPosition = Vector3.left * .202f;
            Key(row, "PREV", "<", -.340f, 0, .064f);
            ratioText = Caption(row, "Format", "", .19f, -.202f, 0);
            if (ratioText) ratioText.color = new Color32(245, 245, 247, 255);
            Key(row, "NEXT", ">", -.063f, 0, .064f);
            Key(row, "CUSTOM", "粘贴尺寸", .072f, 0, .160f);
            previewLabel = Kit.LabelOf(Key(row, "180", "180° 空间", .264f, 0, .184f));
            var bar = Child(studio, "Transport", new Vector3(0, -.331f, -.030f));
            FrameFace("TransportPlate", bar, new Vector2(.79f, .078f), DeskWindowColor, .005f, 24);
            playLabel = Kit.LabelOf(Key(bar, "ACT_DESK_PLAY", "播放", -.309f, 0, .122f, true));
            var scrub = Key(bar, "SCRUB", "", -.043f, 0, .375f);
            scrub.gameObject.AddComponent<Sp01ControlDrag>().Bind(scrub, Scrub);
            indicator = FrameFace("Cursor", scrub, new Vector2(.005f, .046f), gold, -.012f);
            timeText = Caption(bar, "Timecode", "", .22f, .268f, 0);
            output = Child(studio, "OutputWing", new Vector3(.566f, .02f, -.084f));
            output.localRotation = Quaternion.Euler(0, 26, 0);
            FrameFace("Plate", output, new Vector2(.21f, .535f), DeskWindowColor, .006f, 25);
            Caption(output, "Head", "出片", .17f, 0, .227f);
            Key(output, "ACT_PUSH_B", "B 机推镜", 0, .160f, .173f);
            Key(output, "ACT_RENDER_B", "存 B 出片", 0, .087f, .173f, true);
            Key(output, "ACT_FILM_REVIEW", "回放成片", 0, .014f, .173f);
            Key(output, "ACT_V5_ACT_NOTE", "粘贴场记", 0, -.082f, .173f);
            Key(output, "ACT_V5_ACT_DELIVER", "混合交接", 0, -.155f, .173f);
            Key(output, "ACT_V5_ACT_ANIM", "导出动作", 0, -.228f, .173f);
            SetLayer(studio, kUiLayer);
            if (Application.isMobilePlatform)
                Debug.Log($"[SP01FRAME] syncedFaces={studio.GetComponentsInChildren<Sp01DeviceMesh>(true).Length} labels={studio.GetComponentsInChildren<Sp01NativeLabel>(true).Length}");
        }

        static TextMeshPro Caption(Transform parent, string name, string value, float width, float x, float y)
            => Kit.LabelOf(Kit.AddLabel(parent, name, value, width, .052f, 22f, Kit.TextSoft,
                TextAlignmentOptions.Center, x, y));

        void SetFraming(bool enabled)
        {
            if (enabled)
            {
                // Do not briefly activate a hidden timeline while creating the framing monitor.
                m_Content.gameObject.SetActive(false);
                m_Root.gameObject.SetActive(true);
                frameRenderStart = PreviewRenderCount;
                frameTenth = -1;
                bool cold = !studio;
                if (!studio) BuildFraming();
                Production.LoadProject();
                spatial = false;
                m_DeviceEnsured = false;
                Debug.Log($"[SP01FRAME] open cold={cold} renders={PreviewRenderCount}");
            }
            else if (framing) Debug.Log($"[SP01FRAME] close renders={PreviewRenderCount - frameRenderStart} head={Sp01Session.Playhead:F2}");
            framing = enabled;
            studio.gameObject.SetActive(enabled);
            m_Content.gameObject.SetActive(!enabled);
            if (enabled) UpdateFrame();
            else draggingFrame = false;
        }

        string FrameCommand(string command)
        {
            if (Sp01ToolRail.Recording || Sp01ExportBridge.FilmBusy) return "停机后再调整构图";
            if (command == "ACT_DESK_FRAME")
            {
                if (!m_Built) Build();
                m_Open = true;
                SetFraming(true);
                SyncRail();
                return "剪辑台 · 拖动四角调整画幅";
            }
            if (!framing) return "请先打开构图台";
            if (command == "ACT_DESK_FRAME_EDIT") { SetFraming(false); Refresh(); return "剪辑台 · 时间轴"; }
            if (command == "ACT_DESK_FRAME_180" || command == "ACT_DESK_FRAME_FLAT")
            {
                spatial = !spatial && command.EndsWith("_180");
                return UpdateFrame();
            }
            if (command == "ACT_DESK_FRAME_CUSTOM") return CommitFrame(GUIUtility.systemCopyBuffer);
            if (command == "ACT_DESK_FRAME_NEXT" || command == "ACT_DESK_FRAME_PREV")
            {
                int next = format < 0 ? 0 : (format + (command.EndsWith("_NEXT") ? 1 : -1) + Formats.Length) % Formats.Length;
                return CommitFrame(Formats[next]);
            }
            return "拖动四角调整画幅";
        }

        string CommitFrame(string value)
        {
            string result;
            try { result = Production.SetFormat(value); }
            catch (System.Exception) { result = "画幅未保存，请检查存储空间"; }
            spatial = false;
            UpdateFrame();
            if (!result.StartsWith("画幅 ")) heading.text = result;
            return result;
        }

        string UpdateFrame()
        {
            monitor.gameObject.SetActive(!spatial);
            panorama.gameObject.SetActive(spatial);
            output.gameObject.SetActive(!spatial);
            previewLabel.text = spatial ? "返回平面" : "180° 空间";
            ratio = Production.Aspect;
            format = System.Array.FindIndex(Ratios, r => Mathf.Abs(r - ratio) < .0001f);
            ratioText.text = format < 0 ? $"{ratio:0.###} : 1" : Formats[format];
            heading.text = spatial ? "180° 单目构图  ·  三视区预览，不输出全景" : $"构图  /  {Production.Format}   ·   拖动四角";
            if (!spatial) LayoutGuides();
            InvalidatePreview();
            return heading.text;
        }

        static Vector2 Sign(int index) => new Vector2(index % 2 == 0 ? -1 : 1, index < 2 ? -1 : 1);
        Vector2 FrameSize => new Vector2(Mathf.Min(Width, Height * ratio), Mathf.Min(Height, Width / ratio));

        void LayoutGuides()
        {
            Vector2 size = FrameSize;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 p = Vector2.Scale(Sign(i), Vector2.Max(size, Vector2.one * .068f)) * .5f;
                corners[i].localPosition = new Vector3(p.x, p.y, -.018f);
            }
            for (int i = 0; i < guides.Length; i++)
            {
                bool vertical = i % 4 < 2;
                float offset = (i % 2 == 0 ? -1 : 1) * (i < 4 ? .5f : 1f / 6);
                float stroke = i < 4 ? .0026f : .0012f;
                var guide = guides[i];
                guide.localPosition = new Vector3(vertical ? offset * size.x : 0, vertical ? 0 : offset * size.y, -.012f);
                Sp01RailGfx.Resize(guide, vertical ? new Vector2(stroke, size.y) : new Vector2(size.x, stroke));
            }
        }

        void DragCorner(int index, Phase phase, Vector3 pos)
        {
            if (phase == Phase.Began)
            {
                draggingFrame = true;
                activeGrip = index;
                initialTouch = pos;
                initialCorner = FrameSize * .5f;
                return;
            }
            if (!draggingFrame || activeGrip != index) return;
            if (phase == Phase.Canceled)
            {
                draggingFrame = false;
                if (framing && studio && studio.gameObject.activeInHierarchy) UpdateFrame();
                return;
            }
            Vector2 v = initialCorner + Vector2.Scale((Vector2)pos - initialTouch, Sign(index));
            if (((Vector2)pos - initialTouch).sqrMagnitude > .003f * .003f)
            {
                ratio = Mathf.Clamp(Mathf.Max(.015f, v.x) / Mathf.Max(.015f, v.y), .1f, 10f);
                ratioText.text = $"{ratio:0.###} : 1";
                heading.text = "松手应用画幅";
                LayoutGuides();
            }
            else if (!Mathf.Approximately(ratio, Production.Aspect)) UpdateFrame();
            if (phase != Phase.Ended) return;
            draggingFrame = false;
            if (Mathf.Abs(Production.Aspect - ratio) < .0001f) UpdateFrame();
            else CommitFrame(ratio.ToString("0.######", CultureInfo.InvariantCulture) + ":1");
        }

        float savedTime;
        void Scrub(Phase phase, Vector3 pos)
        {
            if (phase == Phase.Began) savedTime = Sp01Session.Playhead;
            Sp01Session.Playing = false;
            Sp01Session.Playhead = phase == Phase.Canceled ? savedTime :
                Mathf.Clamp01(pos.x / .375f + .5f) * Sp01Session.Duration;
            Seek();
        }

        void TickFrame(float progress)
        {
            var cursor = new Vector3((progress - .5f) * .375f, 0, -.012f);
            if (indicator.localPosition != cursor) indicator.localPosition = cursor;
            playLabel.text = Sp01Session.Playing ? "暂停" : "播放";
            int tenth = Mathf.RoundToInt(Sp01Session.Playhead * 10f);
            if (tenth != frameTenth || frameDuration != Sp01Session.Duration)
            {
                frameTenth = tenth;
                frameDuration = Sp01Session.Duration;
                timeText.text = $"{Sp01Session.Timecode()} / {frameDuration:F1}s";
            }
            if (!draggingFrame && !Mathf.Approximately(ratio, Production.Aspect)) UpdateFrame();
            // Narrower crops move only the guides. Keep the same full-width reference.
            float outer = spatial ? 1f : Mathf.Max(ratio, Width / Height);
            if (!PreviewDue(outer)) return;
            if (spatial)
            {
                for (int i = 0; i < views.Length; i++)
                {
                    int edge = Application.isMobilePlatform ? 256 : 480;
                    if (!sectors[i]) sectors[i] = new Texture2D(edge, edge, TextureFormat.RGBA32, false);
                    if (SnapInto(sectors[i], 1f, i)) ShowView(views[i], sectors[i]);
                }
                return;
            }
            Sp01RailGfx.Resize(image, new Vector2(Width, Width / outer));
            var pixels = PreviewBuffer(ref flat, Application.isMobilePlatform ? 640 : 1280,
                Application.isMobilePlatform ? 360 : 720);
            if (SnapInto(pixels, outer)) ShowView(image, pixels);
        }

        static void ShowView(Transform view, Texture2D pixels)
        {
            if (Application.isMobilePlatform) Sp01DeviceStill.EnsureWorld(view, view.localScale, pixels);
            else Apply(view, pixels);
        }

        void OnDestroy()
        {
            if (flat) Destroy(flat);
            if (m_MotionTex) Destroy(m_MotionTex);
            foreach (var texture in sectors) if (texture) Destroy(texture);
            if (m_PreviewTex) Destroy(m_PreviewTex);
        }
    }
}
