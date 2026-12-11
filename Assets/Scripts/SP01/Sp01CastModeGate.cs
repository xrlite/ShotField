// SP01 双尺度演员隔离：沙盘态只留风格化演员，1:1 片场态才放出写实演员。
//
// 为什么需要：
//   Stage 下同时挂着两套演员——
//     · Stage/SP01Cast/*           6 个风格化演员（沙盘语义，几厘米高）
//     · Stage/Set_FiveMao/Cast/*   3 个写实 genMan（1:1 街景语义，真人尺度）
//   ScaleRig 只做整体缩放（1.25 <-> 3.8）与相机插值，不管内容可见性，于是两套演员
//   在沙盘视角里同框：真人尺度的写实模型和沙盘小人一起摆在台面上，一眼穿帮。
//
// 为什么只做单向隔离（1:1 才开、沙盘收起），不反向藏 SP01Cast：
//   Sp01Performance / Sp01CastBubble / Sp01ShotRig 都用
//   GameObject.Find("Stage/SP01Cast/Cast_Red_Protagonist") 取主演，
//   而 GameObject.Find 找不到 inactive 对象。藏掉 SP01Cast 等于把主演引用打断，
//   台词、表演、机位会全部退化成兜底分支。所以本类绝不碰 SP01Cast。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01CastModeGate : MonoBehaviour
    {
        [Header("引用")]
        [Tooltip("留空则自动找场景里的 ScaleRig")]
        public ScaleRig rig;

        [Tooltip("1:1 片场态才上场的写实演员容器；留空则找 Stage/Set_FiveMao/Cast")]
        public Transform immersiveCast;

        [Header("调试")]
        public bool logSwitch = true;

        bool m_Resolved;
        bool m_Init;
        bool m_LastOneToOne;

        void Update()
        {
            if (!m_Resolved)
            {
                m_Resolved = true;
                if (rig == null) rig = FindAnyObjectByType<ScaleRig>();
                if (immersiveCast == null && rig != null && rig.stage != null)
                    immersiveCast = rig.stage.Find("Set_FiveMao/Cast");
            }

            if (rig == null || immersiveCast == null) return;

            var legacyCast = rig.stage != null ? rig.stage.Find("SP01Cast") : null;
            bool dualCast = legacyCast != null && legacyCast.gameObject.activeSelf;
            bool want = !dualCast || rig.IsOneToOne;
            if (m_Init && want == m_LastOneToOne) return;
            m_Init = true;
            m_LastOneToOne = want;
            Apply(want);
        }

        void Apply(bool oneToOne)
        {
            var go = immersiveCast.gameObject;
            if (go.activeSelf == oneToOne) return;
            go.SetActive(oneToOne);
            if (logSwitch)
                Debug.Log("[CASTGATE] 写实演员" + (oneToOne ? "上场（1:1 片场）" : "收起（沙盘态）") + " -> " + immersiveCast.name);
        }
    }
}
