using System;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 语音服务（Spatial / PICO OS 6 版）。
    /// 旧 PICO Platform ASR 属于 PXR 旧栈，已随单栈迁移整体下线；
    /// 现在只保留 Unity 侧接口与模拟通道，后续接 OS 6 侧语音能力时在此实现。
    /// </summary>
    public class PicoSpeechService : MonoBehaviour, ISpeechService
    {
        [SerializeField] private bool isMockMode = true;

        private bool _isListening;

        public bool IsListening => _isListening;
        public bool IsSupported => IsMockMode || Application.platform == RuntimePlatform.Android;
        public bool IsMockMode
        {
            get { _ = isMockMode; return true; } // 空间单栈：无内置 ASR，全部走模拟/上层服务
            set => isMockMode = value;
        }

        public event Action<string, bool> OnTranscriptionResult;
        public event Action<string> OnSpeechErrorNotice;

        private void Awake()
        {
            InitializePlatformService();
        }

        public void InitializePlatformService()
        {
            Debug.Log("[PicoSpeechService] Spatial 单栈：ASR 使用模拟通道（isMockMode=true）");
        }

        public void StartListening(int maxSeconds = 60)
        {
            _isListening = true;
        }

        public void StopListening()
        {
            _isListening = false;
        }

        private void OnDestroy()
        {
            if (_isListening) StopListening();
        }

        public void SimulateSpeechResult(string text, bool isFinal)
        {
            if (isFinal) _isListening = false;
            OnTranscriptionResult?.Invoke(text, isFinal);
        }

        public void SimulateSpeechError(int code, string message)
        {
            _isListening = false;
            Debug.LogWarning($"[PicoSpeechService] Simulated Speech Error ({code}): {message}");
            OnSpeechErrorNotice?.Invoke("请导演再说一遍（语音网络波动）");
        }
    }
}
