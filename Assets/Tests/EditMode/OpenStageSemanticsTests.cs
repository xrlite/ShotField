using NUnit.Framework;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.Tests.EditMode
{
    public sealed class OpenStageSemanticsTests
    {
        [Test]
        public void Catalog_ContainsAllSixOpenPresets_WithValidBounds()
        {
            Assert.GreaterOrEqual(StagePresetCatalog.All.Count, 6);
            foreach (StagePresetId id in new[]
            {
                StagePresetId.IndoorLiving,
                StagePresetId.OutdoorOpen,
                StagePresetId.StudioBlank,
                StagePresetId.AnimeStreet,
                StagePresetId.XianxiaCloud,
                StagePresetId.DeskStationery
            })
            {
                var def = StagePresetCatalog.Find(id);
                Assert.IsNotNull(def);
                Assert.AreEqual(id, def.presetId);
                Assert.Greater(def.walkableSize.x, 1f);
                Assert.Greater(def.softBoundaryRadius, 1f);
            }
        }

        [Test]
        public void StageSemanticRegistry_BoundaryAdaptsToActivePreset()
        {
            StagePresetCatalog.SetActive(StagePresetId.IndoorLiving);
            Assert.AreEqual(4.2f, StageSemanticRegistry.GetCameraBoundaryRadius(), 0.01f);

            StagePresetCatalog.SetActive(StagePresetId.OutdoorOpen);
            Assert.GreaterOrEqual(StageSemanticRegistry.GetCameraBoundaryRadius(), 14f);

            StagePresetCatalog.SetActive(StagePresetId.IndoorLiving);
        }

        [Test]
        public void SemanticMarker_EffectiveRole_MapsLegacyAndExplicitRoles()
        {
            var go = new GameObject("SemanticRoleProbe");
            try
            {
                var marker = go.AddComponent<SemanticMarker>();
                marker.kind = SemanticMarker.Kind.KeyProp;
                Assert.AreEqual(SemanticRole.AnchorProp, marker.EffectiveRole);

                marker.role = SemanticRole.Landmark;
                Assert.AreEqual(SemanticRole.Landmark, marker.EffectiveRole);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TabletopScopeDetector_DoesNotForceOpenPromptsIntoLivingRoom()
        {
            Assert.AreEqual(TabletopScope.Neutral, TabletopScopeDetector.Detect("文具大蛋微缩桌面故事"));
            Assert.AreEqual(TabletopScope.Cloud, TabletopScopeDetector.Detect("修仙御剑山巅"));
            Assert.AreEqual(TabletopScope.Interior, TabletopScopeDetector.Detect("内景客厅对白"));
        }
    }
}
