// 动作回执行：把「点了之后发生了什么」画成一块看得见的世界空间文本。
//
// 为什么需要它：SP01 所有动作结果都只写进 Stage/Sp01ActionBoard 的 SpatialAdapterNativeText，
// 而该组件要先向 SpatialAdapter 注册才算「有界面」。编辑器里它从进场景起就一直报
//   Error when registering SpatialAdapterNativeText: Sp01ActionBoard not registered!
// 网络上能查到的都是「Play-to-Device 通道没建立」的说法，但**设备端是否同样不注册尚未真机验证**。
// 一旦设备端也不注册，导演按下「开拍 / 切 B / 撤销」时画面毫无变化，业务跑通却没人知道。
//
// 所以这里补一条兜底回执：和工具条同一套 Quad + TMP 图元（URP 直接画网格，不依赖空间原生文本），
// 视野上沿短时显示，录制提示常驻。
//
// 边界：只读相机位姿、只写自己的 TMP 文本；不参与任何业务状态，也不进护照。
// 出片隔离见 Sp01CaptureIsolation（会把它一起藏掉）。

using TMPro;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01StatusLine : MonoBehaviour
    {
        [Header("提示位置（负值在视线上方）")]
        public Camera faceCamera;
        public float distance = 0.66f;
        public float drop = -0.205f;
        public float followLerp = 0.45f;

        [Header("版面（米）与字级")]
        public float plateWidth = 0.48f;
        public float plateHeight = 0.064f;
        // 字级不是「毫米」：TMP 会把 fontSize 按字体 pointSize 再除一次，
        // 实测（ShotFieldSansSC SDF，label localScale=0.01）字高 ≈ fontSize × 0.94 mm。
        // 3.6 只有 3.4 mm，0.66 m 外等于看不见；30 → 约 2.8 cm，视线张角 ≈ 2.1°，才算读得清。
        // 字级按令牌 Caption（19 mm）：0.66 m 外单字张角 ≈ 1.65°，高于 PICO 规范的最小可读 0.92°。
        public float fontSize = 19f;

        public string LastText { get; private set; } = "就绪";

        Transform m_Root;
        Transform m_Plate;
        TextMeshPro m_Label;
        bool m_Built;

        float _until;
        bool _recording;
        Sp01EditDesk _desk;
        Sp01NetworkPanel _netPanel;
        Sp01LabPanel _labPanel;
        void Start()
        {
            if (m_Built) return;
            Build();
            if (!Sp01Projects.Home && !PlayerPrefs.HasKey("SP01.ToolIntro.v1"))
            {
                SetText("选取演员可移动 · 展开工具开始拍摄");
                _until = Time.unscaledTime + 7f;
            }
            else m_Root.gameObject.SetActive(false);
        }

        /// <summary>写入一行回执。超长自动折行（TMP 默认按 rect 宽度换行），空串还原为「就绪」。</summary>
        public void SetText(string text)
        {
            LastText = string.IsNullOrEmpty(text) ? "就绪" : text;
            if (!m_Built) Build();
            // The review transport supplies its own feedback. The floating toast sits across the lens.
            if (Sp01Session.Layout == Sp01WorkspaceHost.Mode.Review)
            {
                if (m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(false);
                return;
            }
            if (LastText == "工具条：已展开") PlayerPrefs.SetInt("SP01.ToolIntro.v1", 1);
            // 成片路径要留久一点：用户得有时间照着去文件管理里找。
            _until = Time.unscaledTime + (LastText.Contains("失败") ? 6f : LastText.Contains("成片已保存") ? 10f : 3f);
            m_Root.gameObject.SetActive(true);
            if (m_Label != null)
            {
                m_Label.text = LastText;
                // 语义色：失败用 Error、录制中用 Recording，其余用正文色——不只靠文字表达状态。
                m_Label.color = LastText.Contains("失败") ? SpatialUiKit.Error
                              : LastText.Contains("录制中") ? SpatialUiKit.Recording
                              : SpatialUiKit.TextPrimary;
            }
        }

        void LateUpdate()
        {
            if (!m_Built) return;
            if (Sp01Projects.Home || Sp01ExportBridge.Reviewing || Sp01AudienceLab.ActiveReviewing
                || Sp01Session.Layout == Sp01WorkspaceHost.Mode.Review)
            {
                if (m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(false);
                return;
            }
            if (_desk == null) _desk = FindAnyObjectByType<Sp01EditDesk>(FindObjectsInactive.Include);
            if (_netPanel == null) _netPanel = FindAnyObjectByType<Sp01NetworkPanel>(FindObjectsInactive.Include);
            if (_labPanel == null) _labPanel = FindAnyObjectByType<Sp01LabPanel>(FindObjectsInactive.Include);
            if ((V5.V5StudioShellBridge.OwnsOnSiteHud && Sp01Root.Instance && Sp01Root.Instance.IsOneToOne)
                || (_desk != null && _desk.IsOpen) || (_netPanel != null && _netPanel.IsOpen) || (_labPanel != null && _labPanel.IsOpen)
                || (V5.V5StudioShellBridge.Instance != null && V5.V5StudioShellBridge.Instance.Motion != null
                    && V5.V5StudioShellBridge.Instance.Motion.IsOpen))
            {
                if (m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(false);
                return;
            }
            bool recording = Sp01ToolRail.Recording;
            if (_recording != recording)
            {
                _recording = recording;
                if (recording) SetText("录制中 · 点停止保存镜头");
            }
            if (!recording && Time.unscaledTime >= _until)
            {
                if (m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(false);
                return;
            }
            var cam = faceCamera != null ? faceCamera : Camera.main;
            if (cam == null) return;
            var want = TargetPos(cam);
            m_Root.position = Vector3.Lerp(m_Root.position, want, followLerp);
            var eye = Sp01UiAnchor.Of(cam);
            var dir = m_Root.position - eye.position;
            if (dir.sqrMagnitude > 1e-4f)
                m_Root.rotation = Quaternion.Slerp(m_Root.rotation,
                    Quaternion.LookRotation(dir.normalized, Vector3.up), 0.35f);
        }

        Vector3 TargetPos(Camera cam)
        {
            var eye = Sp01UiAnchor.Of(cam);
            // 桌面 Editor 下 MainCamera 在 SpatialCamera 外部时，代理头已被夹到盒顶前沿，
            // 若再叠加 +0.205m 会飞出屏幕顶部；此时改用 -0.02m 贴在顶部页眉下方居中。
            bool clampedProxy = Vector3.Distance(eye.position, cam.transform.position) > 0.25f;
            // 状态回执条上提到顶部旧页眉与弧面画布顶排节点之间的空档，约上移 15–18px（预览尺度）。
            float yOffset = clampedProxy ? 0.002f : -drop;
            if (Sp01GuideCard.LessonVisible) yOffset -= 0.082f;
            return eye.position + eye.forward * distance + eye.up * yOffset;
        }

        void Build()
        {
            if (m_Built) return;
            var cam = faceCamera != null ? faceCamera : Camera.main;
            var go = new GameObject("Sp01StatusLinePlate");
            m_Root = go.transform;
            // 挂在自己下面：出片隔离按 "Sp01StatusLine" 隐藏父物体时，底板与字必须一起消失。
            // 宿主若不在场景根（例如被塞进 Stage），这里把缩放除回去，保证字体仍是上述物理尺寸。
            m_Root.SetParent(transform, true);
            var s = transform.lossyScale;
            float uiScale = Application.isMobilePlatform ? 1.45f : 1f;
            if (Application.isMobilePlatform) drop = -0.25f;
            m_Root.localScale = new Vector3(uiScale / Mathf.Max(1e-4f, s.x),
                                            uiScale / Mathf.Max(1e-4f, s.y),
                                            uiScale / Mathf.Max(1e-4f, s.z));
            if (cam != null)
            {
                var eye = Sp01UiAnchor.Of(cam);
                m_Root.position = TargetPos(cam);
                m_Root.rotation = Quaternion.LookRotation(
                    m_Root.position - eye.position, Vector3.up);
            }

            // 与工具条底板同色系：云晶玻璃 24mm 圆角，内留边距确保字距舒适。
            m_Plate = Sp01RailGfx.Plate("Plate", m_Root, new Vector2(plateWidth, plateHeight),
                                        SpatialUiKit.Window, Application.isMobilePlatform ? .006f : 0f, SpatialUiKit.CornerCard);
            // 字必须挂在「缩放为 1 的容器」上：Sp01RailGfx.Label 会按父级 localScale 反向除，
            // 挂到底板 Quad（localScale = 板面尺寸）上会把字沿两个轴除成不同倍数，字被拉扁。
            // 工具条当初就是挂在 btn（scale=1）上才对，这里同样挂 m_Root。
            Sp01RailGfx.Label(m_Root, LastText, plateWidth - 0.032f, plateHeight - 0.012f, fontSize);
            m_Label = m_Root.GetComponentInChildren<TextMeshPro>(true);
            if (m_Label != null)
            {
                m_Label.overflowMode = TextOverflowModes.Ellipsis;
                m_Label.alignment = TextAlignmentOptions.Center;
                m_Label.textWrappingMode = TextWrappingModes.Normal;
            }
            if (!Application.isMobilePlatform)
                foreach (var r in m_Root.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = 5;
            m_Built = true;
            Debug.Log("[SP01] status line built w=" + plateWidth.ToString("F2")
                      + " h=" + plateHeight.ToString("F2") + " fontSize=" + fontSize.ToString("F1"));
        }

        /// <summary>自检用：字级与版面换算成的视线张角（度），真机可读性按这个量级判断。</summary>
        public string Readability()
        {
            float degPerMeter = Mathf.Rad2Deg * 2f * Mathf.Atan(0.5f / Mathf.Max(0.01f, distance));
            float glyphCm = fontSize * 0.094f;   // 实测比例：fontSize × 0.94 mm（见 fontSize 字段注释）
            return $"distance={distance:F2}m 字号={fontSize:F1} 单字高={glyphCm:F1}cm 单字张角={glyphCm * 0.01f * degPerMeter:F2}° 板面={plateWidth:F2}x{plateHeight:F2}m 板面张角={plateWidth * degPerMeter:F1}°";
        }
    }
}
