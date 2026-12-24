// V6 弹性剧组席位中枢（1 人 / 2 人 / 3+ 人无缝热插拔，不写死单人或固定人数）：
// - 1 人独拍：导演可纯调度，也可轮流认领演员 A → 录制锁定（自动回放对戏）→ 认领演员 B 叠录 → 扛机实拍；
// - 2 人 / 3 人 / N 人同场：任意成员热加入，分别认领不同演员或机位实时同场对戏，离场后自动退回已录回放或活人感待机。
// 遵循 SpatialAdapter 6.3 限制：纯 C# 状态与编排，不在 Awake 建物体、不依赖 MaterialPropertyBlock。

using System;
using System.Collections.Generic;
using ShotField.Core;
using ShotField.SP01.V5.Architecture;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public enum CrewSlotDriver
    {
        LivingIdle = 0,          // 无人认领且无锁轨：程序化活人感待机（呼吸/微晃/扫视）
        LiveLocal = 1,           // 本地真人实时驱动（1 人分饰多角或单人表演）
        LiveRemote = 2,          // 远端联机成员实时驱动（2/3/N 人同场对戏）
        LockedTakePlayback = 3   // 已锁定表演轨回放（单人叠录或多人混合对戏）
    }

    [Serializable]
    public sealed class CrewMemberDto
    {
        public string memberId = "";
        public string displayName = "";
        public bool isLocal;
        public MultiCreatorRole role = MultiCreatorRole.Director;
        public string boundActorId = "";
        public string boundCameraId = "";
    }

    [Serializable]
    public sealed class ActorPerformanceSlot
    {
        public string actorId = "";
        public string displayName = "";
        public CrewSlotDriver driver = CrewSlotDriver.LivingIdle;
        public string ownerMemberId = "";
        public string lockedByMemberId = "";
        public bool hasRecordedTake;
    }

    public sealed class V5ElasticCrewRoster
    {
        public const string LocalDirectorId = "local.director";

        static V5ElasticCrewRoster s_Shared;
        public static V5ElasticCrewRoster Shared => s_Shared ?? (s_Shared = new V5ElasticCrewRoster());

        readonly List<CrewMemberDto> m_Members = new List<CrewMemberDto>();
        readonly List<ActorPerformanceSlot> m_ActorSlots = new List<ActorPerformanceSlot>();
        readonly Dictionary<string, string> m_CameraOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<CrewMemberDto> Members => m_Members;
        public IReadOnlyList<ActorPerformanceSlot> ActorSlots => m_ActorSlots;
        public int MemberCount => m_Members.Count;
        public string LastNote { get; private set; } = "剧组：1 人（本地导演就绪）";

        public V5ElasticCrewRoster()
        {
            EnsureLocalMember();
        }

        public static void ResetForTest()
        {
            s_Shared = new V5ElasticCrewRoster();
        }

        public CrewMemberDto EnsureLocalMember(string displayName = "本地导演")
        {
            var m = FindMember(LocalDirectorId);
            if (m != null) return m;
            m = new CrewMemberDto
            {
                memberId = LocalDirectorId,
                displayName = string.IsNullOrWhiteSpace(displayName) ? "本地导演" : displayName,
                isLocal = true,
                role = MultiCreatorRole.Director
            };
            m_Members.Add(m);
            return m;
        }

        public CrewMemberDto FindMember(string memberId)
        {
            if (string.IsNullOrEmpty(memberId)) return null;
            for (int i = 0; i < m_Members.Count; i++)
                if (string.Equals(m_Members[i].memberId, memberId, StringComparison.OrdinalIgnoreCase))
                    return m_Members[i];
            return null;
        }

        public ActorPerformanceSlot EnsureActorSlot(string actorId, string displayName = null)
        {
            if (string.IsNullOrWhiteSpace(actorId)) return null;
            var s = FindActorSlot(actorId);
            if (s != null)
            {
                if (!string.IsNullOrWhiteSpace(displayName)) s.displayName = displayName;
                return s;
            }
            s = new ActorPerformanceSlot
            {
                actorId = actorId,
                displayName = string.IsNullOrWhiteSpace(displayName) ? actorId : displayName,
                driver = CrewSlotDriver.LivingIdle
            };
            m_ActorSlots.Add(s);
            return s;
        }

        public ActorPerformanceSlot FindActorSlot(string actorId)
        {
            if (string.IsNullOrEmpty(actorId)) return null;
            for (int i = 0; i < m_ActorSlots.Count; i++)
                if (string.Equals(m_ActorSlots[i].actorId, actorId, StringComparison.OrdinalIgnoreCase))
                    return m_ActorSlots[i];
            return null;
        }

        /// <summary>任意人数热加入（2 人、3 人、N 人均可随时进场）。</summary>
        public string JoinMember(string memberId, string displayName, MultiCreatorRole role, bool isLocal = false)
        {
            if (string.IsNullOrWhiteSpace(memberId)) return LastNote = "成员 ID 不能为空";
            var existing = FindMember(memberId);
            if (existing != null)
            {
                existing.role = role;
                if (!string.IsNullOrWhiteSpace(displayName)) existing.displayName = displayName;
                return LastNote = "剧组：更新成员 " + existing.displayName + "（共 " + m_Members.Count + " 人）";
            }
            m_Members.Add(new CrewMemberDto
            {
                memberId = memberId.Trim(),
                displayName = string.IsNullOrWhiteSpace(displayName) ? memberId.Trim() : displayName.Trim(),
                isLocal = isLocal,
                role = role
            });
            return LastNote = "剧组：" + displayName + " 已加入（当前 " + m_Members.Count + " 人）";
        }

        /// <summary>成员离场：其认领的角色平滑回退至已录回放或活人感待机，绝不丢数据、绝不中断其他人。</summary>
        public string LeaveMember(string memberId)
        {
            if (string.IsNullOrWhiteSpace(memberId) || memberId == LocalDirectorId)
                return LastNote = "本地主控席位保持在线";
            var m = FindMember(memberId);
            if (m == null) return LastNote = "成员不在当前剧组";
            if (!string.IsNullOrEmpty(m.boundActorId))
                ReleaseActor(memberId, m.boundActorId);
            if (!string.IsNullOrEmpty(m.boundCameraId) &&
                m_CameraOwners.TryGetValue(m.boundCameraId, out var camOwner) &&
                string.Equals(camOwner, memberId, StringComparison.OrdinalIgnoreCase))
                m_CameraOwners.Remove(m.boundCameraId);
            m_Members.Remove(m);
            return LastNote = "剧组：" + m.displayName + " 已离场（当前 " + m_Members.Count + " 人，角色平滑回退待机/回放）";
        }

        /// <summary>成员认领某个演员槽进行实时表演（支持单人分饰多角切换，也支持多人各演各的）。</summary>
        public string ClaimActor(string memberId, string actorId, string actorDisplayName = null, bool forceHandover = false)
        {
            var member = string.IsNullOrEmpty(memberId) ? EnsureLocalMember() : FindMember(memberId);
            if (member == null) return LastNote = "未找到剧组成员：" + memberId;
            var slot = EnsureActorSlot(actorId, actorDisplayName);
            if (slot == null) return LastNote = "无效演员槽位";

            if (!string.IsNullOrEmpty(slot.lockedByMemberId) && !forceHandover)
                return LastNote = slot.displayName + " 已锁定表演轨，请先解锁再重演";

            if (!string.IsNullOrEmpty(slot.ownerMemberId) &&
                !string.Equals(slot.ownerMemberId, member.memberId, StringComparison.OrdinalIgnoreCase))
            {
                if (!forceHandover)
                    return LastNote = slot.displayName + " 正由 " + NameOf(slot.ownerMemberId) + " 实时扮演";
                ReleaseActor(slot.ownerMemberId, slot.actorId);
            }

            // 单人分饰多角：若该成员此前占着另一个演员，自动释放旧槽（有实录就切回放，无实录回活人感待机）
            if (!string.IsNullOrEmpty(member.boundActorId) &&
                !string.Equals(member.boundActorId, slot.actorId, StringComparison.OrdinalIgnoreCase))
                ReleaseActor(member.memberId, member.boundActorId);

            member.boundActorId = slot.actorId;
            slot.ownerMemberId = member.memberId;
            slot.driver = member.isLocal ? CrewSlotDriver.LiveLocal : CrewSlotDriver.LiveRemote;
            return LastNote = member.displayName + " 正在扮演「" + slot.displayName + "」";
        }

        public string ReleaseActor(string memberId, string actorId)
        {
            var slot = FindActorSlot(actorId);
            if (slot == null) return LastNote = "未找到演员槽位";
            if (!string.IsNullOrEmpty(slot.ownerMemberId) &&
                !string.Equals(slot.ownerMemberId, memberId, StringComparison.OrdinalIgnoreCase))
                return LastNote = "无权释放他人占用的角色";

            var member = FindMember(memberId);
            if (member != null && string.Equals(member.boundActorId, actorId, StringComparison.OrdinalIgnoreCase))
                member.boundActorId = "";

            slot.ownerMemberId = "";
            slot.driver = (!string.IsNullOrEmpty(slot.lockedByMemberId) || slot.hasRecordedTake)
                ? CrewSlotDriver.LockedTakePlayback
                : CrewSlotDriver.LivingIdle;
            return LastNote = "已释放「" + slot.displayName + "」→ " + (slot.driver == CrewSlotDriver.LockedTakePlayback ? "回放表演" : "活人感待机");
        }

        /// <summary>录制完一条表演后标记并可选锁定，立刻切入回放模式供下一角色同场对戏。</summary>
        public string MarkTakeRecorded(string actorId, bool lockForLayering, string ownerMemberId = LocalDirectorId)
        {
            var slot = EnsureActorSlot(actorId);
            if (slot == null) return LastNote = "无效演员槽位";
            slot.hasRecordedTake = true;
            if (lockForLayering)
            {
                slot.lockedByMemberId = string.IsNullOrEmpty(ownerMemberId) ? LocalDirectorId : ownerMemberId;
                if (!string.IsNullOrEmpty(slot.ownerMemberId))
                    ReleaseActor(slot.ownerMemberId, slot.actorId);
                slot.driver = CrewSlotDriver.LockedTakePlayback;
                return LastNote = "已锁定「" + slot.displayName + "」表演，可切下一个角色同场对戏";
            }
            return LastNote = "已记录「" + slot.displayName + "」表演";
        }

        public string UnlockActor(string actorId)
        {
            var slot = FindActorSlot(actorId);
            if (slot == null) return LastNote = "未找到演员槽位";
            slot.lockedByMemberId = "";
            if (string.IsNullOrEmpty(slot.ownerMemberId))
                slot.driver = slot.hasRecordedTake ? CrewSlotDriver.LockedTakePlayback : CrewSlotDriver.LivingIdle;
            return LastNote = "已解锁「" + slot.displayName + "」，可重新扮演或修改";
        }

        /// <summary>掌镜席位弹性分配：支持 1 人自拍，也支持第 2/3 位成员专职掌镜 A 或 B 机。</summary>
        public string ClaimCamera(string memberId, string cameraId)
        {
            var member = string.IsNullOrEmpty(memberId) ? EnsureLocalMember() : FindMember(memberId);
            if (member == null || string.IsNullOrWhiteSpace(cameraId)) return LastNote = "无效成员或机位";
            string cam = cameraId.Trim().ToUpperInvariant();
            if (m_CameraOwners.TryGetValue(cam, out var existing) &&
                !string.Equals(existing, member.memberId, StringComparison.OrdinalIgnoreCase))
                return LastNote = "机位 " + cam + " 正由 " + NameOf(existing) + " 掌镜";
            if (!string.IsNullOrEmpty(member.boundCameraId))
                m_CameraOwners.Remove(member.boundCameraId);
            member.boundCameraId = cam;
            m_CameraOwners[cam] = member.memberId;
            return LastNote = member.displayName + " 已接管机位 " + cam;
        }

        public string CameraOwner(string cameraId) =>
            !string.IsNullOrEmpty(cameraId) && m_CameraOwners.TryGetValue(cameraId.Trim().ToUpperInvariant(), out var id) ? id : "";

        /// <summary>单人分饰多角快捷入口：自动跳到下一个未锁定且未被他人占用的角色。</summary>
        public string CycleNextFreeActor(string memberId = LocalDirectorId)
        {
            SyncActorsFromScene();
            if (m_ActorSlots.Count == 0) return LastNote = "当前片场还没有演员";
            var member = FindMember(memberId) ?? EnsureLocalMember();
            int start = 0;
            for (int i = 0; i < m_ActorSlots.Count; i++)
                if (string.Equals(m_ActorSlots[i].actorId, member.boundActorId, StringComparison.OrdinalIgnoreCase))
                { start = (i + 1) % m_ActorSlots.Count; break; }

            for (int n = 0; n < m_ActorSlots.Count; n++)
            {
                var cand = m_ActorSlots[(start + n) % m_ActorSlots.Count];
                bool occupiedByOther = !string.IsNullOrEmpty(cand.ownerMemberId) &&
                                       !string.Equals(cand.ownerMemberId, member.memberId, StringComparison.OrdinalIgnoreCase);
                if (string.IsNullOrEmpty(cand.lockedByMemberId) && !occupiedByOther)
                    return ClaimActor(member.memberId, cand.actorId, cand.displayName);
            }
            return LastNote = "所有演员均已锁定或有人扮演，可先解锁再切换";
        }

        public void SyncActorsFromScene()
        {
            var items = UnityEngine.Object.FindObjectsByType<Sp01WorldItem>();
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                if (it == null || !it.Actor || !it.gameObject.activeInHierarchy) continue;
                EnsureActorSlot(it.Id, it.name);
            }
        }

        public void SyncFromNetworkBridge(Sp01NetworkBridge bridge)
        {
            var local = EnsureLocalMember();
            if (bridge == null) return;
            local.role = bridge.CurrentRole == ParticipantRole.Actor
                ? MultiCreatorRole.ActorPerformer
                : bridge.CurrentRole == ParticipantRole.Observer
                    ? MultiCreatorRole.Reviewer
                    : MultiCreatorRole.Director;
        }

        public CrewSlotDriver DriverOf(string actorId)
        {
            var s = FindActorSlot(actorId);
            return s != null ? s.driver : CrewSlotDriver.LivingIdle;
        }

        public string DescribeRoster()
        {
            string mode = m_Members.Count <= 1 ? "单人弹性模式" : m_Members.Count + " 人协同片场";
            int live = 0, locked = 0;
            for (int i = 0; i < m_ActorSlots.Count; i++)
            {
                if (m_ActorSlots[i].driver == CrewSlotDriver.LiveLocal || m_ActorSlots[i].driver == CrewSlotDriver.LiveRemote) live++;
                else if (m_ActorSlots[i].driver == CrewSlotDriver.LockedTakePlayback) locked++;
            }
            return $"剧组 {m_Members.Count} 人（{mode}）· 实演 {live} 角 · 锁轨对戏 {locked} 角";
        }

        string NameOf(string memberId) => FindMember(memberId)?.displayName ?? memberId;
    }
}
