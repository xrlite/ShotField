using System.Collections.Generic;
using ShotField.Core;
using ShotField.Studio;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// World Orb 双尺度总控：将手掌选中的世界球展开到桌面沙盘（含预设布景与 EditableCaseStage），
    /// 并在进出 1:1 片场时隐藏/还原桌面球坞，完整保留项目、走位、机位与护照编辑状态。
    /// </summary>
    public sealed class SceneOrbDirector : MonoBehaviour
    {
        public TabletopDirector tabletop;
        public StudioFadeTransition transition;
        public TabletopMapManipulator manipulator;
        public Transform livingPreset;
        public Transform streetPreset;

        private readonly List<SceneOrb> _orbs = new List<SceneOrb>();
        private readonly Dictionary<SceneOrb, Vector3> _dockLocalPositions = new Dictionary<SceneOrb, Vector3>();
        private readonly Dictionary<SceneOrb, bool> _dockActiveStates = new Dictionary<SceneOrb, bool>();

        public string ActiveOrb { get; private set; } = "living";

        private void OnEnable()
        {
            TabletopDirector.ScaleModeChanged += OnScaleModeChanged;
            if (tabletop != null) OnScaleModeChanged(tabletop.currentMode);
        }

        private void OnDisable() => TabletopDirector.ScaleModeChanged -= OnScaleModeChanged;

        public void Register(SceneOrb orb)
        {
            if (orb == null) return;
            orb.director = this;
            if (_orbs.Contains(orb)) return;
            _orbs.Add(orb);
            _dockLocalPositions[orb] = orb.transform.localPosition;
            _dockActiveStates[orb] = orb.gameObject.activeSelf;
        }

        public void Activate(SceneOrb orb)
        {
            if (orb == null || tabletop == null) return;
            ActiveOrb = string.IsNullOrEmpty(orb.orbId) ? "living" : orb.orbId.Trim().ToLowerInvariant();
            UnfoldOrbStage(ActiveOrb);
            if (manipulator != null && tabletop.tabletopProxyRoot != null)
                manipulator.Bind(tabletop.tabletopProxyRoot);
            if (transition != null && tabletop.currentMode != TabletopDirector.ScaleMode.TabletopMini)
                transition.TransitionTo(TabletopDirector.ScaleMode.TabletopMini);
            else
                tabletop.SwitchMode(TabletopDirector.ScaleMode.TabletopMini);
            DirectorCutaway.Instance?.Rebuild();
            Debug.Log("[SceneOrb] Activate " + orb.orbId + " active=" + ActiveOrb);
        }

        public void EnterImmersive()
        {
            if (tabletop == null) return;
            if (transition != null) transition.TransitionTo(TabletopDirector.ScaleMode.Immersive1to1);
            else tabletop.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
            Debug.Log("[SceneOrb] EnterImmersive orb=" + ActiveOrb);
        }

        public void ReturnToTabletop()
        {
            if (tabletop == null) return;
            if (transition != null) transition.TransitionTo(TabletopDirector.ScaleMode.TabletopMini);
            else tabletop.SwitchMode(TabletopDirector.ScaleMode.TabletopMini);
            Debug.Log("[SceneOrb] ReturnToTabletop orb=" + ActiveOrb);
        }

        private void UnfoldOrbStage(string key)
        {
            var composer = FindAnyObjectByType<TabletopSetComposer>();
            bool hasStageRoots = tabletop.sceneRoot1to1 != null && tabletop.tabletopProxyRoot != null;
            string caseRes = ResolveCaseResource(key);
            if (!string.IsNullOrEmpty(caseRes))
            {
                if (composer != null) composer.SetPreserveCastForUnfold(true);
                SetCatalogPreset(key);
                var prefab = Resources.Load<EditableCaseStage>(caseRes);
                if (hasStageRoots && prefab != null && EditableCaseWorkspace.TryOpen(prefab)) return;
                WelcomeHubProjectState.SetScope(TabletopScope.Neutral);
                return;
            }

            if (hasStageRoots && tabletop.CaseStage != null) EditableCaseWorkspace.TrySelect(null);
            TabletopScope scope = key switch
            {
                "street" => TabletopScope.Street,
                "space" => TabletopScope.Space,
                "cloud" => TabletopScope.Cloud,
                _ => TabletopScope.Interior
            };
            SetCatalogPreset(key);
            if (composer != null)
            {
                composer.SetPreserveCastForUnfold(scope != TabletopScope.Space && scope != TabletopScope.Cloud);
                WelcomeHubProjectState.SetScope(scope);
            }
            else
            {
                WelcomeHubProjectState.SetScope(scope);
                bool street = scope == TabletopScope.Street;
                if (livingPreset != null) livingPreset.gameObject.SetActive(!street);
                if (streetPreset != null) streetPreset.gameObject.SetActive(street);
            }
        }

        private static string ResolveCaseResource(string key) => key switch
        {
            "convenience_store" => "DirectorCases/ConvenienceStore",
            "outdoor_open" => "DirectorCases/OutdoorOpen",
            "studio_blank" => "DirectorCases/StudioBlank",
            _ => string.Empty
        };

        private static void SetCatalogPreset(string key)
        {
            var id = key switch
            {
                "outdoor_open" => StagePresetId.OutdoorOpen,
                "studio_blank" => StagePresetId.StudioBlank,
                _ => StagePresetId.IndoorLiving
            };
            StagePresetCatalog.SetActive(id);
        }

        private void OnScaleModeChanged(TabletopDirector.ScaleMode mode)
        {
            if (!Application.isPlaying) return;
            bool mini = mode == TabletopDirector.ScaleMode.TabletopMini;
            if (!mini) WorldOrbHandBridge.Instance?.Release();
            for (int i = 0; i < _orbs.Count; i++)
            {
                var orb = _orbs[i];
                if (orb == null) continue;
                if (!mini)
                {
                    if (!_dockActiveStates.ContainsKey(orb)) _dockActiveStates[orb] = orb.gameObject.activeSelf;
                    if (!_dockLocalPositions.ContainsKey(orb)) _dockLocalPositions[orb] = orb.transform.localPosition;
                    orb.SetLabelVisible(false);
                    orb.gameObject.SetActive(false);
                }
                else
                {
                    bool wasActive = !_dockActiveStates.TryGetValue(orb, out var a) || a;
                    orb.gameObject.SetActive(wasActive);
                    if (_dockLocalPositions.TryGetValue(orb, out var pos)) orb.transform.localPosition = pos;
                    orb.transform.localScale = Vector3.one * 0.16f;
                    orb.EnsurePreview();
                }
            }
        }
    }
}
