using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class XrAiConnectionView
    {
        private readonly GameObject[] _sections = new GameObject[3];
        private readonly Image[] _tabColors = new Image[3];
        private GameObject _labEntries;
        private TMP_Text _labStatus;
        private PicoSpeechService _speech;
        private VrNetworkPanel _network;
        private LabsHandPerformance _handPerformance;
        private bool _labsEnabled;
        private int _drawerSection = -1;

        private void BuildDrawer()
        {
            string[] titles = { "AI 服务", "舒适与视角", "高级" };
            for (int i = 0; i < titles.Length; i++)
            {
                int index = i;
                var tab = RuntimeUiFactory.CreateTmpButton(_settings.transform, "DrawerTab" + i, titles[i],
                    new Vector2((i - 1) * 130f, 168f), new Vector2(118f, 48f),
                    ShotFieldUI.Graphite, () => SelectDrawerTab(index));
                tab.GetComponentInChildren<TMP_Text>().fontSize = ShotFieldUI.Body;
                _tabColors[i] = tab.GetComponent<Image>();
                _sections[i] = CreateGroup(_settings.transform, "DrawerSection" + i);
                _sections[i].transform.localPosition = Vector3.down * 13f;
                _sections[i].transform.localScale = Vector3.one * 0.58f;
            }

            _aiSection = _sections[0].transform;
            BuildSettings();
            BuildComfort();
            BuildAdvanced();
            var fold = ShotFieldUI.CreateButton(_settings.transform, ShotFieldUI.ButtonKind.Secondary,
                "实验功能", new Vector2(0f, -166f), 384f,
                () => { if (_drawerSection == 2) OpenShell(); else SelectDrawerTab(2); });
            fold.name = "LabsFold";
            SetDrawerSection(-1);
        }

        private void SelectDrawerTab(int index)
        {
            _showingSettings = true;
            Dock.HidePage();
            _workflow.SetActive(false);
            if (index == 0 && _needsDraftLoad)
            {
                LoadDrafts();
                _needsDraftLoad = false;
            }
            SetDrawerSection(index);
        }

        private void SetDrawerSection(int index)
        {
            _drawerSection = index;
            for (int i = 0; i < _sections.Length; i++)
            {
                bool active = i == index;
                _sections[i].SetActive(active);
                _tabColors[i].color = active ? ShotFieldUI.Champagne : ShotFieldUI.Graphite;
                _tabColors[i].GetComponentInChildren<TMP_Text>().color = active
                    ? new Color32(35, 38, 43, 255) : ShotFieldUI.Ivory;
            }
            if (index != 2) StopSpeech();
        }

        private void BuildComfort()
        {
            var section = _sections[1].transform;
            var controller = FindAnyObjectByType<LocomotionComfortController>();
            var panel = ComfortSettingsPanel.CreateComfortPanel(section, controller);
            panel.GetComponent<Image>().color = Color.clear;
            ((RectTransform)panel.transform).anchoredPosition = new Vector2(-128f, 3f);
            AddComfortButton(section, "Movement", "平滑／瞬移", 115f, () =>
            {
                if (panel.controller != null)
                    panel.SelectLocomotion((int)(panel.controller.locomotionMode == LocomotionMode.Smooth
                        ? LocomotionMode.Teleport : LocomotionMode.Smooth));
            });
            AddComfortButton(section, "Vignette", "加强暗角", 55f, () => panel.StepVignette(.1f));
            AddComfortButton(section, "Turn", "切换转向角度", -5f, () =>
            {
                if (panel.controller != null)
                    panel.SelectSnapAngle(panel.controller.snapTurnAngle >= 45f ? 30f : 45f);
            });
            AddComfortButton(section, "Height", "坐姿／自动", -65f, () =>
            {
                if (panel.controller != null)
                    panel.SelectHeightMode((int)(panel.controller.heightMode == HeightMode.Sitting
                        ? HeightMode.Auto : HeightMode.Sitting));
            });
        }

        private static void AddComfortButton(Transform root, string id, string label, float y,
            UnityEngine.Events.UnityAction onClick)
        {
            var button = ShotFieldUI.CreateButton(root, ShotFieldUI.ButtonKind.Secondary, label,
                new Vector2(150f, y), 206f, onClick);
            button.name = id;
        }

        private void BuildAdvanced()
        {
            var root = _sections[2].transform;
            var toggleRoot = RuntimeUiFactory.CreatePanel(root, "EnableLabs", ShotFieldUI.Graphite,
                new Vector2(0f, 129f), new Vector2(478f, 56f));
            var toggle = toggleRoot.AddComponent<Toggle>();
            toggle.targetGraphic = toggleRoot.GetComponent<Image>();
            var mark = RuntimeUiFactory.CreatePanel(toggleRoot.transform, "OnMarker", ShotFieldUI.Ivory,
                new Vector2(195f, 0f), new Vector2(22f, 22f));
            mark.GetComponent<Image>().raycastTarget = false;
            toggle.graphic = mark.GetComponent<Image>();
            ShotFieldUI.CreateBody(toggleRoot.transform, "开启实验功能", Vector2.zero, new Vector2(394f, 48f));
            toggle.isOn = false;
            toggle.onValueChanged.AddListener(SetCreativeLabs);
            _labEntries = CreateGroup(root, "ExperimentalEntries");
            _labEntries.SetActive(false);
        }

        private void DisposeDrawer()
        {
            StopSpeech();
            if (_speech != null)
            {
                _speech.OnTranscriptionResult -= ReceiveIdea;
                _speech.OnSpeechErrorNotice -= ShowLabStatus;
            }
            if (_drawerCanvas != null) Destroy(_drawerCanvas.gameObject);
        }
    }
}
