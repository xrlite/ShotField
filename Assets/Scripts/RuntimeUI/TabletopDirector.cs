using UnityEngine;
using ShotField.Core;

namespace ShotField.RuntimeUI
{
    public partial class TabletopDirector : MonoBehaviour
    {
        public enum ScaleMode { Immersive1to1, TabletopMini }

        [Header("沙盘配置")]
        public ScaleMode currentMode = ScaleMode.TabletopMini;
        public float miniScale = 0.05f; // 1:20 缩放比
        public Transform tabletopAnchor; // 沙盘桌面中心锚点

        [Header("片场与沙盘根节点")]
        public Transform sceneRoot1to1;
        public Transform tabletopProxyRoot;
        internal EditableCaseStage CaseStage { get; private set; }

        internal void SetCaseStage(EditableCaseStage stage)
        {
            UpdateTabletopNavigation(false);
            CaseStage = stage;
            SetTabletopActive(currentMode == ScaleMode.TabletopMini);
            NotifyStageChanged();
        }

        [Header("相机与观察者")]
        public Transform observerCamera;

        [Header("1:1 默认机位")]
        public bool useImmersiveDefaultPose = true;
        public Vector3 immersiveDefaultPosition = new Vector3(1.05f, 1.60f, 0.10f);
        public Vector3 immersiveDefaultLookAt = new Vector3(0.90f, 0.85f, 2.40f);
        // 默认留空：1:1 场景里本来就有 PrevisCast_A_Red / B_Blue 两名演员（Gate2 上限「≤2」）。
        // 只有在该场景确实一个演员都没有时才需要填名字，避免把演员数顶超。
        public string immersiveDefaultActorName = "";

        private bool hasSavedPose;
        private Vector3 savedImmersivePos;
        private Quaternion savedImmersiveRot;

        /// <summary>最近一次模式切换的可读说明，便于排查是否误动了头显相机。</summary>
        public string LastModeNote { get; private set; } = "";

        public Transform TabletopAnchor
        {
            get
            {
                if (tabletopAnchor == null)
                {
                    var anchorGo = new GameObject("TabletopAnchor");
                    anchorGo.transform.SetParent(transform);
                    anchorGo.transform.SetPositionAndRotation(new Vector3(0, 0.8f, 1.2f), Quaternion.identity);
                    tabletopAnchor = anchorGo.transform;
                }
                return tabletopAnchor;
            }
        }

        void Awake()
        {
            _ = TabletopAnchor;
            SetTabletopActive(currentMode == ScaleMode.TabletopMini);
            NotifyScaleModeChanged(force: true);
        }

        public void SwitchMode(ScaleMode targetMode)
        {
            // 只记「用户进入项目之后、模式真的变了」的切换：启动阶段的切换属于摆位，不算用户意图。
            if (WelcomeHubOverlay.HasEnteredProject && currentMode != targetMode)
                WelcomeHubProjectState.SaveLastMode1to1(targetMode == ScaleMode.Immersive1to1);
            if (currentMode == targetMode)
            {
                // 允许测试/运行时在 Awake 之后才绑定根节点与观察相机；
                // 首次显式进入沙盘时保存独立相机位姿，后续同模式调用才是真正 no-op。
                if (targetMode == ScaleMode.TabletopMini && observerCamera != null &&
                    !IsHeadCamera(observerCamera) && !hasSavedPose)
                    EnterTabletopMini(TabletopAnchor, false);
                SetTabletopActive(targetMode == ScaleMode.TabletopMini);
                return;
            }
            var anchor = TabletopAnchor;
            bool headCamera = IsHeadCamera(observerCamera);

            if (targetMode == ScaleMode.TabletopMini)
            {
                EnterTabletopMini(anchor, headCamera);
                currentMode = ScaleMode.TabletopMini;
                SetTabletopActive(true);
            }
            else
            {
                ExitTabletopMini(headCamera);
                currentMode = ScaleMode.Immersive1to1;
                SetTabletopActive(false);
                CollapseCardsForImmersive();
            }
            MoveRigForScaleMode(targetMode);
            ShotField.Core.AudioDirector.SetEnvironmentScale(currentMode == ScaleMode.Immersive1to1);
            NotifyScaleModeChanged();
        }
        private void CollapseCardsForImmersive()
        {
            if (!Application.isPlaying) return;
            var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
            if (workspace == null) return;
            workspace.HideAll();
            Debug.Log("[TabletopDirector] 进 1:1：三卡已收起（回沙盘不自动恢复）");
        }

