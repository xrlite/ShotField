using System;
using ShotField.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace ShotField.RuntimeUI
{
    /// <summary>剧本/资产抽屉：白模、真实资产库与本地 Tripo 模型，失败不伪造成功。</summary>
    public sealed partial class AssetDrawerCardView : MonoBehaviour
    {
        public string CurrentSource { get; private set; } = "graybox";
        public int SpawnedCount { get; private set; }
        public int FallbackCount { get; private set; }
        public string LastError { get; private set; } = "";
        public string LastNote { get; private set; } = "默认白模";
        public RuntimeAssetReconciliation LastReconciliation { get; private set; }
        public int CurrentActIndex => _scripts != null ? _scripts.CurrentActIndex : 0;
        private SpatialBlockCard _card;
        private PropBrowserUI _browser; private ScriptSelectionPanel _scriptPanel; private AssetDrawerScriptSection _scripts;
        private GameObject _graybox, _grayboxPanel, _assetsPanel, _tripoPanel, _stagePanel;
        private TMP_InputField _pathInput; private TMP_Text _grayboxStatus, _assetsStatus, _tripoStatus; private Material _grayMaterial; private bool _built;
        public void Bind(SpatialBlockCard card, PropBrowserUI browser, ScriptSelectionPanel scriptPanel)
        {
            _card = card; _browser = browser; _scriptPanel = scriptPanel;
            if (_built) { _scripts?.Refresh(); return; }
            if (_card == null || _card.ContentRoot == null)
            { LastError = "资产抽屉缺少卡片内容区"; return; }
            Build(); _built = true; SelectSource("graybox"); _scripts?.Refresh();
        }
        private void Build()
        {
            var root = _card.ContentRoot; float w = _card.PixelSize.x - 32f; float q = w / 4f;
            float h = SpatialUiKit.MinTouchHeight;
            DrawerButton(root, "SourceGraybox", "白模", new Vector2(-1.5f * q, 186f), new Vector2(q - 8f, h), () => SelectSource("graybox"));
            DrawerButton(root, "SourceAssets", "现有资产", new Vector2(-0.5f * q, 186f), new Vector2(q - 8f, h), () => SelectSource("assets"));
            DrawerButton(root, "SourceTripo", "Tripo", new Vector2(0.5f * q, 186f), new Vector2(q - 8f, h), () => SelectSource("tripo"));
            DrawerButton(root, "SourceStage", "舞台", new Vector2(1.5f * q, 186f), new Vector2(q - 8f, h), () => SelectSource("stage"));

            _stagePanel = ModePanel(root, "StageMode", w);
            _stagePanel.AddComponent<StageDrawerSection>().Build(w);
            _grayboxPanel = ModePanel(root, "GrayboxMode", w);
            RuntimeUiFactory.CreateTmpLabel(_grayboxPanel.transform, "Hint", "简易白模，放在桌面正前方",
                (int)SpatialUiKit.Caption, new Vector2(0f, 88f), new Vector2(w - 28f, 32f), SpatialUiKit.TextSecondary);
            DrawerButton(_grayboxPanel.transform, "GrayboxHalf", "放 0.5 m 白模",
                new Vector2(-120f, 22f), new Vector2(220f, h), () => SpawnGraybox(0.5f));
            DrawerButton(_grayboxPanel.transform, "GrayboxOne", "放 1.0 m 白模",
                new Vector2(120f, 22f), new Vector2(220f, h), () => SpawnGraybox(1f));
            _grayboxStatus = Label(_grayboxPanel.transform, "Status", LastNote, -64f, w - 28f, 52f);

            _assetsPanel = ModePanel(root, "AssetsMode", w);
            BuildAssetsLibrarySection(w);
            BuildPropReplacementControls();

            _tripoPanel = ModePanel(root, "TripoMode", w);
            RuntimeUiFactory.CreateTmpLabel(_tripoPanel.transform, "PathHint", "粘贴模型文件路径",
                (int)SpatialUiKit.Caption, new Vector2(0f, 92f), new Vector2(w - 28f, 28f), SpatialUiKit.TextSecondary);
            _pathInput = SpatialUiKit.InputCard(_tripoPanel.transform, "GlbPath", "模型路径", "选择或粘贴 .glb 路径",
                new Vector2(0f, 44f), new Vector2(w - 28f, h), 1024, labelWidth: 108f);
            _pathInput.text = System.IO.Path.Combine(Application.persistentDataPath, "TripoModels", "door_v01.glb");
            DrawerButton(_tripoPanel.transform, "Import", "导入模型", new Vector2(-112f, -22f),
                new Vector2(220f, h), () => ImportTripo(_pathInput.text), SpatialUiKit.Emphasis.Primary);
            DrawerButton(_tripoPanel.transform, "DemoProposal", "AI 示例", new Vector2(146f, -22f),
                new Vector2(180f, h), ImportDemoProposal);
            _tripoStatus = Label(_tripoPanel.transform, "Status", LastNote, -88f, w - 28f, 48f);

            var scriptRoot = SpatialUiKit.Surface(root, "ScriptMode", new Vector2(0f, -162f), new Vector2(w, 108f),
                SpatialUiKit.CornerCard, SpatialUiKit.Card, border: true, shadow: false,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);
            _scripts = scriptRoot.AddComponent<AssetDrawerScriptSection>();
            _scripts.Bind(scriptRoot, _scriptPanel, w);
        }
        private void ImportDemoProposal()
        {
            var orchestrator = FindAnyObjectByType<ChainOrchestrator>();
            if (orchestrator == null) { LastError = "未找到制片协调器"; Refresh(); return; }
            orchestrator.ImportDemoAndApply();
            LastError = ""; LastNote = "示例提案已提交拆解"; Refresh();
        }

        public bool SelectSource(string source)
        {
            string key = (source ?? "").Trim().ToLowerInvariant();
            if (key == "白模" || key == "灰盒") key = "graybox";
            if (key == "现有资产" || key == "assets" || key == "existing") key = "assets";
            if (key != "graybox" && key != "assets" && key != "tripo" && key != "stage")
            { LastError = "未知资产来源: " + source; Refresh(); return false; }
            if (key != "assets") CancelPropReplacement();
            CurrentSource = key; LastReconciliation = null; LastError = "";
            LastNote = "来源: " + (key == "graybox" ? "白模" : key == "assets" ? "现有资产" : key == "stage" ? "舞台" : "Tripo"); Refresh(); return true;
        }
        public bool SpawnGraybox(float size)
        {
            if (Mathf.Abs(size - 0.5f) > 0.001f && Mathf.Abs(size - 1f) > 0.001f)
            { LastError = "白模尺寸仅支持 0.5 m 或 1.0 m"; Refresh(); return false; }
            try
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Graybox_" + (size == 0.5f ? "0p5m" : "1m") + "_" + (SpawnedCount + 1);
                go.transform.SetParent(_browser != null && _browser.sceneRoot != null ? _browser.sceneRoot : null, true);
                go.transform.position = SpawnPosition(); go.transform.localScale = Vector3.one * size;
                if (_grayMaterial == null)
                {
                    var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    _grayMaterial = new Material(shader) { color = new Color(0.55f, 0.57f, 0.60f, 1f) };
                    if (_grayMaterial.HasProperty("_BaseColor")) _grayMaterial.SetColor("_BaseColor", _grayMaterial.color);
                }
                go.GetComponent<Renderer>().sharedMaterial = _grayMaterial;
                PropBrowserUI.EnsureGrabReady(go, "graybox");
                _graybox = go; CurrentSource = "graybox"; SpawnedCount++;
                LastReconciliation = RuntimeAssetReconciliation.Inspect(go, "graybox", "graybox", "Unity primitive", "生成成功");
                LastError = ""; LastNote = $"已放置 {size:0.0} m 白模"; Refresh(); return true;
            }
            catch (Exception ex) { LastError = ex.Message; Refresh(); return false; }
        }
        private void SpawnExisting(string propId)
        {
            if (HandleReplacement(propId)) return;
            var go = _browser != null ? _browser.SpawnProp(propId) : null;
            if (go == null) { LastError = "现有资产生成失败: " + propId; LastNote = "未生成"; }
            else
            {
                SpawnedCount++; LastError = ""; LastNote = "已放置真实资产: " + propId;
                ActorContextBubble.FocusProp(go);
                ShotField.Core.AudioDirector.PlaySfx(ShotField.Core.SfxId.CardOpened, go.transform.position);
                var entry = PropLibrary.Find(propId);
                LastReconciliation = RuntimeAssetReconciliation.Inspect(go, "assets", propId,
                    entry != null ? entry.prefabPath : "运行时绑定", "放置成功");
            }
            Refresh();
        }
        public bool ImportTripo(string glbPath)
        {
            try
            {
                var model = RuntimeGltfImporter.Import(glbPath, _browser != null ? _browser.sceneRoot : null,
                    SpawnPosition(), out var record, 1.5f, "tripo");
                LastReconciliation = record;
                CurrentSource = "tripo"; SpawnedCount++; LastError = ""; LastNote = "Tripo 导入成功: " + model.name; Refresh(); return true;
            }
            catch (Exception ex)
            {
                FallbackCount++; LastError = ex.Message; CurrentSource = "graybox";
                bool ready = _graybox != null;
                if (!ready) ready = SpawnGraybox(1f);
                if (ready)
                {
                    _graybox.SetActive(true); LastNote = "Tripo 导入失败，已切回并保留/生成白模";
                    LastReconciliation = RuntimeAssetReconciliation.Inspect(_graybox, "graybox", "graybox", "Unity primitive", "导入失败回退");
                }
                else LastNote = "Tripo 导入失败，白模回退也失败";
                LastError = ex.Message + (ready ? "" : "；白模回退失败: " + LastError);
                Refresh(); return false;
            }
        }
        private Vector3 SpawnPosition()
        {
            var anchor = _browser != null ? _browser.spawnAnchor : null;
            var pos = anchor != null ? anchor.position + anchor.forward * 1.2f : new Vector3(0f, 0f, 1.2f);
            pos.y = Mathf.Max(0f, pos.y); return pos;
        }
        public void SelectAct(int index) => _scripts?.SelectAct(index);
        public void NextAct() => _scripts?.NextAct();
        public void PreviousAct() => _scripts?.PreviousAct();
        private void Refresh()
        {
            if (!_built) return;
            _grayboxPanel.SetActive(CurrentSource == "graybox"); _assetsPanel.SetActive(CurrentSource == "assets"); _tripoPanel.SetActive(CurrentSource == "tripo");
            _stagePanel.SetActive(CurrentSource == "stage");
            string status = LastReconciliation != null ? LastReconciliation.Describe() : LastNote;
            if (LastError != "") status += "\n错误: " + LastError;
            if (_grayboxStatus != null) _grayboxStatus.text = status;
            if (_assetsStatus != null) _assetsStatus.text = status;
            if (_tripoStatus != null) _tripoStatus.text = status;
        }
        private void OnDestroy() { if (_grayMaterial != null) Destroy(_grayMaterial); }
    }
}