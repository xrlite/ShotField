// 可摆放物件的身份与选中态。
//
// 为什么单独一个组件：选中高亮和「这是哪一件」必须挂在物件自己身上，
// 输入层只认 Sp01Piece，不认具体模型，换资产不用改输入代码。
//
// 边界：只做身份 + 视觉反馈，不移动自己（移动由 Sp01PointerInput 负责），
//       不写盘（写盘由 Sp01LayoutStore 在「确认放置」时做）。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01Piece : MonoBehaviour
    {
        [Tooltip("写进 sp01_layout.json 的稳定 id，运行期由生成器赋值")]
        public string pieceId = "piece";

        [Tooltip("选中时替换的材质；留空则只靠选中环表现")]
        public Material selectedMaterial;

        MeshRenderer m_Renderer;
        Material m_BaseMaterial;
        bool m_Selected;

        public bool IsSelected => m_Selected;
        public Vector3 AnchorPosition => transform.position;

        void Awake()
        {
            m_Renderer = GetComponentInChildren<MeshRenderer>();
            if (m_Renderer != null) m_BaseMaterial = m_Renderer.sharedMaterial;
        }

        public void SetSelected(bool selected)
        {
            if (m_Selected == selected) return;
            m_Selected = selected;

            if (m_Renderer == null || selectedMaterial == null) return;
            // sharedMaterial 而非 material：避免每次选中都克隆材质，退出播放后残留材质实例。
            m_Renderer.sharedMaterial = selected ? selectedMaterial : m_BaseMaterial;
        }
    }
}
