// 监视器「实时」态的真直播：卡面不再只在切态那一刻抓一张，而是按 10fps 重抓。
// 为什么需要：切态只抓一张时，拖播放头/切 A·B 之后卡面还是上一帧，看起来就是"构建期静帧"。
// 边界：只在 Deck==Live 且卡开着时跑；抓帧逻辑全部沿用 Sp01MonitorStill，不新增通道。

using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01MonitorDesk
    {
        [Tooltip("实时态重抓间隔（秒）；10fps 足够看走位，又不至于每帧一次 GPU 读回")]
        public float liveInterval = 0.1f;

        /// <summary>最近一次卡面刷新的时间码，便于日志核对"画面是否随播放头动"。</summary>
        public float LastLiveStamp { get; private set; }

        float m_NextLive;

        void Update()
        {
            if (Current != Deck.Live) return;
            if (_host == null || _host.Monitor == null) return;
            if (Time.unscaledTime < m_NextLive) return;
            m_NextLive = Time.unscaledTime + Mathf.Max(0.02f, liveInterval);

            var card = _host.Monitor;
            if (!card.gameObject.activeInHierarchy) return;
            // 回看时由导演链按播放头抓帧（每 0.2 秒一次），这里不重复读回。
            if (Sp01Session.Replaying) return;
            if (Sp01MonitorStill.Apply(card.ContentRoot))
            {
                Captured = 1;
                LastLiveStamp = _rig != null ? _rig.Playhead : 0f;
            }
        }
    }
}
