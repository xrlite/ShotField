using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    public partial class TimelineChainModel
    {
        /// <summary>
        /// 从已确认提案生成 clip 列表：接受的 Shot 条目成段，
        /// 同序号接受的 Actor 条目提供 actorId 与动作引用；拒绝条目不进入时间轴。
        /// </summary>
        public static TimelineChainModel FromProposal(ChainProposalDto proposal)
        {
            var model = new TimelineChainModel();
            if (proposal == null || proposal.items == null) return model;

            var acceptedShots = new List<ProposalItemDto>();
            var acceptedActors = new List<ProposalItemDto>();
            foreach (var item in proposal.items)
            {
                if (item == null || !item.IsAccepted) continue;
                if (item.kind == ProposalItemKind.Shot) acceptedShots.Add(item);
                else if (item.kind == ProposalItemKind.Actor) acceptedActors.Add(item);
            }

            for (int i = 0; i < acceptedShots.Count; i++)
            {
                var shot = acceptedShots[i];
                var actor = i < acceptedActors.Count ? acceptedActors[i] : null;
                var clip = new TimelineClipDto
                {
                    clipId = shot.itemId,
                    primaryLayer = TimelineTrackLayer.Camera,
                    shotId = shot.itemId,
                    cameraPresetId = shot.cameraPresetId,
                    anchor = shot.position,
                    actorId = actor != null ? actor.actorId : "",
                    actionTag = actor != null ? actor.actionText : "",
                    durationSeconds = Mathf.Max(0.1f, shot.durationSeconds),
                    intent = shot.intent
                };
                clip.BindProbe(TimelineTrackLayer.Camera, shot.itemId, shot.position.ToUnityVector3(), true);
                if (actor != null && !string.IsNullOrEmpty(actor.actorId))
                    clip.BindProbe(TimelineTrackLayer.Actor, actor.actorId, actor.position.ToUnityVector3(), true);
                model.Add(clip);
            }
            return model;
        }
    }
}
