using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01ReviewBar
    {
        Sp01WorkspaceHost spatialHost;
        readonly System.Collections.Generic.List<UnityEngine.UI.Graphic> hiddenGraphics = new();
        bool monitorCanvasWasEnabled;
        const float ScreenScale = .00136f;

        void BuildSpatialControls()
        {
            spatialHost = GetComponent<Sp01WorkspaceHost>();
            Transform Key(string cmd, string caption, float x, float width)
                => Sp01RailGfx.Chip(m_Root, cmd, new Vector3(x, 0f, 0f),
                    new Vector2(width, .078f), caption, cmd, Sp01RailGfx.Role.Control);
            m_Play = Key("ACT_PLAY", "播放", -.39f, .15f);
            m_Pause = Key("ACT_PAUSE", "暂停", -.39f, .15f);
            m_Track = Key("ACT_SEEK", "点击定位", -.135f, .32f);
            m_Fill = Sp01RailGfx.Quad("Fill", m_Track, new Vector2(.32f, .006f), kGold, -.008f);
            m_FillMax = .32f;
            Key("ACT_MON_TOGGLE", "监视器", .14f, .19f);
            Key("ACT_EXITREVIEW", "退出回看", .36f, .21f);
            foreach (var r in m_Root.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = 5;
            Refresh();
        }

        void PlaceSpatialReview()
        {
            if (!m_Head || !spatialHost || !spatialHost.Monitor) return;
            // The real eye may be outside a constrained SpatialCamera volume.
            // Use the same bounded anchor as the director rail, keeping controls below the frame.
            var center = m_Head.position + m_Head.forward * .66f;
            var monitor = spatialHost.Monitor.transform;
            var rot = m_Head.rotation;
            monitor.SetPositionAndRotation(center + m_Head.up * .035f, rot);
            monitor.localScale = Vector3.one * ScreenScale;
            spatialHost.Monitor.Slot.sizeMeters = spatialHost.Monitor.PixelSize * ScreenScale;
            m_Root.SetPositionAndRotation(center - m_Head.up * .325f - m_Head.forward * .044f, rot);
        }

        void SetSpatialFrame(bool visible)
        {
            if (!spatialHost || !spatialHost.Monitor) return;
            if (visible)
            {
                var canvas = spatialHost.Monitor.Canvas;
                if (canvas != null && canvas.enabled)
                {
                    monitorCanvasWasEnabled = true;
                    canvas.enabled = false;
                }
                // The native texture is a mesh. Canvas graphics behind it produce an
                // untextured border on device. Keep their original state outside review.
                foreach (var graphic in spatialHost.Monitor.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                    if (graphic.enabled)
                    {
                        hiddenGraphics.Add(graphic);
                        graphic.enabled = false;
                    }
                PlaceSpatialReview();
            }
            else
            {
                if (monitorCanvasWasEnabled && spatialHost.Monitor.Canvas != null)
                    spatialHost.Monitor.Canvas.enabled = true;
                monitorCanvasWasEnabled = false;
                foreach (var graphic in hiddenGraphics) if (graphic) graphic.enabled = true;
                hiddenGraphics.Clear();
            }
        }
    }
}