        // 进入沙盘模式：仅独立观察相机走保存/移机位姿分支；头显或未配置相机一律不动相机
        private void EnterTabletopMini(Transform anchor, bool headCamera)
        {
            ShotField.Core.AudioDirector.PlaySfx(ShotField.Core.SfxId.Gateway, anchor.position);
            if (observerCamera != null && !headCamera)
            {
                hasSavedPose = true;
                savedImmersivePos = observerCamera.position;
                savedImmersiveRot = observerCamera.rotation;
                observerCamera.position = anchor.position + new Vector3(0, 0.6f, -0.8f);
                observerCamera.LookAt(anchor.position);
                LastModeNote = "独立观察相机已切到沙盘俯视角";
                return;
            }
            LastModeNote = headCamera
                ? "观察者绑定的是 XR 头显，未移动相机，仅切换沙盘代理显隐"
                : "未配置独立观察相机，仅切换沙盘代理显隐";
            Debug.Log($"[TabletopDirector] {LastModeNote}");
        }

        // 退出沙盘模式：只恢复本组件自己存过的独立观察相机位姿
        private void ExitTabletopMini(bool headCamera)
        {
            if (observerCamera != null && !headCamera && hasSavedPose)
            {
                observerCamera.SetPositionAndRotation(savedImmersivePos, savedImmersiveRot);
                hasSavedPose = false;
                LastModeNote = "独立观察相机已恢复沉浸式位姿";
                Debug.Log($"[TabletopDirector] {LastModeNote}");
                return;
            }
            // 无存档位姿时不再原地不动，改落 1:1 默认机位：沙盘相机停在 z=-1.65（入口墙外）
            // 朝 +z，第一眼被 EntryWall 堵死（90% 画幅同值 L=35）。
            if (observerCamera != null && !headCamera && useImmersiveDefaultPose)
            {
                var look = immersiveDefaultLookAt - immersiveDefaultPosition;
                if (look.sqrMagnitude > 1e-6f)
                {
                    observerCamera.SetPositionAndRotation(
                        immersiveDefaultPosition, Quaternion.LookRotation(look.normalized, Vector3.up));
                    LastModeNote = "独立观察相机已落到 1:1 默认机位（正对茶几+沙发+演员）";
                    Debug.Log($"[TabletopDirector] {LastModeNote}");
                    EnsureDefaultActor();
                    return;
                }
            }
            LastModeNote = "头显相机不受沙盘模式接管，未恢复任何位姿";
            Debug.Log($"[TabletopDirector] {LastModeNote}");
            EnsureDefaultActor();
        }

        /// <summary>
        /// 判断目标是不是 XR 头显/主相机：位于 XROrigin/XR_Headset 层级下，
        /// 或本身带 Camera 且为 MainCamera 标签。这类相机一律不允许被搬动。
        /// </summary>
        private static bool IsHeadCamera(Transform target)
        {
            if (target == null) return false;
            var cam = target.GetComponent<Camera>();
            if (cam != null && target.CompareTag("MainCamera")) return true;

            var node = target;
            while (node != null)
            {
                if (node.name == "XR_Origin" || node.name == "XROrigin" || node.name == "XR_Headset") return true;
                node = node.parent;
            }
            return false;
        }

        private void SetTabletopActive(bool active)
        {
            if (tabletopProxyRoot != null)
                tabletopProxyRoot.gameObject.SetActive(active);
            // 仅当真实存在非空沙盘代理节点时才隐藏 1:1 建筑，避免无代理时出现全灰屏
            bool hasProxy = tabletopProxyRoot != null && tabletopProxyRoot.childCount > 0;
            if (hasProxy && sceneRoot1to1 != null)
                sceneRoot1to1.gameObject.SetActive(!active);
            SetStageRootsActive(!active && CaseStage == null);
            UpdateTabletopNavigation(active);
        }
    }
}
