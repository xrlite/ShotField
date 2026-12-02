using UnityEngine;
using ShotField.Core;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 1:1 片场进入时的「默认可见性」：只在进 1:1 时保证场上有演员，
    /// 避免第一眼只有家具没有人。只激活已存在对象，不新建、不改场景结构。
    /// 拆成 partial 文件是为了让 TabletopDirector.cs 保持在 200 行以内。
    /// </summary>
    public partial class TabletopDirector
    {
        private void EnsureDefaultActor()
        {
            if (currentMode != ScaleMode.Immersive1to1) return;
            if (string.IsNullOrEmpty(immersiveDefaultActorName)) return;
            var all = FindObjectsByType<ActorNavigator>(FindObjectsInactive.Include);
            foreach (var n in all)
                if (n != null && n.gameObject.activeInHierarchy) return;   // 已有演员在场，不插手
            foreach (var n in all)
            {
                if (n == null || n.name != immersiveDefaultActorName) continue;
                n.gameObject.SetActive(true);
                Debug.Log($"[TabletopDirector] 已激活 1:1 默认演员 {n.name}");
                return;
            }
        }
    }
}
