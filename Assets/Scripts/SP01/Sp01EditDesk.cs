// 剪辑台：按概念图重做的四张卡——素材 / 预览 / 时间轴 / 检查器。
//
// 为什么重做：旧的四张 Canvas 卡（drawer/monitor/timeline/inspector）全部关闭、点不到，
// 用户看得到的只有工具条与素材库；概念图要的是「四张卡一起看」的剪辑台。
//
// 口径：
//   · 全部用 Sp01RailGfx 的世界空间图元（与素材库同一套视觉语言），不用 Canvas。
//   · 只显示真实数据：镜头/机位/时长来自 Sp01Session 与 Sp01ShotRig，实体数来自注册表；
//     没有的东西（音频波形、光圈/ISO 驱动画面）如实写「未接入」，不画假波形。
//   · 预览按需渲染：打开、跳转、播放或场景变化时才渲，静止不重复抓取。
//   · 卡片整体放在 UI 层（5），拍摄机取景时排除这一层，预览里不会拍到剪辑台自己。
//   · 版式与四张卡的构建在 Sp01EditDesk.Build.cs。

using TMPro;
using UnityEngine;
using ShotField.Core;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01EditDesk : MonoBehaviour
    {
        [Tooltip("离眼睛的距离（米）。1.15 m：四张卡 56.6°×36.6°，落在 PICO 规范的 ±33.5°/±20° 内")]
        public float distance = 1.15f;
        [Tooltip("相对视线的下沉量（米）。打开时工具条会收起来，四张卡占满整屏，所以基本居中")]
        public float drop = -0.02f;
        [Tooltip("面板俯仰（度）")]
        public float pitch = 12f;

        const int kUiLayer = 5;

        Transform m_Root, m_Content, m_Preview, m_Playhead, m_Fill, m_ClipQuad;
        TextMeshPro m_Title, m_Time, m_State, m_Cam, m_Fov, m_Focal, m_Dur, m_ClipName, m_SceneTxt, m_AssetTxt, m_SeqTxt;
        readonly TextMeshPro[] m_Ruler = new TextMeshPro[5];
        readonly Transform[] m_KeyQuad = new Transform[4];
        readonly Transform[] m_StripQuad = new Transform[6];
        readonly Transform[] m_TabBody = new Transform[4];
        readonly Transform[] m_TabChip = new Transform[4];
        Texture2D m_PreviewTex, m_MotionTex;
        Sp01ShotRig m_Rig;
        bool m_Built, m_Open;
        int m_Tab;
        float m_NextPreview;
        int? m_LastPreviewHash;
        bool m_WasPlaying;
        Sp01Performance m_Performance;
        public int PreviewRenderCount { get; private set; }

        public bool IsOpen => m_Open;
        public string LastNote { get; private set; } = "剪辑台：未打开";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (FindAnyObjectByType<Sp01EditDesk>() != null) return;
            // Inherit the studio palette. Opening a desk must not retheme other windows.
            new GameObject("[Sp01EditDesk]").AddComponent<Sp01EditDesk>();
        }

        void Update()
        {
            if (!m_Built) Build();
            if (m_Root == null) return;
            // 出片/抓帧期间必须让路：否则每帧把自己设回可见，成片里会拍进剪辑台卡面。
            if (Sp01CaptureIsolation.Suppressed)
            {
                if (m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(false);
                return;
            }
            // 成片回放期间也让路：回放屏就在眼前 0.48m，剪辑台卡面会压住画面上缘（2026-12-14 实测）。
            if (Sp01ExportBridge.ReviewActive)
            {
                if (m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(false);
                return;
            }
            if (m_Root.gameObject.activeSelf != m_Open)
            {
                m_Root.gameObject.SetActive(m_Open);
                if (m_Open) InvalidatePreview(); // Returning after capture isolation needs a fresh binding.
            }
            if (!m_Open) { m_DeviceEnsured = false; return; }
            if (Application.isMobilePlatform && !m_DeviceEnsured)
            {
                m_DeviceEnsured = true;
                EnsureDeviceTree();
            }
            if (!draggingFrame) Follow();
            Tick();
        }

        bool m_DeviceEnsured;

        /// <summary>设备端补登记剪辑台当前可见子树：只登记激活链上的物体，隐藏页签在切到时再登记。
        /// 隐藏的 UI 和数据标签不参与补登记。</summary>
        void EnsureDeviceTree()
        {
            if (m_Root == null) return;
            EnsureDeviceSubtree(m_Root);
        }

        int EnsureDeviceSubtree(Transform root)
        {
            if (root == null) return 0;
            int newly = 0;
            var all = root.GetComponentsInChildren<Transform>(false);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                if (Sp01DeviceRegister.IsRegistered(t.gameObject)) continue;
                if (Sp01DeviceRegister.Ensure(t.gameObject)) newly++;
            }
            if (newly > 0) Debug.Log("[SP01DESK] device registered=" + newly + " root=" + root.name);
            return newly;
        }

        void Follow()
        {
            if (Application.isMobilePlatform)
            {
                // 设备端是窗口（2.4m 空间盒）：按真实头位前推会落到盒外被裁掉或显得极小。
                // 与引导首页同一口径，固定在空间盒朝向观众一面（本地 -z 侧）并按 1.72 倍放。
                var vol = Sp01Root.Instance != null ? Sp01Root.Instance.Volume : null;
                if (vol != null)
                {
                    // Keep the bottom timeline and toolbar above the tabletop. The old
                    // y=+0.05 placement let the stage occlude the lower two rows.
                    Vector3 boxGoal = vol.transform.position + new Vector3(0f, 0.42f, -0.72f);
                    m_Root.position = Vector3.Lerp(m_Root.position, boxGoal, 0.45f);
                    m_Root.rotation = Quaternion.Slerp(m_Root.rotation, vol.transform.rotation, 0.45f);
                    return;
                }
            }
            var cam = Camera.main;
            if (cam == null) return;
            var eye = cam.transform;
            if (framing)
            {
                // Leave headroom for both the title and the scrub bar in a 45-degree view.
                var center = eye.position + eye.forward * 1.21f - eye.right * (spatial ? 0f : .098f);
                m_Root.SetPositionAndRotation(center, eye.rotation);
                return;
            }
            Vector3 want = eye.position + eye.forward * distance + -eye.up * drop;
            m_Root.position = Vector3.Lerp(m_Root.position, want, 0.45f);
            var dir = m_Root.position - eye.position;
            if (dir.sqrMagnitude < 0.0001f) return;
            m_Root.rotation = Quaternion.Slerp(m_Root.rotation,
                Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(-pitch * .25f, 0f, 0f), 0.35f);
        }

        /// <summary>开/关剪辑台。打开时收起工具条把整屏让给四张卡，并重抓关键帧与胶片条。</summary>
        public string Toggle()
        {
            if (framing) SetFraming(false);
            m_Open = !m_Open;
            LastNote = m_Open ? "剪辑台：已打开" : "剪辑台：已收起";
            SyncRail();
            if (m_Open && m_Built) Refresh();
            else if (!m_Open) { Sp01Session.Playing = false; FindAnyObjectByType<Sp01Performance>()?.Restore(); }
            return LastNote;
        }

        void SyncRail()
        {
            var rail = FindAnyObjectByType<Sp01ToolRail>();
            if (rail != null) rail.SetVisible(!m_Open);
        }

        public string Handle(string commandId)
        {
            if (commandId.StartsWith("ACT_DESK_FRAME")) return LastNote = FrameCommand(commandId);
            if (commandId == "ACT_DESK_CLOSE") { if (framing) SetFraming(false); m_Open = false; Sp01Session.Playing = false; FindAnyObjectByType<Sp01Performance>()?.Restore(); SyncRail(); LastNote = "剪辑台：已收起"; return LastNote; }
            if (commandId.StartsWith("ACT_DESK_TAB_"))
            {
                int i;
                if (!int.TryParse(commandId.Substring(13), out i) || i < 0 || i >= m_TabBody.Length) return "剪辑台：页签无效";
                m_Tab = i;
                for (int k = 0; k < m_TabBody.Length; k++)
                {
                    if (m_TabBody[k] != null) m_TabBody[k].gameObject.SetActive(k == i);
                    var st = m_TabChip[k] != null ? m_TabChip[k].GetComponent<Sp01ChipState>() : null;
                    if (st != null) st.selected = k == i;
                }
                if (Application.isMobilePlatform && m_TabBody[i] != null) EnsureDeviceSubtree(m_TabBody[i]);
                return "剪辑台：素材页签 " + i;
            }
            float dur = Mathf.Max(0.1f, Sp01Session.Duration);
            // 镜头序列：排顺序、清空、整条出片。顺序落进项目文档，导出时按段硬切。
            if (commandId == "ACT_DESK_SEQ_ADD_A" || commandId == "ACT_DESK_SEQ_ADD_B")
            {
                string cam = commandId.EndsWith("_A") ? "A" : "B";
                float full = 0f;
                if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
                if (m_Rig != null)
                {
                    var dto = m_Rig.LoadShot(cam);
                    full = dto != null && dto.cameraTrajectory != null ? dto.cameraTrajectory.duration : 0f;
                }
                string note = Sp01Sequence.Add(cam, full);
                if (m_SeqTxt != null) m_SeqTxt.text = note;
                return "剪辑台：" + note;
            }
            if (commandId == "ACT_DESK_SEQ_ADD_CAM")
            {
                // 素材库拖出来的相机也要能进序列：按它自己的实体 ID 排段，出片时用它自己已存的轨迹。
                var tools = FindAnyObjectByType<Sp01WorldTools>();
                var item = tools != null && tools.Current != null ? tools.Current.GetComponent<Sp01CameraItem>() : null;
                if (item == null) return "剪辑台：先在沙盘里点选一台从素材库拖出来的相机";
                string id = item.GetComponent<Sp01Piece>()?.pieceId;
                if (string.IsNullOrEmpty(id)) return "剪辑台：这台相机没有实体 ID";
                if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
                var dto = m_Rig != null ? m_Rig.LoadShot(id) : null;
                if (dto == null || dto.cameraTrajectory == null || dto.cameraTrajectory.samples == null || dto.cameraTrajectory.samples.Count == 0)
                    return "剪辑台：这台相机还没有拍过镜头，先开拍再点「停止」";
                string note2 = Sp01Sequence.Add(id, dto.cameraTrajectory.duration);
                if (m_SeqTxt != null) m_SeqTxt.text = note2;
                return "剪辑台：" + note2;
            }
            if (commandId == "ACT_DESK_SEQ_UP")
            {
                string note = Sp01Sequence.MoveLastUp();
                if (m_SeqTxt != null) m_SeqTxt.text = note;
                return "剪辑台：" + note;
            }
            if (commandId == "ACT_DESK_SEQ_DOWN")
            {
                string note = Sp01Sequence.MoveFirstDown();
                if (m_SeqTxt != null) m_SeqTxt.text = note;
                return "剪辑台：" + note;
            }
            if (commandId == "ACT_DESK_SEQ_TRIM_HEAD")
            {
                string note = Sp01Sequence.TrimLastStart();
                if (m_SeqTxt != null) m_SeqTxt.text = note;
                return "剪辑台：" + note;
            }
            if (commandId == "ACT_DESK_SEQ_TAKE")
            {
                // 换一条 Take：只改「末段读哪一条记录」，历史 revision 一条都不动。
                var seqNow = Sp01Sequence.Load();
                if (seqNow.segments.Count == 0) return "剪辑台：序列为空";
                var lastSeg = seqNow.segments[seqNow.segments.Count - 1];
                if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
                if (m_Rig == null) return "剪辑台：没有机位数据";
                m_Rig.LoadShot(lastSeg.cam);
                int count = m_Rig.LastMatchCount;
                if (count <= 1) return "剪辑台：这台相机只有 1 条 Take，先重拍一条再换";
                string note = Sp01Sequence.CycleLastTake(count);
                if (m_SeqTxt != null) m_SeqTxt.text = note;
                // 0.2.4：换 Take 不只是改文字——把选中的那条 revision 真正装回机位，
                // 预览、时长与后续回看/粗剪都读用户明确选中的版本（历史 revision 一条不动）。
                var seqSel = Sp01Sequence.Load();
                var segSel = seqSel.segments.Count > 0 ? seqSel.segments[seqSel.segments.Count - 1] : null;
                if (segSel != null && (segSel.cam == "A" || segSel.cam == "B"))
                {
                    var picked = m_Rig.LoadShot(segSel.cam, segSel.take);
                    var trajSel = picked != null && picked.cameraTrajectory != null
                        ? CameraTrajectory.FromDto(picked.cameraTrajectory) : null;
                    if (trajSel != null && trajSel.Count > 0)
                    {
                        m_Rig.ApplyTrajectory(segSel.cam, trajSel, false);
                        Sp01Session.Duration = Mathf.Max(1f, trajSel.totalDuration);
                        Sp01Session.Playhead = 0f;
                        InvalidatePreview();
                        note += " · 已载入 r" + picked.revision;
                    }
                }
                return "剪辑台：" + note;
            }
            if (commandId == "ACT_DESK_SEQ_CLEAR")
            {
                string note = Sp01Sequence.Clear();
                if (m_SeqTxt != null) m_SeqTxt.text = note;
                return "剪辑台：" + note;
            }
            if (commandId == "ACT_DESK_SEQ_DEL")
            {
                string note = Sp01Sequence.RemoveLast();
                if (m_SeqTxt != null) m_SeqTxt.text = note;
                return "剪辑台：" + note;
            }
            if (commandId == "ACT_DESK_SEQ_TRIM")
            {
                string note = Sp01Sequence.TrimLast();
                if (m_SeqTxt != null) m_SeqTxt.text = note;
                return "剪辑台：" + note;
            }
            if (commandId == "ACT_DESK_SEQ_EXPORT")
            {
                var ex = FindAnyObjectByType<Sp01ExportBridge>();
                if (ex == null) return "剪辑台：没有导出组件";
                ex.ExportSequence();
                return "剪辑台：序列出片中";
            }
            // 镜头缩略图：0/1 是 A 机起止，2/3 是 B 机起止。点哪张就切到那台机位并跳到那一端。
            if (commandId.StartsWith("ACT_DESK_KEY_"))
            {
                int key;
                if (!int.TryParse(commandId.Substring(13), out key) || key < 0 || key > 3) return "剪辑台：镜头缩略图无效";
                if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
                if (m_Rig == null) return "剪辑台：没有机位";
                string cam = key < 2 ? "A" : "B";
                bool atEnd = key % 2 == 1;
                Sp01Session.Playing = false;
                if (!m_Rig.Cut(cam, atEnd ? m_Rig.bDuration : 0f)) return "剪辑台：切到 " + cam + " 机失败";
                Sp01Session.SyncFromRig(m_Rig);
                Sp01Session.Playhead = atEnd ? Mathf.Max(0.1f, Sp01Session.Duration) : 0f;
                Seek();
                Refresh();
                return "剪辑台：" + cam + " 机 · " + (atEnd ? "终点" : "起点");
            }
            // 检查器可调：视角与时长。视角走导演链（压撤销栈 + 判主体出画），时长只重建 B 轨。
            if (commandId == "ACT_DESK_FOV_DEC" || commandId == "ACT_DESK_FOV_INC")
            {
                var dir = FindAnyObjectByType<Sp01TakeDirector>();
                if (dir == null) return "剪辑台：没有导演链";
                if (!dir.NudgeActive(commandId == "ACT_DESK_FOV_INC" ? 2f : -2f)) return "剪辑台：改视角失败";
                Refresh();
                return "剪辑台：视角 · " + dir.LastVerdict;
            }
            if (commandId == "ACT_DESK_DUR_DEC" || commandId == "ACT_DESK_DUR_INC")
            {
                if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
                if (m_Rig == null) return "剪辑台：没有机位";
                float next = Mathf.Clamp(m_Rig.bDuration + (commandId == "ACT_DESK_DUR_INC" ? 0.5f : -0.5f), 0.5f, 120f);
                if (Mathf.Approximately(next, m_Rig.bDuration)) return "剪辑台：时长已到边界";
                m_Rig.bDuration = next;
                m_Rig.RebuildBOnly();
                FindAnyObjectByType<Sp01TakeDirector>()?.MarkDirty("B");
                Refresh();
                return "剪辑台：时长 " + next.ToString("F1") + "s";
            }
            if (commandId == "ACT_DESK_START") { Sp01Session.Playhead = 0f; Sp01Session.Playing = false; Seek(); return "剪辑台：回到起点"; }
            if (commandId == "ACT_DESK_END") { Sp01Session.Playhead = dur; Sp01Session.Playing = false; Seek(); return "剪辑台：跳到终点"; }
            if (commandId == "ACT_DESK_PLAY")
            {
                if (Sp01Session.Playhead >= dur) Sp01Session.Playhead = 0f;
                Sp01Session.Playing = !Sp01Session.Playing;
                if (!Sp01Session.Playing && Sp01Session.Playhead <= 0.01f) FindAnyObjectByType<Sp01Performance>()?.Restore();
                return Sp01Session.Playing ? "剪辑台：播放" : "剪辑台：暂停";
            }
            return "剪辑台：未知命令";
        }

        void Seek()
        {
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            if (m_Rig == null) return;
            float u = Mathf.Clamp01(Sp01Session.Playhead / Mathf.Max(0.1f, Sp01Session.Duration));
            if (!m_Performance) m_Performance = FindAnyObjectByType<Sp01Performance>();
            if (m_Performance && m_Performance.IsReady) m_Performance.ApplyAt(u);
            m_Rig.PlayTo(u);
            m_NextPreview = 0f;
        }

        void Tick()
        {
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            Sp01Session.SyncFromRig(m_Rig);
            float dur = Mathf.Max(0.1f, Sp01Session.Duration);
            bool playing = Sp01Session.Playing;
            if (playing != m_WasPlaying) InvalidatePreview();
            if (playing || (m_WasPlaying && Sp01Session.Playhead >= dur))
            {
                float u = Mathf.Clamp01(Sp01Session.Playhead / dur);
                if (!m_Performance) m_Performance = FindAnyObjectByType<Sp01Performance>();
                if (m_Performance && m_Performance.IsReady) m_Performance.ApplyAt(u);
                if (m_Rig != null) m_Rig.PlayTo(u);
            }
            m_WasPlaying = playing;
            float k = Mathf.Clamp01(Sp01Session.Playhead / dur);
            if (framing) { TickFrame(k); return; }
            if (m_Playhead != null) m_Playhead.localPosition = new Vector3(kLaneX0 + k * kLaneW, Application.isMobilePlatform ? -0.164f : -0.190f, -0.003f);
            if (m_Fill != null)
            {
                m_Fill.localScale = new Vector3(Mathf.Max(0.002f, kFillW * k), kFillH, 1f);
                m_Fill.localPosition = new Vector3(kFillX0 + kFillW * k * 0.5f, kFillY, -0.002f);
            }
            float fov = m_Rig != null && m_Rig.filmCamera != null ? m_Rig.filmCamera.fieldOfView : 52f;
            string shotLabel = Sp01Session.Shot;
            if (Application.isMobilePlatform && shotLabel != null && shotLabel.Length > 18)
                shotLabel = shotLabel.Substring(0, 17) + "…";
            if (m_Title != null) m_Title.text = shotLabel;
            if (m_ClipName != null) m_ClipName.text = shotLabel;
            if (m_Time != null) m_Time.text = Sp01Session.Timecode() + " / " + dur.ToString("F1") + "s";
            if (m_State != null) m_State.text = Sp01Session.Playing ? "播放中" : "已暂停";
            if (m_Cam != null) m_Cam.text = Sp01Session.Cam;
            if (m_Fov != null) m_Fov.text = fov.ToString("F1") + "°";
            if (m_Focal != null) m_Focal.text = (18f / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad)).ToString("F0") + "mm";
            if (m_Dur != null) m_Dur.text = dur.ToString("F1") + "s";
            for (int i = 0; i < m_Ruler.Length; i++)
                if (m_Ruler[i] != null) m_Ruler[i].text = (dur * i / (m_Ruler.Length - 1f)).ToString("F1") + "s";
            if (m_SceneTxt != null) m_SceneTxt.text = SceneText();
            if (m_AssetTxt != null) m_AssetTxt.text = AssetText();
            if (PreviewDue()) RenderPreview();
        }

        void InvalidatePreview()
        {
            m_LastPreviewHash = null;
            m_NextPreview = 0f;
        }

        bool PreviewDue(float outer = 0f)
        {
            float now = Time.unscaledTime;
            if (!m_Rig || !m_Rig.filmCamera || now < m_NextPreview) return false;
            int sig = unchecked(PreviewSignature() * 31 + Mathf.RoundToInt(outer * 10000f));
            if (sig == m_LastPreviewHash) return false;
            m_LastPreviewHash = sig;
            float period = Sp01Session.Playing ? (Application.isMobilePlatform ? .08f : .05f) : .1f;
            if (framing && spatial) period = Mathf.Max(period, .2f);
            if (m_NextPreview <= 0f || now - m_NextPreview >= period) m_NextPreview = now;
            m_NextPreview += period;
            return true;
        }

        Texture2D PreviewBuffer(ref Texture2D still, int width, int height)
        {
            // The flat framing screen and the timeline are mutually exclusive.
            if (Application.isMobilePlatform && Sp01Session.Playing)
            {
                if (!m_MotionTex) m_MotionTex = new Texture2D(288, 162, TextureFormat.RGBA32, false);
                return m_MotionTex;
            }
            if (!still) still = new Texture2D(width, height, TextureFormat.RGBA32, false);
            return still;
        }

        void RenderPreview()
        {
            if (m_Rig == null || m_Rig.filmCamera == null || m_Preview == null) return;
            var pixels = PreviewBuffer(ref m_PreviewTex, 640, 360);
            var fit = V5.V5ProductionAspectAndDeliver.Fit(kFillW, .191f);
            if (!SnapInto(pixels, V5.V5ProductionAspectAndDeliver.Aspect)) return;
            Sp01RailGfx.Resize(m_Preview, fit);
            ShowView(m_Preview, pixels);
        }

        Texture2D Grab(string camId, float u, int w, int h)
        {
            if (m_Rig == null) return null;
            var traj = m_Rig.TrajectoryOf(camId);
            if (traj == null || traj.Count == 0) return null;
            string active = m_Rig.ActiveCamera; float back = m_Rig.Playhead;
            m_Rig.EvaluateAt(traj, u * traj.totalDuration, out var pos, out var rot, out var fov);
            m_Rig.ApplyPlacement(pos, rot, fov);
            var tex = Snap(w, h);
            m_Rig.Cut(active, back);
            return tex;
        }

        Texture2D Snap(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            return SnapInto(tex) ? tex : null;
        }

        /// <summary>把拍摄机当前画面抓进一张已有纹理（不新开纹理，避免播放时反复分配）。</summary>
        bool SnapInto(Texture2D tex, float aspect = 0f, int sector = -1)
        {
            var cam = m_Rig != null ? m_Rig.filmCamera : null;
            if (cam == null || tex == null) return false;
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 16);
            var prev = cam.targetTexture; bool was = cam.enabled; int mask = cam.cullingMask;
            var before = RenderTexture.active;
            var rotation = cam.transform.rotation;
            float oldAspect = cam.aspect, oldFov = cam.fieldOfView;
            try
            {
                cam.targetTexture = rt;
                cam.cullingMask = mask & ~(1 << kUiLayer);
                cam.aspect = aspect > 0 ? aspect : tex.width / (float)tex.height;
                if (sector >= 0)
                {
                    // Three rectilinear 60 degree square views about the same optical centre.
                    cam.transform.rotation = rotation * Quaternion.Euler(0, 60f * (sector - 1), 0);
                    cam.fieldOfView = 60f;
                }
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0f, 0f, tex.width, tex.height), 0, 0, false);
                if (Application.isMobilePlatform) Sp01MonitorStill.LiftExposure(tex);
                tex.Apply(false);
                PreviewRenderCount++;
            }
            finally
            {
                if (sector >= 0) { cam.transform.rotation = rotation; cam.fieldOfView = oldFov; }
                cam.targetTexture = prev;
                cam.aspect = oldAspect;
                cam.cullingMask = mask;
                cam.enabled = was;
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(rt);
            }
            return true;
        }

        /// <summary>打开时重抓关键帧与胶片条（真实渲染，不留旧图）。</summary>
        void Refresh()
        {
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            for (int i = 0; i < 4; i++) Apply(m_KeyQuad[i], Grab(i < 2 ? "A" : "B", i % 2 == 0 ? 0f : 1f, 320, 180));
            string cam = m_Rig != null ? m_Rig.ActiveCamera : "A";
            for (int i = 0; i < 6; i++) Apply(m_StripQuad[i], Grab(cam, i / 5f, 320, 180));
            Apply(m_ClipQuad, Grab(cam, 0f, 320, 180));
            if (m_SeqTxt != null) m_SeqTxt.text = Sp01Sequence.Describe();
            InvalidatePreview();
        }

        int PreviewSignature()
        {
            unchecked
            {
                int h = UnifiedProjectState.Current.SceneRevision;
                h = h * 31 + Mathf.RoundToInt(Sp01Session.Playhead * 100f);
                h = h * 31 + Mathf.RoundToInt(V5.V5ProductionAspectAndDeliver.Aspect * 1000f);
                if (m_Rig != null)
                {
                    h = h * 31 + (m_Rig.ActiveCamera != null ? m_Rig.ActiveCamera.GetHashCode() : 0);
                    if (m_Rig.filmCamera != null)
                    {
                        var t = m_Rig.filmCamera.transform;
                        var p = t.position;
                        var e = t.eulerAngles;
                        h = h * 31 + Mathf.RoundToInt(p.x * 1000f);
                        h = h * 31 + Mathf.RoundToInt(p.y * 1000f);
                        h = h * 31 + Mathf.RoundToInt(p.z * 1000f);
                        h = h * 31 + Mathf.RoundToInt(e.x * 100f);
                        h = h * 31 + Mathf.RoundToInt(e.y * 100f);
                        h = h * 31 + Mathf.RoundToInt(e.z * 100f);
                        h = h * 31 + Mathf.RoundToInt(m_Rig.filmCamera.fieldOfView * 100f);
                    }
                }
                return h;
            }
        }

        static void Apply(Transform quad, Texture tex)
        {
            var mr = quad != null ? quad.GetComponent<MeshRenderer>() : null;
            var m = mr != null ? mr.sharedMaterial : null;
            if (m == null || tex == null) return;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            // 槽位初始是深色空槽，贴上真实画面后必须把底色换回白，否则贴图会被乘暗。
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
        }
    }
}
