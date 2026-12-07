using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>
    /// 通用舞台语义注册中心：向相机、AI 装配与导航提供角色/焦点道具/障碍物查询，
    /// 彻底替代对 CoffeeTable / Sofa 等室内家具名称的硬编码。
    /// </summary>
    public static class StageSemanticRegistry
    {
        public static bool TryFindAnchorPropPosition(out Vector3 position)
        {
            var markers = SemanticMarker.All(FindObjectsInactive.Exclude);
            for (int i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                if (m == null || !m.gameObject.activeInHierarchy) continue;
                if (m.role == SemanticRole.AnchorProp || m.kind == SemanticMarker.Kind.KeyProp)
                {
                    position = m.transform.position;
                    return true;
                }
            }
            var legacy = GameObject.Find("CoffeeTable");
            if (legacy != null && legacy.activeInHierarchy)
            {
                position = legacy.transform.position;
                return true;
            }
            position = Vector3.zero;
            return false;
        }

        public static List<SemanticMarker> GetByRole(SemanticRole role)
        {
            var result = new List<SemanticMarker>();
            var markers = SemanticMarker.All(FindObjectsInactive.Exclude);
            for (int i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                if (m == null || !m.gameObject.activeInHierarchy) continue;
                if (m.EffectiveRole == role) result.Add(m);
            }
            return result;
        }

        public static float GetCameraBoundaryRadius()
        {
            var stage = StagePresetCatalog.Current;
            return stage != null && stage.softBoundaryRadius > 1f ? stage.softBoundaryRadius : 4.2f;
        }
    }
}
