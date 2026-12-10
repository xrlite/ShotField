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

        /// <summary>走进片场：站到片中机左肩，收起所有工作台 UI。</summary>
        public bool Enter()
        {
            if (Inside) return false;
            var cam = UnityEngine.Camera.main;
            var shot = ShotCam();
            if (cam == null || shot == null) { LastNote = "无片中机"; return false; }
            if (!_hasHome)
            {
                _homePos = cam.transform.position;
                _homeRot = cam.transform.rotation;
                _hasHome = true;
            }
            if (_host != null) _host.SetMode(Sp01WorkspaceHost.Mode.Scene);
            SetChrome(false);
            var pos = shot.position + new Vector3(-0.11f, 0.02f, 0f);
            cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(3f, 174f, 0f));
            Inside = true;
            ShowReturn(true);
            LastNote = "1:1 片场";
            return true;
        }

        /// <summary>退回沙盘：还原进片场前的相机位姿与 UI。</summary>
        public bool Exit()
        {
            if (!Inside) return false;
            var cam = UnityEngine.Camera.main;
            if (cam != null && _hasHome) cam.transform.SetPositionAndRotation(_homePos, _homeRot);
            SetChrome(true);
            ShowReturn(false);
            Inside = false;
            LastNote = "回到沙盘";
            return true;
        }

        public bool Toggle() { return Inside ? Exit() : Enter(); }

        private Transform _exitBtn;

        /// <summary>
        /// 片场里的空间退出口：挂在视线右下 0.55m，点它即回沙盘。
        /// 为什么只放一枚：§08 要求「进入片场后不得重新出现一套固定菜单」，
        /// 所以片场里只留这一个回去的动作，其余靠身体和手柄。
        /// </summary>
        private void ShowReturn(bool on)
        {
            if (!on) { if (_exitBtn != null) _exitBtn.gameObject.SetActive(false); return; }
            var cam = UnityEngine.Camera.main;
            if (cam == null) return;
            if (_exitBtn == null)
            {
                var go = new GameObject("OnSite_Return");
                _exitBtn = go.transform;
                Sp01RailGfx.Quad("Face", _exitBtn, new Vector2(0.20f, 0.058f), new Color(0.075f, 0.082f, 0.095f, 0.92f), 0f);
                Sp01RailGfx.Label(_exitBtn, "回沙盘", 0.20f, 0.058f, 8f);
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(0.20f, 0.058f, 0.012f);
                go.AddComponent<Sp01Piece>().pieceId = "ACT_ONSITE";
            }
            _exitBtn.gameObject.SetActive(true);
            // 片中机 fov 只有 23.8°，0.55m 处可见半宽仅约 0.20m：按钮必须贴在中轴附近，否则落在画面外。
            var pos = cam.transform.position + cam.transform.forward * 0.52f
                    - cam.transform.up * 0.065f + cam.transform.right * 0.105f;
            // 面朝相机：Quad 法线是 +z，forward 必须指向相机，否则背面被剔除、按钮看不见。
            _exitBtn.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - cam.transform.position, Vector3.up));
        }

        private void SetChrome(bool on)
        {
            var ws = transform.Find("[Sp01Workspace_Root]");
            if (ws != null) ws.gameObject.SetActive(on);
            var rb = transform.Find("[Sp01ReviewBar]");
            if (rb != null) rb.gameObject.SetActive(on);
            var rail = GetComponent<Sp01ToolRail>();
            if (rail != null) rail.SetVisible(on);
        }

        /// <summary>片中机 = 场景里名字带 Film 的拍摄机；片场的"眼睛"就是它。</summary>
        private static Transform ShotCam()
        {
            var all = Object.FindObjectsByType<UnityEngine.Camera>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].name.Contains("Film")) return all[i].transform;
            return null;
        }

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.digit4Key.wasPressedThisFrame) Enter();
            else if (kb != null && kb.digit5Key.wasPressedThisFrame) Exit();
        }
    }
}
