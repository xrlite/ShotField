// SP01 用：把机位登记进镜头库，只为让 AutoSaveService 有 Latest 可存。
//
// 为什么需要这层：ShotLibrary.TriggerAutoSave 开头就是 `if (Latest == null) return;`，
// 而 SP01 的 A/B 机位一直靠自己 RecordShot 直落 Passports，从不进 shots 列表，
// 于是 AutoSave 每 30 秒 Tick 一次、每次都空转，Passports/AutoSave 下至今没有 SP01 记录。
//
// 为什么不走 AddLoaded：AddLoaded 会 RecordUndo，把"改一次机位"的撤销栈塞满占位项，
// 用户点撤销时先撤到占位快照上，语义就坏了。这里只动 shots，不碰撤销栈。

using System;
using System.Collections.Generic;

namespace ShotField.Core
{
    public partial class ShotLibrary
    {
        /// <summary>登记/刷新一条机位，不进撤销栈；被刷新的那条移到末尾，保证它是 Latest。</summary>
        public void UpsertSilent(ShotData shot)
        {
            if (shot == null || string.IsNullOrEmpty(shot.shotId)) return;

            int idx = shots.FindIndex(s => s != null && s.shotId == shot.shotId);
            if (idx >= 0)
            {
                shots[idx] = shot;
                if (idx != shots.Count - 1)
                {
                    shots.RemoveAt(idx);
                    shots.Add(shot);
                }
            }
            else
            {
                shots.Add(shot);
            }
            MarkDirty();
        }

        /// <summary>最近一次自动保存落盘路径；未存过为 null。</summary>
        public string LastAutoSavePath { get; private set; }

        /// <summary>自动保存的最近一次结果，给正式 UI 一句话用。</summary>
        public string LastAutoSaveStatus { get; private set; } = "自动保存：未触发";

        /// <summary>订阅 OnAutoSaved，把落盘路径与结果留在库里，供 UI/验收读取。</summary>
        public void TrackAutoSave()
        {
            OnAutoSaved -= HandleAutoSaved;
            OnAutoSaved += HandleAutoSaved;
        }

        void HandleAutoSaved(string path)
        {
            LastAutoSavePath = path;
            LastAutoSaveStatus = "自动保存：已存";
        }
    }
}
