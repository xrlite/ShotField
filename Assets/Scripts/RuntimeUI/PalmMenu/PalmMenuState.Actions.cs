using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class PalmMenuState
    {
        private void BuildActorEntries(List<PalmMenuEntry> entries)
        {
            var current = ActorSelection.Current;
            foreach (var nav in ActorSelection.All)
            {
                if (nav == null || !nav.gameObject.activeInHierarchy) continue;
                entries.Add(new PalmMenuEntry
                {
                    Kind = PalmMenuActionKind.SelectActor,
                    Label = nav.name,
                    Actor = nav,
                    Active = ReferenceEquals(nav, current)
                });
            }
        }

        private void BuildPropEntries(List<PalmMenuEntry> entries)
        {
            foreach (var entry in PropLibrary.All)
            {
                entries.Add(new PalmMenuEntry
                {
                    Kind = PalmMenuActionKind.SpawnProp,
                    Label = entry.displayName,
                    PropId = entry.id
                });
            }
        }

        private void BuildSceneEntries(List<PalmMenuEntry> entries)
        {
            entries.Add(new PalmMenuEntry { Kind = PalmMenuActionKind.SaveSnapshot, Label = "保存快照" });
            entries.Add(new PalmMenuEntry { Kind = PalmMenuActionKind.ReloadSnapshot, Label = "重新加载存档" });
            bool tabletop = Tabletop != null &&
                Tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            entries.Add(new PalmMenuEntry
            {
                Kind = PalmMenuActionKind.ToggleMode,
                Label = tabletop ? "回到 1:1 片场" : "进入 1:20 沙盘"
            });
            if (LabFeatureFlags.MultiplayerLabEnabled)
            {
                entries.Add(new PalmMenuEntry
                {
                    Kind = PalmMenuActionKind.ToggleNetwork,
                    Label = Network != null && Network.Visible ? "关闭联机" : "与另一位导演一起创作",
                    Active = Network != null && Network.Visible
                });
            }
            entries.Add(new PalmMenuEntry
            {
                Kind = PalmMenuActionKind.PerformActorTake,
                Label = Possession != null && Possession.IsRecording ? "结束并回放表演" : "上场演这镜",
                Active = Possession != null && Possession.IsRecording
            });
            entries.Add(new PalmMenuEntry
            {
                Kind = PalmMenuActionKind.OpenCommunityCatalog,
                Label = Community != null && Community.Visible ? "关闭社区案例库" : "社区案例库",
                Active = Community != null && Community.Visible
            });
            entries.Add(new PalmMenuEntry
            {
                Kind = PalmMenuActionKind.ToggleDirectorDock,
                Label = "呼出/收起导演大屏"
            });
        }

        private void BuildCardEntries(List<PalmMenuEntry> entries)
        {
            if (Cards == null) return;
            AddCardEntry(entries, ThreeCardWorkspace.MonitorId, "监看板");
            AddCardEntry(entries, ThreeCardWorkspace.TimelineId, "时间轴");
            AddCardEntry(entries, ThreeCardWorkspace.DrawerId, "剧本 / 资产");
        }

        private void AddCardEntry(List<PalmMenuEntry> entries, string id, string label)
        {
            bool open = Cards.IsOpen(id);
            entries.Add(new PalmMenuEntry
            {
                Kind = PalmMenuActionKind.ToggleCard,
                CardId = id,
                Label = (open ? "收纳 " : "呼出 ") + label,
                Active = open
            });
        }

        private void ToggleMode()
        {
            if (Tabletop == null) { SetStatus("未绑定 TabletopDirector"); return; }
            var target = Tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini
                ? TabletopDirector.ScaleMode.Immersive1to1
                : TabletopDirector.ScaleMode.TabletopMini;
            Tabletop.SwitchMode(target);
            SetStatus(Tabletop.LastModeNote);
        }

        private void SaveSnapshot() => SetStatus(_snapshot.Save(Browser, _placedProps));
        private void ReloadSnapshot() => SetStatus(_snapshot.Reload(Browser, _placedProps));

        private void ToggleCard(string id)
        {
            if (Cards == null) { SetStatus("三卡工作区未绑定"); return; }
            Cards.ToggleCard(id);
            SetStatus(Cards.LastNote);
        }

        private void ToggleNetwork()
        {
            if (Network == null) Network = Object.FindAnyObjectByType<VrNetworkPanel>();
            if (Network == null) { SetStatus("联机入口未绑定"); return; }
            Network.Toggle();
            SetStatus(Network.Visible ? "联机面板已呼出" : "联机面板已关闭");
        }

        private void ToggleCommunity()
        {
            if (Community == null) Community = Object.FindAnyObjectByType<VrCommunityPanel>();
            if (Community == null)
                Community = new GameObject("[VrCommunityPanel]").AddComponent<VrCommunityPanel>();
            Community.Toggle();
            SetStatus(Community.Visible ? "社区案例库已呼出" : "社区案例库已关闭");
        }

        private void ToggleActorPerform()
        {
            if (Possession == null) Possession = ActorPossessionController.FindOrCreate();
            if (Possession.IsRecording)
            {
                Possession.FinishRecording(keep: true);
                SetStatus("已停止录制，正在回放 3 点 IK Take");
                return;
            }
            var actor = ActorPerformancePanel.ResolveTargetActor();
            if (actor == null) { SetStatus("未找到可附身演员"); return; }
            Transform head = Camera.main != null ? Camera.main.transform : actor.transform;
            var left = ActorPossessionController.FindTrackedHand("XRController_Left");
            var right = ActorPossessionController.FindTrackedHand("XRController_Right");
            Possession.Possess(actor, head, left, right);
            Possession.StartRecording("PalmTake_01");
            SetStatus($"已附身 {actor.name}，正在录制 3 点 IK Take");
        }
    }
}
