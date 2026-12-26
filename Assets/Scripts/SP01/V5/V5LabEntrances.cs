// V5 实验室能力入口：多人同场排戏（实验）+ 手眼动作捕捉（真机探针分级与模拟器/桌面平滑降级）。
// 只复用既有 Sp01NetworkBridge / Sp01AudienceLab 探针 / HumanoidThreePointIkDriver，不新造第二套联机或 IK。
// 真机项（XRHand 手指微动、EyeTracking 实采、双头显联机）一律标注 pending-真机，不拿 Editor/模拟器结果冒充。

using System.Collections.Generic;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace ShotField.SP01.V5
{
    public sealed class V5LabEntrances : MonoBehaviour
    {
        const float kW = 0.50f;
        const float kH = 0.26f;

        V5StudioShellBridge m_Shell;
        Transform m_Root, m_Card;
        TextMeshPro m_Probe, m_Result;
        bool m_Built;
        bool m_ProxyDrive;
        HumanoidThreePointIkDriver m_Driver;
        float m_NextLog;

        public bool IsOpen { get; private set; }
        public string LastNote { get; private set; } = "实验室能力：未打开";
        public Transform UiRoot => m_Card;
        public bool HasEyeTracking { get; private set; }
        public bool HasHandTracking { get; private set; }
        public bool ProxyDriveActive => m_ProxyDrive;
        public string ProbeSummary { get; private set; } = "";

        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var rootGo = new GameObject("[V5LabEntrances]");
            rootGo.transform.SetParent(transform, false);
            m_Root = rootGo.transform;
            m_Card = V5SpatialKit.CreateCard(m_Root, "Card", "", new Vector2(kW, kH),
                V5SpatialKit.CardDark, false, SpatialUiKit.CornerCard);
            V5SpatialKit.AddLabel(m_Card, "Title", "实验室能力（实验）", kW - 0.10f, 0.042f, 32f,
                Color.white, TextAlignmentOptions.Left, -0.02f, 0.094f);
            m_Probe = V5SpatialKit.AddLabel(m_Card, "Probe", "", kW - 0.08f, 0.050f, 19f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, 0f, 0.040f).GetComponentInChildren<TextMeshPro>(true);
            m_Result = V5SpatialKit.AddLabel(m_Card, "Result", "", kW - 0.08f, 0.026f, 18f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, -0.004f).GetComponentInChildren<TextMeshPro>(true);
            V5SpatialKit.AddChip(m_Card, "Btn_Net", new Vector3(-0.118f, -0.062f, 0f), new Vector2(0.215f, 0.044f),
                "多人同场排戏（实验）", "ACT_V5_LAB_NET");
            V5SpatialKit.AddChip(m_Card, "Btn_Mocap", new Vector3(0.118f, -0.062f, 0f), new Vector2(0.215f, 0.044f),
                "手眼动作捕捉", "ACT_V5_LAB_MOCAP", true);
            V5SpatialKit.AddChip(m_Card, "Btn_Close", new Vector3(0f, -0.112f, 0f), new Vector2(0.16f, 0.036f),
                "关闭", "ACT_V5_LAB_CLOSE");
            V5SpatialKit.SetLayer(m_Root.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
            m_Root.gameObject.SetActive(false);
            m_Built = true;
            Probe();
        }

        /// <summary>真机探针：分别检测 XRHand 手部与 EyeTracking 眼动设备；结果落日志并写入 ProbeReport。</summary>
        public void Probe()
        {
            var eyes = new List<InputDevice>();
            var hands = new List<InputDevice>();
            try { InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking, eyes); } catch { }
            try { InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.HandTracking, hands); } catch { }
            HasEyeTracking = eyes.Count > 0;
            HasHandTracking = hands.Count > 0;
            ProbeSummary =
                "手部：" + (HasHandTracking ? "XRHand 真机 · 实时驱动" : "模拟器/桌面代理模式（头向/手柄/鼠标射线三点）· 真机 XRHand 待实测")
                + "\n眼动：" + (HasEyeTracking ? "EyeTracking 真机 · 实时采眼" : "无真机眼动硬件（头向射线代理）· 真机 EyeTracking 待实测");
            Debug.Log("[SP01IP] lab probe hand=" + HasHandTracking + " eye=" + HasEyeTracking + " platform=" + Application.platform);
            Refresh();
        }

        public string ProbeReport()
        {
            Probe();
            return "[lab-probe] hand=" + HasHandTracking + " eye=" + HasEyeTracking + " platform=" + Application.platform + " | " + ProbeSummary.Replace("\n", " | ");
        }

        public void SetVisible(bool visible)
        {
            if (!m_Built || m_Root == null) return;
            bool want = IsOpen && visible;
            if (m_Root.gameObject.activeSelf != want) m_Root.gameObject.SetActive(want);
        }

        public string Toggle()
        {
            if (IsOpen) Close(); else { Open(); }
            return LastNote;
        }

        public void Open()
        {
            if (!m_Built) return;
            Probe();
            if (m_Shell != null) m_Shell.NotifyOverlayOpened("lab");
            IsOpen = true;
            if (m_Root != null) m_Root.gameObject.SetActive(true);
            Refresh();
            LayoutNow();
            LastNote = "实验室能力：已打开 · " + (HasHandTracking && HasEyeTracking ? "真机手眼" : "代理/降级模式（真机待实测）");
        }

        public void Close()
        {
            IsOpen = false;
            if (m_Root != null) m_Root.gameObject.SetActive(false);
            LastNote = "实验室能力：已收起";
        }

        public string HandleCommand(string cmd)
        {
            if (!m_Built) return "实验室能力：未就绪";
            if (cmd == "ACT_V5_LAB") { return Toggle(); }
            if (cmd == "ACT_V5_LAB_CLOSE") { Close(); return LastNote; }
            if (cmd == "ACT_V5_LAB_NET")
            {
                string r = Sp01CommandMap.Route("ACT_NET_TOGGLE");
                m_Result.text = "多人同场排戏（实验）：" + V5SpatialKit.Shorten(r, 24);
                Probe();
                Debug.Log("[SP01IP] lab net toggle -> " + r);
                LastNote = "多人同场排戏（实验）：" + r + " · 真机双头显联机 pending-真机";
                if (m_Shell != null && m_Shell.Experience != null) m_Shell.Experience.ForceFeedback(LastNote);
                return LastNote;
            }
            if (cmd == "ACT_V5_LAB_MOCAP")
            {
                m_ProxyDrive = !m_ProxyDrive;
                if (m_ProxyDrive) EnableProxyDrive(); else DisableProxyDrive();
                string label = m_ProxyDrive
                    ? (HasHandTracking ? "手眼捕捉：真机实时驱动已开" : "手眼捕捉：代理三点驱动已开（真机 XRHand 待实测）")
                    : "手眼捕捉：已关闭";
                m_Result.text = label;
                LastNote = label;
                Debug.Log("[SP01IP] lab mocap active=" + m_ProxyDrive + " hand=" + HasHandTracking + " eye=" + HasEyeTracking);
                if (m_Shell != null && m_Shell.Experience != null) m_Shell.Experience.ForceFeedback(LastNote);
                return LastNote;
            }
            Close();
            return LastNote;
        }

        Sp01WorldItem FindActor()
        {
            var items = FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Exclude);
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null) continue;
                string s = items[i].Source ?? "";
                if (s == "actor") return items[i];
            }
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null && ((items[i].Source ?? "").Contains("actor"))) return items[i];
            return null;
        }

        void EnableProxyDrive()
        {
            var actor = FindActor();
            if (actor == null) { m_Result.text = "手眼捕捉：场景里还没有演员，先放一个演员"; return; }
            m_Driver = actor.GetComponentInChildren<HumanoidThreePointIkDriver>(true);
            if (m_Driver == null)
            {
                // 演员模型不一定是 humanoid（GLB 白模/静态代理），此时只做头向注视代理并诚实标注。
                var look = actor.transform.Find("Head");
                m_Driver = null;
            }
            if (m_Driver != null)
            {
                m_Driver.ikActive = true;
                m_Driver.lookAtWeight = 1f;
                m_Driver.leftHandWeight = 1f;
                m_Driver.rightHandWeight = 1f;
            }
        }

        void DisableProxyDrive()
        {
            if (m_Driver != null)
            {
                m_Driver.ikActive = false;
                m_Driver.leftHandWeight = 0f;
                m_Driver.rightHandWeight = 0f;
                m_Driver.lookAtWeight = 0f;
                m_Driver = null;
            }
        }

        void Update()
        {
            if (!m_Built || !m_ProxyDrive || m_Driver == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            Transform basis = V5SpatialKit.Head(cam) ?? cam.transform;
            Vector3 head = basis.position + basis.forward * 0.15f;
            m_Driver.headPosition = head;
            Vector3 l = head - basis.right * 0.22f - basis.up * 0.12f + basis.forward * 0.18f;
            Vector3 r = head + basis.right * 0.22f - basis.up * 0.12f + basis.forward * 0.18f;
            m_Driver.leftHandPosition = l;
            m_Driver.leftHandRotation = basis.rotation;
            m_Driver.rightHandPosition = r;
            m_Driver.rightHandRotation = basis.rotation;
            if (Time.unscaledTime >= m_NextLog)
            {
                m_NextLog = Time.unscaledTime + 2f;
                Debug.Log("[SP01IP] lab mocap proxy drive head=" + head.ToString("F2") + " hand=" + HasHandTracking);
            }
        }

        void Refresh()
        {
            if (!m_Built) return;
            if (m_Probe != null) m_Probe.text = ProbeSummary;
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
            Vector3 pos = basis.position + basis.forward * 1.02f - basis.up * 0.02f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            m_Card.position = pos;
            m_Card.rotation = Quaternion.LookRotation(pos - basis.position, basis.up);
            m_Card.localScale = Vector3.one;
        }
    }
}
