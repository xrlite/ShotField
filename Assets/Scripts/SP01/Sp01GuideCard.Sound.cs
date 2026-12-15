using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01GuideCard
    {
        Sp01Sound sound;
        Transform soundView, editPrompt;
        TMPro.TextMeshPro soundStatus, editTitle;
        string pendingId, pendingAction;

        void BuildSoundAndConfirm()
        {
            soundView = Child(panel, "Sound", 0);
            Text(soundView, "工作室声音", .242f);
            soundStatus = Text(soundView, sound.Status, .164f, .89f, Sp01RailGfx.Role.Caption);
            Button(soundView, "soundtrack", "换一首", -.20f, .085f, .38f, true);
            Button(soundView, "soundvolume", "音乐音量", .20f, .085f, .38f);
            Button(soundView, "soundrain", "雨棚环境声", -.20f, 0f, .38f);
            Button(soundView, "soundcue", "提示音量", .20f, 0f, .38f);
            Text(soundView, "轻、中、强、关依次切换 · 拍摄与回看时静音", -.09f, .89f, Sp01RailGfx.Role.Caption);
            Button(soundView, "settings", "返回设置", -.20f, -.18f, .38f);
            Button(soundView, "back", "返回首页", .20f, -.18f, .38f);
            editPrompt = Child(panel, "ConfirmProjectEdit", 0);
            editTitle = Text(editPrompt, "", .105f, .83f, Sp01RailGfx.Role.Body);
            // Neither confirmation overlaps the project list's rename/archive row.
            Button(editPrompt, "cancelEdit", "取消", -.20f, -.18f, .38f);
            Button(editPrompt, "confirmEdit", "确认操作", .20f, -.18f, .38f);
        }

        string SoundAction(string action)
        {
            if (!sound || !soundView) return "请从首页打开声音设置";
            if (action == "sound") ShowView("sound");
            if (!soundView.gameObject.activeInHierarchy) return "请打开声音设置";
            return soundStatus.text = sound.Change(action);
        }

        string PromptEdit(string action)
        {
            if (!browser || !browser.gameObject.activeInHierarchy || ids.Length == 0) return "请先选择作品";
            pendingId = ids[selected];
            pendingAction = action;
            editTitle.text = "《" + Sp01Projects.Title(pendingId) + "》\n" +
                (action == "rename" ? "换成下一个预设名称？" : "移出作品列表并保留本机存档？");
            ShowView("confirmEdit");
            return editTitle.text;
        }

        string ResolveEdit(string action)
        {
            if (!editPrompt || !editPrompt.gameObject.activeInHierarchy) return "请先选择作品";
            bool apply = action == "confirmEdit" && !string.IsNullOrEmpty(pendingId)
                && selected < ids.Length && ids[selected] == pendingId;
            ShowView("list");
            if (!apply) return "已取消操作";
            return pendingAction == "rename" ? RenameSelected() : ArchiveSelected();
        }
    }
}
