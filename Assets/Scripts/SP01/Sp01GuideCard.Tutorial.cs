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
            if (savedTake) lessonStep = 4;
            Sp01RailGfx.Plate("Lesson", panel, new Vector2(0.84f, 0.072f), SpatialUiKit.Window, 0.015f, SpatialUiKit.CornerWindow)
                .localPosition = new Vector3(0f, -0.046f, 0.015f);
            lessonCaption = Text(panel, "步骤 1/5 认识工作台：查看沙盘并点「建景」放置物体", -0.046f, 0.80f, Sp01RailGfx.Role.Caption);
            Button(panel, "stepnext", "下一步", 0.11f, 0.04f, 0.16f);
            Button(panel, "skip", "跳过", 0.29f, 0.04f, 0.14f);
        }

        void AdvanceStep()
        {
            if (!lesson) { lesson = true; lessonStep = 0; }
            else lessonStep = Mathf.Min(4, lessonStep + 1);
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
            if (lessonStep < 2 && hasProp) lessonStep = 2;
            if (lessonStep < 3 && (hasActor && seenActor)) lessonStep = 3;
            if (lessonStep < 4 && (seenCam || hasCamItem)) lessonStep = 4;

            string hint = lessonStep switch
            {
                0 => "步骤 1/5 认识工作台：拖动旋转视角，或点下方「建景」进入搭建",
                1 => "步骤 2/5 创建物体：在「建景」里点「提袋」或「地面」放进沙盘",
                2 => "步骤 3/5 安排演员：点「演员」放入角色，点选拖动站位，再点「返回」",
                3 => "步骤 4/5 摆放机位：点「工作台」看监视器，或点「机位B」",
                _ => Sp01ToolRail.Recording ? "步骤 5/5 正在拍摄，点「停止」保存" : savedTake || (Sp01Root.Instance && Sp01Root.Instance.ActiveShot?.trajectory != null)
                    ? "步骤 5/5 完成！点「回看」或点「保存并返回首页」创建你的作品"
                    : "步骤 5/5 拍下第一镜：点「开拍」录制动作，再点「停止」保存"
            };
            if (lessonCaption.text != hint) lessonCaption.text = hint;
        }
    }
}
