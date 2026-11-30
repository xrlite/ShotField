using TMPro;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class XrAiConnectionView
    {
        private void SetCreativeLabs(bool enabled)
        {
            _labsEnabled = enabled;
            if (enabled && _labStatus == null) BuildLabEntries();
            _labEntries.SetActive(enabled);
            if (enabled) return;
            StopSpeech();
            if (_network != null) CloseCoCreation();
            if (_handPerformance != null) _handPerformance.Finish(false);
            ShowLabStatus("");
        }

        private void BuildLabEntries()
        {
            var root = _labEntries.transform;
            AddLabRow(root, "一起创作", "需要两台同一网络的头显", 52f, OpenCoCreation);
            AddLabRow(root, "说出你的想法", "需要麦克风和语音服务", -20f, ToggleSpeech);
            AddLabRow(root, "用手直接表演", "请先进入片场并开启手部追踪", -92f, ToggleHandPerformance);
            _labStatus = ShotFieldUI.CreateBody(root, "", new Vector2(0f, -174f), new Vector2(580f, 42f));
        }

        private static void AddLabRow(Transform root, string title, string description, float y,
            UnityEngine.Events.UnityAction action)
        {
            ShotFieldUI.CreateButton(root, ShotFieldUI.ButtonKind.Secondary, title,
                new Vector2(-148f, y), 202f, action);
            ShotFieldUI.CreateCaption(root, description, new Vector2(111f, y), new Vector2(288f, 44f));
        }

        private void CloseCoCreation()
        {
            _network.SetVisible(false);
            _network.controller?.Disconnect();
        }

        private void OpenCoCreation()
        {
            if (!_labsEnabled) return;
            if (_network == null)
                _network = FindAnyObjectByType<VrNetworkPanel>() ?? gameObject.AddComponent<VrNetworkPanel>();
            if (_network.controller == null)
            {
                var controller = FindAnyObjectByType<NetworkSessionController>()
                    ?? gameObject.AddComponent<NetworkSessionController>();
                _network.Bind(controller);
            }
            Hide();
            _network.SetVisible(true);
        }

        private void ToggleSpeech()
        {
            if (!_labsEnabled) return;
            if (_speech == null)
            {
                _speech = FindAnyObjectByType<PicoSpeechService>() ?? gameObject.AddComponent<PicoSpeechService>();
                _speech.OnTranscriptionResult += ReceiveIdea;
                _speech.OnSpeechErrorNotice += ShowLabStatus;
            }
            if (_speech.IsMockMode) { ShowLabStatus("语音服务目前不可用，可以直接输入"); return; }
            if (_speech.IsListening) { StopSpeech(); ShowLabStatus("已停止聆听"); return; }
            _speech.StartListening();
            ShowLabStatus("现在可以说出你的想法");
        }

        private void ReceiveIdea(string words, bool final)
        {
            if (!_labsEnabled || !_settings.activeInHierarchy) return;
            if (final && !string.IsNullOrWhiteSpace(words))
            {
                _script.text = words;
                FindAnyObjectByType<DirectorDockPanel>()?.ApplySpokenIdea(words);
                ShowLabStatus("已把想法写入剧本");
            }
        }

        private void StopSpeech()
        {
            if (_speech != null && _speech.IsListening) _speech.StopListening();
        }

        private void ToggleHandPerformance()
        {
            if (!_labsEnabled) return;
            if (_handPerformance == null) _handPerformance = gameObject.AddComponent<LabsHandPerformance>();
            ShowLabStatus(_handPerformance.Toggle());
        }

        private void ShowLabStatus(string message)
        {
            if (_labStatus != null) _labStatus.text = message;
        }
    }
}
