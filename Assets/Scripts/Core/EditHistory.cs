using System;
using System.Collections.Generic;

namespace ShotField.Core
{
    public enum EditKind { None, Shot, Prop, World }

    /// <summary>
    /// 单一编辑流水：镜头快照与道具位姿按真实发生顺序进同一条栈。
    /// 两类数据的实栈仍各自保留（ShotData / PropPose 结构不同），
    /// 但「撤销下一步撤什么」只认这条流水，不再由两个按钮各撤各的。
    /// </summary>
    public static class EditHistory
    {
        public const int Capacity = 40;

        static readonly List<EditKind> _undo = new List<EditKind>();
        static readonly List<EditKind> _redo = new List<EditKind>();

        public static int UndoCount => _undo.Count;
        public static int RedoCount => _redo.Count;
        public static bool CanUndo => _undo.Count > 0;
        public static bool CanRedo => _redo.Count > 0;
        public static EditKind PeekUndo => _undo.Count == 0 ? EditKind.None : _undo[_undo.Count - 1];
        public static EditKind PeekRedo => _redo.Count == 0 ? EditKind.None : _redo[_redo.Count - 1];

        public static void Push(EditKind kind)
        {
            if (kind == EditKind.None) return;
            _undo.Add(kind);
            while (_undo.Count > Capacity) _undo.RemoveAt(0);
            _redo.Clear();
        }

        public static EditKind PopUndo()
        {
            if (_undo.Count == 0) return EditKind.None;
            var kind = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            _redo.Add(kind);
            return kind;
        }

        public static EditKind PopRedo()
        {
            if (_redo.Count == 0) return EditKind.None;
            var kind = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            _undo.Add(kind);
            return kind;
        }

        public static void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }
    }

    /// <summary>
    /// 撤销/重做的唯一入口：先看流水最新一条是镜头还是道具，再调对应实栈。
    /// Core 不引用 SP01/RuntimeUI，执行函数由上层在 Awake/OnEnable 时注册。
    /// </summary>
    public static class EditRouter
    {
        public static Func<bool> WorldUndo, WorldRedo;
        public static Func<bool> ShotUndo;
        public static Func<bool> ShotRedo;
        public static Func<bool> PropUndo;
        public static Func<bool> PropRedo;

        public static bool CanUndo => EditHistory.CanUndo;
        public static bool CanRedo => EditHistory.CanRedo;

        public static bool Undo()
        {
            var kind = EditHistory.PeekUndo;
            if (kind == EditKind.None) return false;
            if (kind == EditKind.World)
            {
                if (!Run(WorldUndo)) return false;
                EditHistory.PopUndo();
                return true;
            }
            bool ok = kind == EditKind.Prop ? Run(PropUndo) : Run(ShotUndo);
            // 自愈：旧代码若绕过入口直接动了某一支，按流水顺序会空转，这里换另一支试一次。
            if (!ok) ok = kind == EditKind.Prop ? Run(ShotUndo) : Run(PropUndo);
            if (!ok) return false;
            EditHistory.PopUndo();
            return true;
        }

        public static bool Redo()
        {
            var kind = EditHistory.PeekRedo;
            if (kind == EditKind.None) return false;
            if (kind == EditKind.World)
            {
                if (!Run(WorldRedo)) return false;
                EditHistory.PopRedo();
                return true;
            }
            bool ok = kind == EditKind.Prop ? Run(PropRedo) : Run(ShotRedo);
            if (!ok) ok = kind == EditKind.Prop ? Run(ShotRedo) : Run(PropRedo);
            if (!ok) return false;
            EditHistory.PopRedo();
            return true;
        }

        static bool Run(Func<bool> step) => step != null && step();
    }
}
