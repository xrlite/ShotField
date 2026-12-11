// SP01 外部模型导入 · 开放接口（Editor 侧）
//
// 定位：镜场的主推路径永远是「后台 AI 生成」，本工具只是给有建模能力的人留的口子——
// 自己做的角色 / 道具 / 街景模型（FBX、OBJ、prefab）可以直接导进片场，
// 落到和 AI 生成物同一个容器里，后续的选取、拖动、出画约束、存档一律照常适用。
//
// 为什么是编辑期导入而不是运行时加载：
//   工程没有 glTF / FBX 运行时加载器，APP 里也拿不到原始建模文件。
//   现实可行的是编辑期导入、随包烘进去。真要做运行时热加载，得另外引 glTFast 之类的包，
//   那是独立议题，不在本轮范围。
//
// 用法：Project 面板选中模型资产 -> 菜单「镜场 / 外部模型导入 / ...」

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShotField.EditorTools
{
    public static class Sp01ExternalModelIntake
    {
        const string k_StageRoot = "Stage";
        const string k_CastParent = "SP01Cast";
        const string k_SetParent = "SP01Root/SP01Static";
        const string k_Tabletop = "SP01Root/SP01Static/Tabletop";

        [MenuItem("镜场/外部模型导入/导入为演员（人形）", false, 20)]
        static void ImportAsActor() => Import(k_CastParent, "Actor");

        [MenuItem("镜场/外部模型导入/导入为布景（展品）", false, 21)]
        static void ImportAsSetPiece() => Import(k_SetParent, "Prop");

        static void Import(string parentRelative, string prefix)
        {
            var src = Selection.activeObject as GameObject;
            if (src == null)
            {
                EditorUtility.DisplayDialog(
                    "外部模型导入",
                    "请先在 Project 面板里选中一个模型资产（.fbx / .obj / prefab），再执行本菜单。",
                    "知道了");
                return;
            }

            var scene = SceneManager.GetActiveScene();
            var stage = GameObject.Find(k_StageRoot);
            if (stage == null)
            {
                EditorUtility.DisplayDialog("外部模型导入", "当前场景里找不到 " + k_StageRoot + " 根节点，请先打开 SP01_MVP。", "知道了");
                return;
            }

            var parent = stage.transform.Find(parentRelative);
            if (parent == null)
            {
                Debug.LogWarning("[MODELINTAKE] 找不到容器 " + k_StageRoot + "/" + parentRelative + "，退回到 Stage 根节点。");
                parent = stage.transform;
            }

            var anchor = stage.transform.Find(k_Tabletop);
            Vector3 pos = anchor != null ? anchor.position + Vector3.up * 0.05f : stage.transform.position;

            var go = Object.Instantiate(src, parent);
            go.name = prefix + "_Ext_" + src.name;
            go.transform.position = pos;
            go.transform.localRotation = Quaternion.identity;

            Undo.RegisterCreatedObjectUndo(go, "导入外部模型 " + src.name);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = go;

            Debug.Log("[MODELINTAKE] 已导入 " + src.name + " -> " + k_StageRoot + "/" + parentRelative + "/" + go.name
                      + "\n比例若不对，直接改 Transform 的 Scale；材质缺失就在 Inspector 里重新指定。");
        }
    }
}
