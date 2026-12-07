using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>掌心菜单核心状态机（纯逻辑，不碰 Canvas / 手柄 / IMGUI）。</summary>
    public sealed partial class PalmMenuState
    {
        public PropBrowserUI Browser;
        public TabletopDirector Tabletop;
        public ThreeCardWorkspace Cards;
        public VrNetworkPanel Network;
        public VrCommunityPanel Community;
        public ActorPossessionController Possession;

        private readonly List<KeyValuePair<string, GameObject>> _placedProps =
            new List<KeyValuePair<string, GameObject>>();
        private readonly PalmMenuSnapshotService _snapshot = new PalmMenuSnapshotService();

        private bool _isOpen;
        private PalmMenuTab _tab = PalmMenuTab.Actors;
        private string _status = "";

        public bool IsOpen => _isOpen;
        public PalmMenuTab Tab => _tab;
        public string Status => _status;

        public event Action Changed;

        public void Toggle() => SetOpen(!_isOpen);

        public void SetOpen(bool open)
        {
            if (_isOpen == open) return;
            _isOpen = open;
            Notify();
        }

        public void SelectTab(PalmMenuTab tab)
        {
            if (_tab == tab) return;
            _tab = tab;
            Notify();
        }

        public List<PalmMenuEntry> BuildEntries()
        {
            var entries = new List<PalmMenuEntry>();
            switch (_tab)
            {
                case PalmMenuTab.Actors: BuildActorEntries(entries); break;
                case PalmMenuTab.Props: BuildPropEntries(entries); break;
                case PalmMenuTab.Scene: BuildSceneEntries(entries); break;
                case PalmMenuTab.Cards: BuildCardEntries(entries); break;
            }
            return entries;
        }

        public bool Execute(PalmMenuEntry entry)
        {
            if (entry == null) return false;
            switch (entry.Kind)
            {
                case PalmMenuActionKind.SelectActor: return ExecuteSelectActor(entry);
                case PalmMenuActionKind.SpawnProp: return ExecuteSpawnProp(entry);
                case PalmMenuActionKind.SaveSnapshot: SaveSnapshot(); return false;
                case PalmMenuActionKind.ReloadSnapshot: ReloadSnapshot(); return false;
                case PalmMenuActionKind.ToggleMode: ToggleMode(); return false;
                case PalmMenuActionKind.ToggleCard: ToggleCard(entry.CardId); return false;
                case PalmMenuActionKind.ToggleNetwork: ToggleNetwork(); return false;
                case PalmMenuActionKind.PerformActorTake: ToggleActorPerform(); return false;
                case PalmMenuActionKind.OpenCommunityCatalog: ToggleCommunity(); return false;
                case PalmMenuActionKind.ToggleDirectorDock:
                    UnityEngine.Object.FindAnyObjectByType<DirectorDockPanel>()?.Toggle();
                    SetStatus("已切换导演工作台");
                    return true;
                default: return false;
            }
        }

        public void TrackSpawnedProp(string propId, GameObject instance)
        {
            if (instance == null) return;
            _placedProps.Add(new KeyValuePair<string, GameObject>(propId, instance));
        }

        private bool ExecuteSelectActor(PalmMenuEntry entry)
        {
            if (entry.Actor == null) { SetStatus("演员引用已失效"); return false; }
            bool changed = ActorSelection.Select(entry.Actor);
            SetStatus(changed ? $"已选中: {entry.Actor.name}" : $"已是当前演员: {entry.Actor.name}");
            return true;
        }

        private bool ExecuteSpawnProp(PalmMenuEntry entry)
        {
            if (Browser == null) { SetStatus("未绑定 PropBrowserUI"); return false; }
            var instance = Browser.SpawnProp(entry.PropId);
            if (instance == null) { SetStatus("道具生成失败: " + entry.Label); return false; }
            TrackSpawnedProp(entry.PropId, instance);
            SetStatus("已放置: " + entry.Label);
            return true;
        }

        private void SetStatus(string message) { _status = message; Notify(); }
        private void Notify() => Changed?.Invoke();
    }
}
