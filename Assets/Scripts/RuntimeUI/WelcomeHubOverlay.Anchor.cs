using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 面板锁位（C-1）：hub 淡入结束后锁世界坐标，此后只有两种情况平滑重贴——
    /// 水平视角偏离 &gt; 45° 持续 0.8s，或头部相对锁定时刻锚点位移 &gt; 1.5m。
    /// 单独成文件：主文件守 200 行预算（照抄 ScaleToggleCapsule.Suppress 的 partial 拆法）。
    /// 判定全是静态纯函数，不依赖协程状态，可脱离运行时单测。
    /// </summary>
    public sealed partial class WelcomeHubOverlay
    {
        /// <summary>
        /// 面板距头部的前向距离（米）。
        /// 2026-11-29 视觉轮：1.25 → <b>1.45</b>（后退 0.2 m）。依据：首屏 86% 的亮像素落在面板 ROI，
        /// 沙盘只占 7.5%；后退让面板在画面上收缩，把画面中下部让给「台面上正在发生的世界」。
        /// 字号未动（16pt 底线），内容未删。
        /// </summary>
        public const float AnchorDistance = 1.45f;
        /// <summary>
        /// 面板相对视平线的抬高（米）。
        /// 2026-11-29 视觉轮：0.08 → <b>0.16</b>（抬高下沿约 0.08 m），让面板下沿与沙盘 ROI 之间留出净空。
        /// </summary>
        public const float AnchorEyeRise = 0.16f;
        /// <summary>视角偏离阈值（度）。杨亮 2026-11-28 13:33 拍板，勿改。</summary>
        public const float ReangleDegrees = 45f;
        /// <summary>偏离需连续持续的时长（秒），不到不重贴——甩一下头不该把面板闪走。</summary>
        public const float ReangleHoldSeconds = 0.8f;
        /// <summary>位移阈值（米）：走开这么远就够不到了。</summary>
        public const float ReplaceDistance = 1.5f;
        /// <summary>重贴过渡时长（秒），落在 0.3–0.4 区间；瞬移会让人失去空间定位。</summary>
        public const float ReposeSeconds = 0.35f;
        /// <summary>开场黑幕保持时长（秒），与 PlayIntro 共用同一份来源，别再写字面量。</summary>
        public const float IntroHoldSeconds = 1.2f;
        /// <summary>
        /// 追踪位姿有效的最小头高（米）。Build 期常读到 y=0（XR 位姿还没生效），低于此值一律当「未就绪」：
        /// 不跟头、不锁位、不做判定。
        /// </summary>
        public const float MinValidHeadY = 0.8f;
        /// <summary>
        /// 锁定后允许的垂直错位（米），超过就重贴——第三条重贴条件（与 45°/0.8s、1.5m 并列）。
        /// 2026-11-28 主理人裁定新增：yaw 与水平位移都看不见垂直方向的 1.75 m 错位。
        /// </summary>
        public const float MaxVerticalDrift = 0.5f;
        /// <summary>未锁位前的跟头阻尼，沿用旧实现，别改。</summary>
        private const float FollowLerp = 6f;

        private bool _anchorLocked;
        private bool _lockPending;
        private Vector3 _anchorHeadPosition;
        private float _offAngleSeconds;
        private bool _reposing;
        private float _reposeElapsed;
        private Vector3 _reposeFromPosition;
        private Quaternion _reposeFromRotation;
        private Vector3 _reposeToPosition;
        private Quaternion _reposeToRotation;

        // ── 纯判定（可单测，不碰 transform / Time） ──────────────────────

        // ── 运行时 ──────────────────────────────────────────────────────

        private void OnEnable() => Canvas.willRenderCanvases += OnWillRenderCanvases;
        private void OnDisable() => Canvas.willRenderCanvases -= OnWillRenderCanvases;

        private void OnWillRenderCanvases() => EnsureVisualInvariant();

        /// <summary>
        /// 高执行顺序兜底：Editor 的 XR 相机会被 fallback 禁用，Canvas 必须改绑当前主相机；
        /// 世界画布根缩放是可见性不变量，运行时被归零时立即恢复。设备端仍沿用锁位逻辑。
        /// </summary>
        private void LateUpdate() => EnsureVisualInvariant();

        private void EnsureVisualInvariant()
        {
            if (transform.localScale.sqrMagnitude < 1e-12f)
                transform.localScale = new Vector3(WorldScale, WorldScale, WorldScale);

            var canvas = GetComponent<Canvas>();
            var camera = Camera.main;
            if (canvas != null && camera != null && canvas.worldCamera != camera)
                canvas.worldCamera = camera;

            if (Application.isEditor && !UnityEngine.XR.XRSettings.isDeviceActive && camera != null)
            {
                // 编辑器俯视相机沿视线放面板会沉到桌面高度被沙盘遮挡；改用水平前向、略低于眼高，
                // 配合 20° 微俯机位让欢迎卡与沙盘同框；设备端水平视线不受此分支影响。
                Vector3 fwd = camera.transform.forward; fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                Vector3 target = camera.transform.position + fwd.normalized * AnchorDistance - Vector3.up * 0.10f;
                transform.position = target;
                Vector3 look = target - camera.transform.position;
                if (look.sqrMagnitude > 0.001f)
                    transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
            }
        }

        /// <summary>hub 淡入结束（射线刚打开）那一刻锁世界坐标：此时面板已在人眼前，之后不再跟脸动。</summary>
        private void LockAnchorHere()
        {
            // 位姿未就绪（Build 期常读到 y=0）就挂起锁位：锁在「面板还在爬升」的半路上，
            // 正是 2026-11-28 首屏 UI 跑到视野外那次事故的直接成因（HUBDIAG f30 vp.y=-0.752）。
            if (_head == null || !IsHeadPoseValid(_head.position)) { _lockPending = true; return; }
            LockNow();
        }

        private void LockNow()
        {
            _lockPending = false;
            _anchorLocked = true;
            _anchorHeadPosition = _head.position;
            _offAngleSeconds = 0f;
        }

        /// <summary>淡入 + 锁位：WelcomeHubReveal 的时序不动，只在它收尾时挂回调。</summary>
        private void PlayRevealThenLock()
        {
            var reveal = gameObject.AddComponent<WelcomeHubReveal>();
            reveal.OnRevealed = LockAnchorHere;
            reveal.Play();
        }

        /// <summary>[重置] 按钮：把面板召回正前方并重新锁定（走同一条 0.35s 平滑过渡，不瞬移）。</summary>
        public void RecallToFront()
        {
            if (_head == null || !IsHeadPoseValid(_head.position)) return;
            BeginRepose();
        }

        private void TickPanelPose(bool snap)
        {
            _diagFrame++;
            CheckEmulatorStartupPose();
            if (_diagFrame == 30 || _diagFrame == 150 || _diagFrame == 600) DiagPose(_diagFrame);
            if (snap) { FollowHead(true); return; }
            if (_reposing) { StepRepose(); return; }
            bool poseReady = _head != null && IsHeadPoseValid(_head.position);
            if (_lockPending)
            {
                if (!poseReady) return;
                FollowHead(true);   // 位姿刚就绪：先摆到位再锁，别锁在半路
                LockNow();
                return;
            }
            if (!_anchorLocked) { FollowHead(false); return; }
            if (!poseReady) return;   // 位姿丢了就不做判定，免得拿未就绪坐标去比
            float yaw = YawAngleTo(_head.forward, transform.position - _head.position);
            _offAngleSeconds = yaw > ReangleDegrees ? _offAngleSeconds + Time.deltaTime : 0f;
            if (ShouldRepose(_offAngleSeconds, IsOutOfRange(_head.position, _anchorHeadPosition))
                || IsVerticalDrift(transform.position, _head.position, _head.forward)) BeginRepose();
        }

        /// <summary>未锁位前的跟头；位姿未就绪时面板原地不动，等追踪位姿到位。</summary>
        private void FollowHead(bool immediate)
        {
            if (_head == null || !IsHeadPoseValid(_head.position)) return;
            Vector3 target = FrontOfHead(_head.position, _head.forward);
            transform.position = immediate ? target : Vector3.Lerp(transform.position, target, Time.deltaTime * FollowLerp);
            Vector3 look = transform.position - _head.position;
            if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
        }

        /// <summary>起一次重贴：记住起点与终点，锚点即刻更新到当前头部位置。</summary>
        private void BeginRepose()
        {
            if (_head == null || !IsHeadPoseValid(_head.position)) return;
            _reposeFromPosition = transform.position;
            _reposeFromRotation = transform.rotation;
            _reposeToPosition = FrontOfHead(_head.position, _head.forward);
            Vector3 look = _reposeToPosition - _head.position;
            _reposeToRotation = look.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(look.normalized, Vector3.up)
                : _reposeFromRotation;
            _reposeElapsed = 0f;
            _reposing = true;
            _anchorLocked = true;
            _anchorHeadPosition = _head.position;
            _offAngleSeconds = 0f;
        }

        private void StepRepose()
        {
            _reposeElapsed += Time.deltaTime;
            float k = ReposeSmooth(_reposeElapsed / ReposeSeconds);
            transform.position = Vector3.Lerp(_reposeFromPosition, _reposeToPosition, k);
            transform.rotation = Quaternion.Slerp(_reposeFromRotation, _reposeToRotation, k);
            if (_reposeElapsed >= ReposeSeconds)
            {
                transform.position = _reposeToPosition;
                transform.rotation = _reposeToRotation;
                _reposing = false;
            }
        }
    }
}
