// 机位机身：给「只有 Camera 组件的片场摄影机」补一个看得见、点得到的机身。
//
// 为什么需要（2026-12-15 模拟器实测）：SP01ShotCam 只有 Camera + 碰撞体，没有模型，
// 用户在沙盘里既看不到机位在哪、朝哪，也点不中它 —— 「调整机位」在设备上根本没有入口。
// 机身挂在相机自己身上，所以它永远在机位的真实位姿上，不需要任何同步代码。
// 机身放在 UI 层（5）：拍摄机抓帧与出片都按既有口径剔掉 UI 层，机身不会进镜头。
//
// 拖动语义：
//   · 拍摄中拖 = 手持运镜。轨迹由录制器逐帧采样，这里只让相机跟着走，不改任何参数。
//   · 非拍摄时拖 = 改机位。松手时把位移写回这台机的整条轨迹（走导演链，可撤销）。
// 转向同理：拍摄中直接转相机（录下来），非拍摄时写回轨迹并把这台机转成自由朝向。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01CamBody : MonoBehaviour
    {
        const int kUiLayer = 5;

        [Tooltip("这台机位是 A 还是 B")]
        public string camId = "A";

        Sp01ShotRig m_Rig;
        Vector3 m_StartLocal;

        /// <summary>给一台机位相机补机身与热区；重复调用不会叠第二份。</summary>
        public static void Ensure(UnityEngine.Camera cam, string id)
        {
            if (cam == null) return;
            var body = cam.GetComponent<Sp01CamBody>();
            if (body == null) body = cam.gameObject.AddComponent<Sp01CamBody>();
            body.camId = id == "B" ? "B" : "A";
            if (cam.transform.Find("CamBody") == null)
            {
                var view = new GameObject("CamBody").transform;
                view.SetParent(cam.transform, false);
                Sp01CameraItem.BuildBody(view);
                foreach (var t in view.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = kUiLayer;
            }
            // 热区 id 走 CAM_SP01 前缀：实体注册表按口径跳过它，不会被当成道具写进项目文档。
            var piece = cam.GetComponent<Sp01Piece>();
            if (piece == null) piece = cam.gameObject.AddComponent<Sp01Piece>();
            if (string.IsNullOrEmpty(piece.pieceId) || !piece.pieceId.StartsWith("CAM_SP01")) piece.pieceId = "CAM_SP01_" + body.camId;
            if (cam.GetComponent<Collider>() == null)
            {
                var box = cam.gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(0.18f, 0.18f, 0.30f);
            }
        }

        Sp01ShotRig Rig()
        {
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            return m_Rig;
        }

        /// <summary>指针按下时记下起点：松手时按它算位移。</summary>
        public void NoteDragStart() => m_StartLocal = transform.localPosition;

        /// <summary>松手。返回 true = 这是一台机位机身，已由本组件处理（调用方不要再按道具落盘）。</summary>
        public bool CommitDrag()
        {
            var rig = Rig();
            var cam = GetComponent<UnityEngine.Camera>();
            if (rig == null || cam == null || cam != rig.CameraOf(camId)) return false;
            var ch = FindAnyObjectByType<Sp01SpatialChannel>();

            if (Sp01ToolRail.Recording)
            {
                if (cam != rig.filmCamera)
                {
                    transform.localPosition = m_StartLocal;
                    Note(ch, "拍摄中：只能移动正在拍的那台机位");
                    return true;
                }
                Note(ch, $"手持运镜：机位{camId} 的位移已记录");
                return true;
            }
            if (Sp01Session.Replaying || Sp01ExportBridge.FilmBusy)
            {
                transform.localPosition = m_StartLocal;
                Note(ch, "回看或出片中，机位已还原");
                return true;
            }

            Vector3 delta = (transform.localPosition - m_StartLocal) * Sp01ShotRig.BaseScale;
            if (delta.sqrMagnitude < 1e-8f) { Note(ch, $"机位{camId}：没有移动"); return true; }
            var traj = rig.CaptureTrajectory(camId);
            if (traj == null || traj.Count == 0) return false;
            // 先把这台机切回它自己停着的那一拍（不能拿当前机的播放头去落它），
            // 再把位移写进整条轨迹并落位 —— 落点与用户松手的位置一致。
            rig.Cut(camId, rig.TimeOf(camId));
            for (int i = 0; i < traj.points.Count; i++)
            {
                var p = traj.points[i];
                p.position += delta;
                traj.points[i] = p;
            }
            var dir = FindAnyObjectByType<Sp01TakeDirector>();
            bool ok = dir != null && dir.ApplyDirectorTrajectory(camId, traj, true);
            Note(ch, ok ? $"机位{camId} · 已移动 · {dir.LastVerdict}" : "调机位：失败");
            return true;
        }

        /// <summary>水平转一格。拍摄中直接转相机（录进这一条），非拍摄时写回轨迹。</summary>
        public string Turn(float degrees)
        {
            var rig = Rig();
            var cam = GetComponent<UnityEngine.Camera>();
            if (rig == null || cam == null || cam != rig.CameraOf(camId)) return "相机：先点选一台机位";
            if (Sp01ToolRail.Recording)
            {
                if (cam != rig.filmCamera) return "拍摄中：只能转正在拍的那台机位";
                transform.Rotate(Vector3.up, degrees);
                return $"手持运镜：机位{camId} 转 {Mathf.Abs(degrees):F0}°";
            }
            if (Sp01Session.Replaying || Sp01ExportBridge.FilmBusy) return "回看或出片中，先退出";
            var dir = FindAnyObjectByType<Sp01TakeDirector>();
            return dir != null ? dir.Adjust(degrees > 0f ? "yawl" : "yawr", camId, Mathf.Abs(degrees)) : "调机位：未就绪";
        }

        static void Note(Sp01SpatialChannel ch, string text)
        {
            if (ch != null) ch.FeedbackText = text;
            Debug.Log("[SP01BODY] " + text);
        }
    }
}
