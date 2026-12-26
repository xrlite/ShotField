using TMPro;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01ReviewBar
    {
        // A mesh-only surface. The normal card's Canvas and TMP children stay closed for the whole review.
        internal RectTransform Screen { get; private set; }
        TMP_Text m_PlayCaption, m_TimeCaption, m_ScreenCaption;
        int m_ClockTenths = -1;
        float m_ClockDuration;
        const float ScreenScale = .00168f;

        void BuildSpatialControls()
        {
            var screen = new GameObject("Sp01ReviewScreen", typeof(RectTransform));
            screen.layer = 5;
            Screen = (RectTransform)screen.transform;
            Screen.SetParent(m_Root.parent, false);
            Screen.sizeDelta = new Vector2(800f, 450f);
            Screen.localScale = Vector3.one * ScreenScale;
            screen.SetActive(false);
            m_Root.localScale = Vector3.one * 1.24f;

            Transform Key(string cmd, string caption, float x, float width)
                => Sp01RailGfx.Chip(m_Root, cmd, new Vector3(x, 0f, 0f),
                    new Vector2(width, .078f), caption, cmd, Sp01RailGfx.Role.Control);
            m_Play = Key("ACT_PLAY", "播放", -.39f, .15f);
            m_Pause = Key("ACT_PAUSE", "暂停", -.39f, .15f);
            m_Track = Key("ACT_SEEK", "点击定位", -.135f, .32f);
            m_Fill = Sp01RailGfx.Quad("Fill", m_Track, new Vector2(.32f, .006f), kGold, -.008f);
            m_FillMax = .32f;
            var toggle = Key("ACT_MON_TOGGLE", "收起画面", .14f, .19f);
            Key("ACT_EXITREVIEW", "退出回看", .36f, .21f);
            m_PlayCaption = m_Play.GetComponentInChildren<TMP_Text>(true);
            m_TimeCaption = m_Track.GetComponentInChildren<TMP_Text>(true);
            m_ScreenCaption = toggle.GetComponentInChildren<TMP_Text>(true);
            foreach (var r in m_Root.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = 5;
            Refresh();
        }

        void UpdateSpatialCaptions()
        {
            bool ended = !Playing && Time >= Duration - .01f;
            if (m_PlayCaption && !Playing) m_PlayCaption.text = ended ? "重播" : Time > 0f ? "继续" : "播放";
            // Match the desk timecode on paused frames. During motion, avoid re-laying out
            // native text for every frame just to show the playhead.
            int tenths = Playing ? Mathf.FloorToInt(Time * 5f) * 2 : Mathf.RoundToInt(Time * 10f);
            if (!m_TimeCaption || (tenths == m_ClockTenths && m_ClockDuration == Duration)) return;
            m_ClockTenths = tenths;
            m_ClockDuration = Duration;
            m_TimeCaption.text = $"定位  {tenths * .1f:F1} / {Duration:F1}s";
        }

        void PlaceSpatialReview()
        {
            if (!m_Head || !Screen) return;
            // Use the constrained camera's bounded anchor. Keep controls outside every fitted aspect.
            var center = m_Head.position + m_Head.forward * .66f;
            var rot = m_Head.rotation;
            var pos = center + m_Head.up * .14f;
            if (Screen.position != pos || Screen.rotation != rot)
                Screen.SetPositionAndRotation(pos, rot);
            var controls = center - m_Head.up * .333f - m_Head.forward * .044f;
            if (m_Root.position != controls || m_Root.rotation != rot)
                m_Root.SetPositionAndRotation(controls, rot);
        }

        internal void SetSpatialFrame(bool visible)
        {
            if (!Screen) return;
            if (visible) PlaceSpatialReview();
            if (Screen.gameObject.activeSelf != visible) Screen.gameObject.SetActive(visible);
            if (m_ScreenCaption) m_ScreenCaption.text = visible ? "收起画面" : "显示画面";
        }
    }
}
