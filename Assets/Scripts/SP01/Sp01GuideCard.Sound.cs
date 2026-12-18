using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01GuideCard
    {
        Transform editPrompt;
        TMPro.TextMeshPro editTitle;
        string pendingId, pendingAction;

        void BuildConfirmEdit()
        {
            editPrompt = Child(panel, "ConfirmProjectEdit", 0);
            editTitle = Text(editPrompt, "", .105f, .83f, Sp01RailGfx.Role.Body);
            // Neither confirmation overlaps the project list's rename/archive row.
            Button(editPrompt, "cancelEdit", "取消", -.20f, -.18f, .38f);
            Button(editPrompt, "confirmEdit", "确认操作", .20f, -.18f, .38f);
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
