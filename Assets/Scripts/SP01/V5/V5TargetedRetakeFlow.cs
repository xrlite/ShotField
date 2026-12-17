// V5 即梦式「@引用 定点重拍」+ 改稿影响范围核对 + 零成本预演闸门：
// 在 2.5D 弧面画布或粗剪时间轴上选中主体/分镜后发起修改：
//   1) 用 V5CanvasGraph.GetDownstreamImpact 生成改稿影响确认单，列出下游镜头/资产；
//   2) 已由导演锁定的主体/镜头自动跳过并标注，不写入；
//   3) 若在线模型已配置则提示预估调用步数，否则明确走离线零调用规则；
//   4) 零成本预演：先在沙盘里小幅旋转/移动受影响且未锁定的实体，不落盘；
//   5) 导演确认后才正式写入项目并落盘；完整压入 V5HarnessKernel 统一撤销栈，一键回滚。

using System;
using System.Collections.Generic;
using System.IO;
using ShotField.Core;
using ShotField.RuntimeUI;
using ShotField.SP01.Harness;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    [Serializable]
    public sealed class V5RetakeImpactItem
    {
        public string nodeId = "";
        public string title = "";
        public string kind = "";
        public bool locked;
        public bool skipped;
        public string reason = "";
    }

    [Serializable]
    public sealed class V5RetakeTicket
    {
        public string sourceNodeId = "";
        public string sourceTitle = "";
        public string sourceKind = "";
        public string instruction = "";
        public string route = "离线规则（0 在线步骤）";
        public int estimatedOnlineSteps;
        public List<V5RetakeImpactItem> affected = new List<V5RetakeImpactItem>();
        public List<string> skippedIds = new List<string>();
        public bool previewing;
        public bool committed;
        public string previewNote = "待预览";
    }

    public sealed class V5TargetedRetakeFlow : MonoBehaviour
    {
        const float kW = 0.52f;
        const float kH = 0.42f;

        sealed class PreviewSnap
        {
            public Transform t;
            public Vector3 localPos;
            public Quaternion localRot;
        }

        V5StudioShellBridge m_Shell;
        Transform m_Root, m_Card;
        TextMeshPro m_Title, m_Source, m_Instruction, m_Summary, m_Status;
        readonly TextMeshPro[] m_Rows = new TextMeshPro[5];
        bool m_Built;
        string m_Proj = "";
        string m_NodeId = "";
        V5CanvasNode m_NodeSnap;
        string m_VaultSnap = "";
        readonly List<PreviewSnap> m_PreviewSnaps = new List<PreviewSnap>();
        bool m_HasRigSnap;
        Sp01ShotRig m_RigSnap;
        string m_PrevRigCam = "A";
        float m_PrevRigTime;
        int m_RetakeSeq;

        public bool IsOpen { get; private set; }
        public bool Previewing => Ticket != null && Ticket.previewing;
        public bool Committed => Ticket != null && Ticket.committed;
        public V5RetakeTicket Ticket { get; private set; } = new V5RetakeTicket();
        public string LastNote { get; private set; } = "AI 帮我调这镜：未打开";
        public Transform UiRoot => m_Root;

        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var rootGo = new GameObject("[V5TargetedRetakeFlow]");
            rootGo.transform.SetParent(transform, false);
            m_Root = rootGo.transform;
            m_Card = V5SpatialKit.CreateCard(m_Root, "Card", "", new Vector2(kW, kH),
                new Color32(27, 30, 36, 247), false, SpatialUiKit.CornerCard);
            m_Title = V5SpatialKit.AddLabel(m_Card, "Title", "AI 帮我调这镜", kW - 0.08f, 0.052f, 48f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, 0f, 0.158f).GetComponentInChildren<TextMeshPro>(true);
            m_Source = V5SpatialKit.AddLabel(m_Card, "Source", "选中一段后再点「AI 帮我调这镜」", kW - 0.08f, 0.032f, 26f,
                SpatialUiKit.TextPrimary, TextAlignmentOptions.Left, 0f, 0.120f).GetComponentInChildren<TextMeshPro>(true);
            m_Instruction = V5SpatialKit.AddLabel(m_Card, "Instruction", "", kW - 0.08f, 0.030f, 26f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, 0.088f).GetComponentInChildren<TextMeshPro>(true);
            for (int i = 0; i < m_Rows.Length; i++)
            {
                m_Rows[i] = V5SpatialKit.AddLabel(m_Card, "Impact" + i, "", kW - 0.09f, 0.026f, 24f,
                    V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0.005f, 0.052f - i * 0.027f)
                    .GetComponentInChildren<TextMeshPro>(true);
            }
            m_Summary = V5SpatialKit.AddLabel(m_Card, "Summary", "", kW - 0.08f, 0.028f, 25f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, 0f, -0.078f).GetComponentInChildren<TextMeshPro>(true);
            m_Status = V5SpatialKit.AddLabel(m_Card, "Status", "待预览", kW - 0.08f, 0.028f, 25f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, -0.102f).GetComponentInChildren<TextMeshPro>(true);

            AddBtn("Preview", "先预览", "ACT_V5_RT_PREVIEW", -0.171f, true);
            AddBtn("Confirm", "确认应用", "ACT_V5_RT_CONFIRM", -0.057f, false);
            AddBtn("Cancel", "取消预览", "ACT_V5_RT_CANCEL", 0.057f, false);
            AddBtn("Close", "关闭", "ACT_V5_RT_CLOSE", 0.171f, false);
            V5SpatialKit.SetLayer(m_Root.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
            m_Root.gameObject.SetActive(false);
            m_Built = true;
        }

        void AddBtn(string name, string label, string id, float x, bool primary)
        {
            V5SpatialKit.AddChip(m_Card, "Btn_" + name, new Vector3(x, -0.152f, 0f),
                new Vector2(0.108f, 0.044f), label, id, primary);
        }

        public void SetVisible(bool visible)
        {
            if (!m_Built || m_Root == null) return;
            bool want = IsOpen && visible;
            if (m_Root.gameObject.activeSelf != want) m_Root.gameObject.SetActive(want);
        }

        public string OpenForNode(string nodeId)
        {
            if (!m_Built) return "AI 帮我调这镜：未就绪";
            var kernel = V5HarnessKernel.Shared;
            string proj = m_Shell != null ? m_Shell.ActiveProjectId() : kernel.ActiveProjectId();
            var graph = kernel.CanvasFor(proj);
            var node = graph.FindNode(nodeId);
            if (node == null) { LastNote = "AI 帮我调这镜：找不到这段内容 " + nodeId; return LastNote; }
            if (IsNodeLocked(proj, node, out string lockWhy))
            {
                LastNote = "AI 帮我调这镜：这段已锁定（" + lockWhy + "），先解锁再调";
                return LastNote;
            }
            m_Proj = proj;
            m_NodeId = node.id;
            var ticket = new V5RetakeTicket
            {
                sourceNodeId = node.id,
                sourceTitle = node.title,
                sourceKind = node.kind,
                instruction = "按新想法调整" + V5SpatialKit.KindLabel(node.kind) + "「" + node.title + "」并同步下游"
            };
            var downstream = graph.GetDownstreamImpact(node.id);
            for (int i = 0; i < downstream.Count; i++)
            {
                var dn = graph.FindNode(downstream[i]);
                if (dn == null) continue;
                bool locked = IsNodeLocked(proj, dn, out string why);
                ticket.affected.Add(new V5RetakeImpactItem
                {
                    nodeId = dn.id,
                    title = dn.title,
                    kind = dn.kind,
                    locked = locked,
                    skipped = locked,
                    reason = locked ? why : ""
                });
                if (locked) ticket.skippedIds.Add(dn.id);
            }
            var cfg = DeepSeekConfig.Load();
            bool online = !LabFeatureFlags.OfflineDemo && cfg != null && cfg.IsConfigured;
            ticket.estimatedOnlineSteps = online ? Mathf.Max(1, ticket.affected.Count) : 0;
            ticket.route = online
                ? "在线模型（预估 " + ticket.estimatedOnlineSteps + " 步）"
                : "离线规则（0 在线步骤）";
            ticket.previewNote = "待预览";
            Ticket = ticket;
            if (m_Shell != null) m_Shell.NotifyOverlayOpened("retake");
            IsOpen = true;
            if (m_Root != null) m_Root.gameObject.SetActive(true);
            Refresh();
            LayoutNow();
            LastNote = $"检查完成：影响 {ticket.affected.Count} 项 · 跳过 {ticket.skippedIds.Count} 项已锁定 · 先预览再确认";
            return LastNote;
        }

        public void Close()
        {
            if (Previewing) CancelPreview();
            IsOpen = false;
            if (m_Root != null) m_Root.gameObject.SetActive(false);
        }

        bool IsNodeLocked(string proj, V5CanvasNode node, out string why)
        {
            why = "";
            if (node == null) return false;
            if (node.locked) { why = "节点锁定"; return true; }
            var st = V5HarnessKernel.Shared.State;
            if (HarnessState.IsHostEntityLocked(node.id) || st.IsEntityLocked(node.id))
            { why = "宿主锁定"; return true; }
            if (node.kind == V5NodeKinds.Subject)
            {
                if (!string.IsNullOrEmpty(node.subjectId))
                {
                    var entry = V5HarnessKernel.Shared.Vault.Find(proj, node.subjectId);
                    if (entry != null && entry.locked) { why = "主体锁定"; return true; }
                    if (HarnessState.IsHostEntityLocked(node.subjectId)) { why = "主体宿主锁定"; return true; }
                }
                if (V5HarnessKernel.Shared.Vault.IsLockedByDisplayName(proj, node.title))
                { why = "主体锁定"; return true; }
            }
            if (node.kind == V5NodeKinds.CameraShot)
            {
                string cam = string.IsNullOrEmpty(node.camera) ? "A" : node.camera;
                if (HarnessState.IsHostCameraLocked(cam) || st.IsCameraLocked(cam))
                { why = "机位锁定"; return true; }
            }
            return false;
        }

        public string HandleCommand(string cmd)
        {
            switch (cmd)
            {
                case "ACT_V5_RT_PREVIEW": return StartPreview();
                case "ACT_V5_RT_CONFIRM": return Confirm();
                case "ACT_V5_RT_CANCEL": return CancelPreview();
                case "ACT_V5_RT_CLOSE":
                    Close();
                    LastNote = "就绪 · 选演员或点“拍”开始录制";
                    return LastNote;
            }
            LastNote = "AI 帮我调这镜：未知操作 " + cmd;
            return LastNote;
        }

        public string StartPreview()
        {
            if (!IsOpen || Ticket == null) { LastNote = "AI 帮我调这镜：未打开"; return LastNote; }
            if (Committed) { LastNote = "AI 帮我调这镜：已应用，可先撤销再预览"; return LastNote; }
            if (Previewing) { LastNote = "预览中：沙盘里已是预览效果，尚未写入"; return LastNote; }
            var kernel = V5HarnessKernel.Shared;
            var graph = kernel.CanvasFor(m_Proj);
            var node = graph.FindNode(m_NodeId);
            if (node == null) { LastNote = "AI 帮我调这镜：原内容已不存在"; return LastNote; }
            m_NodeSnap = CloneNode(node);
            m_VaultSnap = kernel.Vault.ExportProjectJson(m_Proj);
            m_PreviewSnaps.Clear();
            foreach (var item in Ticket.affected)
            {
                if (item.skipped) continue;
                if (item.kind == V5NodeKinds.Subject)
                {
                    var entry = kernel.Vault.Find(m_Proj, FindSubjectId(graph, item.nodeId));
                    var wi = FindWorldItemFor(entry);
                    if (wi != null) CaptureAndNudge(wi.transform, new Vector3(0.022f, 0f, 0.018f), 10f);
                }
                else if (item.kind == V5NodeKinds.Stage)
                {
                    var pe = FindAnyObjectByType<V5ParametricEntity>();
                    if (pe != null) CaptureAndNudge(pe.transform, new Vector3(0.018f, 0f, 0.015f), 8f);
                }
            }
            if (node.kind == V5NodeKinds.Subject)
            {
                var entry = kernel.Vault.Find(m_Proj, node.subjectId);
                var wi = FindWorldItemFor(entry);
                if (wi != null) CaptureAndNudge(wi.transform, new Vector3(0.022f, 0f, 0.018f), 10f);
            }
            else if (node.kind == V5NodeKinds.CameraShot)
            {
                var rig = FindAnyObjectByType<Sp01ShotRig>();
                if (rig != null)
                {
                    m_RigSnap = rig;
                    m_PrevRigCam = rig.ActiveCamera;
                    m_PrevRigTime = rig.TimeOf(rig.ActiveCamera);
                    string cam = string.IsNullOrEmpty(node.camera) ? "A" : node.camera;
                    rig.Cut(cam, cam == "B" ? rig.bDuration : 0f);
                    m_HasRigSnap = true;
                }
            }
            Ticket.previewing = true;
            Ticket.previewNote = "预览中 · 只在沙盘查看，尚未写入";
            Refresh();
            LastNote = "已预览：满意点「确认应用」，不满意点「取消预览」";
            return LastNote;
        }

        void CaptureAndNudge(Transform t, Vector3 offset, float yawDeg)
        {
            if (t == null) return;
            bool dup = false;
            for (int i = 0; i < m_PreviewSnaps.Count; i++)
                if (m_PreviewSnaps[i].t == t) { dup = true; break; }
            if (dup) return;
            m_PreviewSnaps.Add(new PreviewSnap { t = t, localPos = t.localPosition, localRot = t.localRotation });
            t.localPosition += offset;
            t.localRotation = Quaternion.Euler(0f, yawDeg, 0f) * t.localRotation;
        }

        public string Confirm()
        {
            if (!IsOpen || Ticket == null) { LastNote = "AI 帮我调这镜：未打开"; return LastNote; }
            if (Committed) { LastNote = "AI 帮我调这镜：已应用"; return LastNote; }
            if (!Previewing) { LastNote = "AI 帮我调这镜：请先点「先预览」看效果，再确认应用"; return LastNote; }
            var kernel = V5HarnessKernel.Shared;
            var graph = kernel.CanvasFor(m_Proj);
            var node = graph.FindNode(m_NodeId);
            if (node == null) { LastNote = "AI 帮我调这镜：原内容已不存在"; return LastNote; }
            m_RetakeSeq++;
            node.body = (string.IsNullOrEmpty(node.body) ? "" : node.body + " · ") + "重拍#" + m_RetakeSeq + " 已应用";
            Ticket.previewing = false;
            Ticket.committed = true;
            Ticket.previewNote = "已应用 · 可一键撤销";
            SaveProjectState();
            var undoNode = CloneNode(m_NodeSnap != null ? m_NodeSnap : node);
            string vaultSnap = m_VaultSnap;
            var previewSnaps = new List<PreviewSnap>(m_PreviewSnaps);
            string nodeId = m_NodeId;
            string proj = m_Proj;
            var rigSnap = m_RigSnap;
            string prevCam = m_PrevRigCam;
            float prevTime = m_PrevRigTime;
            bool hasRig = m_HasRigSnap;
            if (m_Shell != null)
            {
                m_Shell.PushUndo("v5:retake:" + nodeId, () =>
                {
                    var g = kernel.CanvasFor(proj);
                    var live = g.FindNode(nodeId);
                    if (live != null) CopyNode(undoNode, live);
                    kernel.Vault.RestoreProjectJson(proj, vaultSnap);
                    for (int i = 0; i < previewSnaps.Count; i++)
                    {
                        var s = previewSnaps[i];
                        if (s.t == null) continue;
                        s.t.localPosition = s.localPos;
                        s.t.localRotation = s.localRot;
                    }
                    if (hasRig && rigSnap != null) rigSnap.Cut(prevCam, prevTime);
                    SaveProjectState(proj);
                    if (m_Shell != null) m_Shell.RefreshAfterMutation();
                    Ticket.committed = false;
                    Ticket.previewing = false;
                    Ticket.previewNote = "已撤销回滚";
                    Refresh();
                });
            }
            m_PreviewSnaps.Clear();
            m_HasRigSnap = false;
            Refresh();
            LastNote = "已应用修改：" + node.title + "（可一键撤销）";
            return LastNote;
        }

        public string CancelPreview()
        {
            if (Ticket == null) return "AI 帮我调这镜：未打开";
            for (int i = 0; i < m_PreviewSnaps.Count; i++)
            {
                var s = m_PreviewSnaps[i];
                if (s.t == null) continue;
                s.t.localPosition = s.localPos;
                s.t.localRotation = s.localRot;
            }
            m_PreviewSnaps.Clear();
            if (m_HasRigSnap && m_RigSnap != null) m_RigSnap.Cut(m_PrevRigCam, m_PrevRigTime);
            m_HasRigSnap = false;
            Ticket.previewing = false;
            Ticket.previewNote = "已取消预览";
            Refresh();
            LastNote = "已取消预览，沙盘恢复原状";
            return LastNote;
        }

        void SaveProjectState(string proj = null)
        {
            string p = string.IsNullOrEmpty(proj) ? m_Proj : proj;
            var kernel = V5HarnessKernel.Shared;
            try
            {
                string dir = V5SubjectVault.ProjectDirectory(p);
                Directory.CreateDirectory(dir);
                kernel.CanvasFor(p).SaveToFile(Path.Combine(dir, "canvas_graph.json"));
                kernel.Vault.SaveProject(p);
                Sp01ProjectDocument.SaveFromScene();
            }
            catch (Exception e) { Debug.LogWarning("[V5RT] save failed " + e.GetType().Name); }
        }

        public void OnProjectChanged()
        {
            if (Previewing) CancelPreview();
            IsOpen = false;
            Ticket = new V5RetakeTicket();
            if (m_Root != null) m_Root.gameObject.SetActive(false);
        }

        void Refresh()
        {
            if (!m_Built) return;
            var t = Ticket ?? new V5RetakeTicket();
            if (m_Source != null) m_Source.text = V5SpatialKit.KindLabel(t.sourceKind) + " · " + V5SpatialKit.Shorten(t.sourceTitle, 12);
            if (m_Instruction != null) m_Instruction.text = V5SpatialKit.Shorten(t.instruction, 32);
            int shown = Mathf.Min(m_Rows.Length, t.affected != null ? t.affected.Count : 0);
            for (int i = 0; i < m_Rows.Length; i++)
            {
                if (m_Rows[i] == null) continue;
                if (i >= shown) { m_Rows[i].text = i == 0 ? "无下游节点（仅修改当前节点）" : ""; m_Rows[i].color = V5SpatialKit.TextSoft; continue; }
                var it = t.affected[i];
                string tail = it.skipped ? "  [跳过·" + (string.IsNullOrEmpty(it.reason) ? "已锁定" : it.reason) + "]"
                    : (it.locked ? "  [锁定]" : "");
                m_Rows[i].text = "• " + V5SpatialKit.KindLabel(it.kind) + " · " + V5SpatialKit.Shorten(it.title, 10)
                                 + tail;
                m_Rows[i].color = it.skipped ? new Color(0.82f, 0.68f, 0.45f, 1f) : V5SpatialKit.TextSoft;
            }
            if (m_Summary != null)
                m_Summary.text = $"影响 {t.affected.Count} 项 · 跳过 {t.skippedIds.Count} 项已锁定 · {t.route}";
            if (m_Status != null)
            {
                m_Status.text = t.committed ? "● 已应用（可一键撤销）" : t.previewing ? "◐ " + t.previewNote : "○ " + t.previewNote;
                m_Status.color = t.committed ? SpatialUiKit.Success : t.previewing ? V5SpatialKit.GoldSoft : V5SpatialKit.TextSoft;
            }
        }

        void LateUpdate()
        {
            if (!m_Built || !IsOpen || m_Root == null || !m_Root.gameObject.activeSelf) return;
            LayoutNow();
        }

        void LayoutNow()
        {
            var cam = Camera.main;
            if (cam == null || m_Card == null) return;
            Transform basis = Application.isMobilePlatform ? (V5SpatialKit.Head(cam) ?? cam.transform) : cam.transform;
            Vector3 pos = basis.position + basis.forward * 1.05f - basis.up * 0.13f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            m_Card.position = pos;
            m_Card.rotation = Quaternion.LookRotation(pos - basis.position, basis.up);
            m_Card.localScale = Vector3.one;
        }

        static string FindSubjectId(V5CanvasGraph graph, string nodeId)
        {
            var n = graph.FindNode(nodeId);
            return n != null ? n.subjectId : "";
        }

        static Sp01WorldItem FindWorldItemFor(V5SubjectEntry entry)
        {
            if (entry == null) return null;
            var items = FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Exclude);
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null) continue;
                if (!string.IsNullOrEmpty(entry.sourceKey) && items[i].Source == entry.sourceKey) return items[i];
                if (!string.IsNullOrEmpty(entry.catalogId))
                {
                    var cat = Sp01AssetCatalog.Find(entry.catalogId);
                    if (cat != null && items[i].Source == (cat.sourceKind == "prefab" ? cat.id : cat.sourceKey)) return items[i];
                }
            }
            return null;
        }

        static V5CanvasNode CloneNode(V5CanvasNode node)
        {
            return node == null ? new V5CanvasNode() : JsonUtility.FromJson<V5CanvasNode>(JsonUtility.ToJson(node));
        }

        static void CopyNode(V5CanvasNode src, V5CanvasNode dst)
        {
            if (src == null || dst == null) return;
            dst.title = src.title;
            dst.body = src.body;
            dst.subjectId = src.subjectId;
            dst.assetId = src.assetId;
            dst.camera = src.camera;
            dst.durationSeconds = src.durationSeconds;
            dst.order = src.order;
            dst.locked = src.locked;
            dst.resultRef = src.resultRef;
            dst.anchor = src.anchor;
        }
    }
}
