using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    // 1:1 片场「坏材质就地隐藏」：CondensationOutsideWipe 等件在 FullScale 套件里没有材质
    // （sharedMaterial 为 null），URP 下直接渲成洋红噪点铺满画面。这里按材质缺失就地关渲染器，
    // 退出 1:1 时按原状态还原，不动资产、不改材质引用。
    public partial class ScaleRig
    {
        readonly List<Renderer> m_Hidden = new List<Renderer>();

        public int HiddenBrokenCount => m_Hidden.Count;

        /// <summary>在 full=True（进 1:1）时隐藏材质为空的渲染器；false 时还原。</summary>
        void SyncBrokenRenderers(bool full)
        {
            if (!full)
            {
                for (int i = 0; i < m_Hidden.Count; i++)
                    if (m_Hidden[i] != null) m_Hidden[i].enabled = true;
                m_Hidden.Clear();
                return;
            }
            var root = stage != null ? stage.Find("EnvStore") : null;
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                bool broken = false;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) if (mats[i] == null) { broken = true; break; }
                if (!broken) continue;
                r.enabled = false;
                m_Hidden.Add(r);
                Debug.Log("[ScaleRig] 1:1 隐藏无材质渲染器：" + r.name);
            }
        }
    }
}
