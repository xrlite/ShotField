// 1:1 现场片场：把主相机放进"片中机"的位姿，导演就是站在演员面前的那个人。
// 为什么不做成第五张卡：施工令 §08 要的是「演员、道具、身体表演和摄影机是主体」，
// 那是视角问题不是窗口问题 —— 换窗口不如换眼睛。进出都记原位姿，随时能退回沙盘俯瞰。
// 边界：只动主相机与 UI 可见性，不动项目状态、不改片中机本身。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01OnSite : MonoBehaviour
    {
        public bool Inside { get; private set; }
        public string LastNote { get; private set; } = "idle";

        private Sp01WorkspaceHost _host;
        private Vector3 _homePos;
        private Quaternion _homeRot;
        private bool _hasHome;

        public void Bind(Sp01WorkspaceHost host) { _host = host; }

        /// <summary>走进 1:1 片场：切到 Full Space 真实尺度并收起工作台 UI。</summary>
        public bool Enter()
        {
            if (Inside || Sp01ToolRail.Recording) return false;
            var cam = UnityEngine.Camera.main;
            if (cam == null) { LastNote = "无主相机"; return false; }
            if (!_hasHome)
            {
                _homePos = cam.transform.position;
                _homeRot = cam.transform.rotation;
                _hasHome = true;
            }
            SetChrome(false);
            var sr = Object.FindAnyObjectByType<ScaleRig>();
            if (sr != null) sr.ApplyInstant(true);
            else
            {
                var shot = ShotCam();
                if (shot != null) cam.transform.SetPositionAndRotation(shot.position + new Vector3(-0.11f, 0.02f, 0f), shot.rotation);
            }
            Inside = true;
            if (Application.isMobilePlatform) _probe = 1.2f;
            ShowReturn(true);
            LastNote = "1:1 片场";
            return true;
        }

        /// <summary>退回沙盘：切回 Shared Space 沙盘尺度与原视角、恢复 UI。</summary>
        public bool Exit()
        {
            if (!Inside || Sp01ToolRail.Recording || Sp01ExportBridge.FilmBusy) return false;
            var sr = Object.FindAnyObjectByType<ScaleRig>();
            if (sr != null) sr.ApplyInstant(false);
            var cam = UnityEngine.Camera.main;
            if (cam != null && _hasHome && sr == null) cam.transform.SetPositionAndRotation(_homePos, _homeRot);
            SetChrome(true);
            ShowReturn(false);
            Inside = false;
            LastNote = "回到沙盘";
            return true;
        }

        public bool Toggle() { return Inside ? Exit() : Enter(); }

        /// <summary>Tab / ScaleRig 这条路只在改相机，界面收放统一在 ScaleRig 判定后回调这里。
        /// 只做可见性同步，不重复搬相机，避免两套位姿互相打。</summary>
        public void SyncFromScale(bool inside)
        {
            ShareCast(inside);
            Inside = inside;
            if (Application.isMobilePlatform) _probe = inside ? 1.2f : -1f;
            SetChrome(!inside);
            ShowReturn(inside);
            LastNote = inside ? "1:1 片场（尺度杆）" : "回到沙盘（尺度杆）";
            // 尺度杆（Tab / 空间通道）这条入口此前只更新 LastNote，状态行不写回执，用户看不到反馈。
            var ch = FindAnyObjectByType<Sp01SpatialChannel>();
            if (ch != null) ch.FeedbackText = LastNote;
        }

        // ScaleRig swaps both sets immediately after this callback. Keep the original actors
        // under their common stage during the swap, without copying or editing any take.
        Transform _cast, _home;
        int _index;
        void ShareCast(bool inside)
        {
            if (!inside)
            {
                if (_cast && _home && _cast.parent == _home.parent)
                {
                    _cast.SetParent(_home, true);
                    _cast.SetSiblingIndex(_index);
                }
                _cast = _home = null;
                return;
            }
            if (_cast) return;
            var rig = FindAnyObjectByType<ScaleRig>();
            if (!rig || !rig.stage || !rig.stage.Find("EnvStore")) return;
            var cast = rig.stage.Find("Set_FiveMao/Cast");
            if (!cast || !cast.gameObject.activeInHierarchy) return;
            _home = cast.parent;
            _index = cast.GetSiblingIndex();
            _cast = cast;
            // 主演在 1:1 里要留在场：整棵 cast 挂到 stage 下，才不会被 Set_FiveMao 一起关掉。
            // 机位不再按演员间距离反推——那套偏移在 1:1 里把导演推到了店背后（见 ScaleRig.Framing.cs 头注）。
            cast.SetParent(rig.stage, true);
        }
        void OnDestroy() { if (_cast && _home && _home.gameObject.scene.isLoaded) ShareCast(false); }

        private Transform _exitBtn;
        float _probe = -1f;

        /// <summary>设备端取证：进入 1:1 满 1.2 秒后打一次「镜头前有哪些渲染器」。</summary>
        void ProbeIfDue()
        {
            if (!Application.isMobilePlatform || _probe < 0f) return;
            _probe -= Time.unscaledDeltaTime;
            if (_probe > 0f) return;
            _probe = -1f;
            Sp01DeviceDiag.Near(Camera.main, 3f);
        }

        /// <summary>
        /// 片场里的空间退出口：优先在视线右下，避开布景，点它即回沙盘。
        /// 为什么只放一枚：§08 要求「进入片场后不得重新出现一套固定菜单」，
        /// 返回与工具条的开拍键共存，录制时仅保留停止。
        /// </summary>
        private void ShowReturn(bool on)
        {
            if (V5.V5StudioShellBridge.OwnsOnSiteHud) on = false;
            if (!on) { if (_exitBtn != null) _exitBtn.gameObject.SetActive(false); return; }
            // 设备端退出口由工具条自己的「回沙盘」槽位承担：独立按钮的碰撞体不跟着移动，实测点不到。
            if (Application.isMobilePlatform) return;
            var cam = UnityEngine.Camera.main;
            if (cam == null) return;
            if (_exitBtn == null)
            {
                var go = new GameObject("OnSite_Return");
                _exitBtn = go.transform;
                // 走统一按钮图元：底板与文字都取令牌色。原先是硬编码深色面 + 令牌文字，
                // 亮色主题下文字变深石墨 → 黑底黑字，实测「回沙盘」几乎读不出来。
                Sp01RailGfx.Chip(_exitBtn, "Face", Vector3.zero, new Vector2(0.20f, 0.058f), "回沙盘",
                                 "ACT_ONSITE", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary);
                // 设备端工具条整体放大 1.65 倍，退出口要跟上才读得清。
                if (Application.isMobilePlatform) _exitBtn.localScale = Vector3.one * 1.6f;
            }
            _exitBtn.gameObject.SetActive(true);
        }

        void LateUpdate()
        {
            if (!Inside || !_exitBtn || !_exitBtn.gameObject.activeSelf) return;
            var cam = UnityEngine.Camera.main;
            if (!cam) return;
            // 设备上 1:1 仍是窗口：按真实头摆会落在窗口外被裁掉（2026-12-15 实测「回沙盘」看不见也点不到）。
            var eye = Sp01UiAnchor.Of(cam);
            if (eye == null) eye = cam.transform;
            // 贴在开拍键右侧、同深度：原先按「头位 + 5 个候选偏移 + 遮挡检测」摆，
            // 设备上代理头被夹进窗口后候选会落回开拍键身上，实测「回沙盘」被开拍键整块盖住。
            var key = GameObject.Find("Sp01ToolRail/Btn_ACT_START");
            var basePos = key != null ? key.transform.position
                                      : eye.position + eye.rotation * new Vector3(0f, -.152f, .594f);
            var pos = basePos + eye.rotation * Vector3.right * 0.36f;
            _exitBtn.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye.position, eye.up));
        }

        private void SetChrome(bool on)
        {
            var ws = transform.Find("[Sp01Workspace_Root]");
            if (ws != null) ws.gameObject.SetActive(on);
            // 审片条只在审片布局里该出现：从 1:1 退回沙盘时无脑打开，会把播放/进度/叉
            // 一条播放器留在沙盘上（实测回沙盘后 ACT_PLAY/ACT_SEEK/ACT_EXITREVIEW 又冒出来）。
            var rb = transform.Find("[Sp01ReviewBar]");
            if (rb != null)
            {
                var host = GetComponent<Sp01WorkspaceHost>();
                bool review = host != null && host.Current == Sp01WorkspaceHost.Mode.Review;
                rb.gameObject.SetActive(on && review);
            }
            var rail = GetComponent<Sp01ToolRail>();
            if (rail != null)
            {
                rail.PresentOnSite(!on);
                // V5 产品体验接管后，1:1 的高频条已自带「回沙盘 / 表演与画幅」，旧九键工具条退场，避免压在底部高频条上。
                bool v5 = V5.V5StudioShellBridge.Instance != null && V5.V5StudioShellBridge.Instance.Experience != null
                          && !Sp01Projects.Home;
                if (v5) rail.SetVisible(false);
            }
        }

        /// <summary>片中机优先取 Sp01ShotRig 当前拍摄机，再兜底找 SP01ShotCam。</summary>
        private static Transform ShotCam()
        {
            var rig = Object.FindAnyObjectByType<Sp01ShotRig>();
            if (rig != null && rig.filmCamera != null) return rig.filmCamera.transform;
            return GameObject.Find("Stage/SP01ShotCam")?.transform;
        }

        private void Update()
        {
            ProbeIfDue();
            if (Inside && _exitBtn != null)
            {
                bool enabledNow = !V5.V5StudioShellBridge.OwnsOnSiteHud &&
                    !Sp01ToolRail.Recording && !Sp01ExportBridge.FilmBusy;
                if (_exitBtn.gameObject.activeSelf != enabledNow) _exitBtn.gameObject.SetActive(enabledNow);
            }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.digit4Key.wasPressedThisFrame) Enter();

        }
    }
}
