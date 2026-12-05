using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 运行时/编辑器生成物的存档隔离标记。
    ///
    /// 教训（2026-12-04 实测定位）：ThreeCardWorkspace 与 TabletopProxyVisual 曾用裸
    /// <c>new GameObject</c> 建根节点且未设 hideFlags，域重载后私有的 _root/_current 归零，
    /// 老对象却留在场景里并被保存 —— 于是每跑一次就多烘一份，最终累积出
    /// 2 套 [ThreeCardWorkspace_Root]（各带 3 个 Canvas、sortingOrder 完全相同）与
    /// 每名演员 3 份 HumanoidVisual，表现为重影、摩尔纹与 DC 虚高。
    ///
    /// 规则：凡运行时创建的 GameObject，创建时用 <see cref="New"/>；
    /// 子节点全部挂好之后再调一次 <see cref="Mark"/> 递归补标（hideFlags 不向下继承）。
    /// </summary>
    public static class DontSaveMarker
    {
        /// <summary>创建一个不会被存进场景的 GameObject。</summary>
        public static GameObject New(string name)
        {
            return new GameObject(name) { hideFlags = HideFlags.DontSave };
        }

        /// <summary>把 root 及其全部后代标为不入库；返回标记数量。在子节点建完后调用。</summary>
        public static int Mark(GameObject root)
        {
            if (root == null) return 0;
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null) all[i].gameObject.hideFlags = HideFlags.DontSave;
            return all.Length;
        }
    }
}
