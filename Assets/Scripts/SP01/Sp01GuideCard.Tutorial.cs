using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    public sealed partial class Sp01GuideCard
    {
        bool seenWorld, seenActor, seenCam, savedTake;

        void BuildHeader()
        {
            lesson = Sp01Projects.Tutorial;
            lessonStep = 0;
            Button(panel, "home", "保存并返回首页", lesson ? -0.18f : 0f, 0.04f, 0.34f);
            if (!lesson) return;
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            savedTake = rig && (rig.LoadShot("A")?.actorTake != null || rig.LoadShot("B")?.actorTake != null);
            if (savedTake) lessonStep = 2;
            Sp01RailGfx.Plate("Lesson", panel, new Vector2(0.84f, 0.072f), SpatialUiKit.Window, 0.015f, SpatialUiKit.CornerWindow)
                .localPosition = new Vector3(0f, -0.046f, 0.015f);
            lessonCaption = Text(panel, "① 选世界，或说一句想法", -0.046f, 0.80f, Sp01RailGfx.Role.Caption);
            Button(panel, "stepnext", "下一步", 0.11f, 0.04f, 0.16f);
            Button(panel, "skip", "跳过", 0.29f, 0.04f, 0.14f);
        }

        void AdvanceStep()
        {
            if (!lesson) { lesson = true; lessonStep = 0; }
            else lessonStep = Mathf.Min(2, lessonStep + 1);
            RefreshLesson();
        }

        void TrackTutorialCommand(string cmd)
        {
            if (!lesson || string.IsNullOrEmpty(cmd)) return;
            if (cmd.StartsWith("ACT_WORLD_") || cmd.StartsWith("ACT_ASSET")) seenWorld = true;
            if (cmd.StartsWith("ACT_CUT") || cmd == "ACT_NUDGE" || cmd == "ACT_DESK" || cmd.StartsWith("ACT_CAM_")) seenCam = true;
            RefreshLesson();
        }

        void RefreshLesson()
        {
            if (!lesson || !lessonCaption) return;
            var items = FindObjectsByType<Sp01WorldItem>();
            bool hasProp = false, hasActor = false, hasCamItem = false;
            foreach (var it in items)
            {
                if (!it || !it.gameObject.activeInHierarchy) continue;
                if (it.Actor) hasActor = true;
                else if (it.GetComponent<Sp01CameraItem>() != null) hasCamItem = true;
                else hasProp = true;
            }
            var ptr = FindAnyObjectByType<Sp01PointerInput>();
            if (ptr != null && ptr.Current != null && ptr.Current.TryGetComponent<Sp01WorldItem>(out var cur) && cur.Actor)
                seenActor = true;

            if (lessonStep < 1 && (seenWorld || hasProp)) lessonStep = 1;
            if (hasActor && (seenActor || hasCamItem) && (seenCam || hasCamItem)) lessonStep = 2;
            string hint = lessonStep switch
            {
                0 => "① 选世界，或说一句想法",
                1 => "② 摆好演员与机位",
                _ => Sp01ToolRail.Recording ? "③ 点停止，保存这一镜" :
                    savedTake ? "③ 回看这一镜，试试一键粗剪" : "③ 按红键开拍，再一键粗剪"
            };
            if (lessonCaption.text != hint) lessonCaption.text = hint;
        }
    }
}
