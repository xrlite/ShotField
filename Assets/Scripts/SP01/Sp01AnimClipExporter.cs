// 标准 Unity .anim 表演动作导出器（纯 C# 运行时实现，不依赖 UnityEditor）。
//
// 为什么手写 YAML：Editor 里只有 UnityEditor.AnimationUtility 能建 AnimationClip 资产，
// 但 Android APK 运行时没有 UnityEditor，所以这里按 Unity 6 的 AnimationClip YAML 结构
// （!u!74 &7400000，serializedVersion 8）直接序列化：根节点位移 / 欧拉旋转 + 头 / 左手 / 右手三点轨迹。
//
// 绑定口径：曲线路径是角色骨架下的节点名（Root / Root/Head / Root/Hand_L / Root/Hand_R），
// 导入到同名或对应层级节点下即可播放；不承诺直接适配外部人形 humanoid 肌肉曲线。

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public static class Sp01AnimClipExporter
    {
        public const string RootPath = "Root";
        public const string HeadPath = "Root/Head";
        public const string LeftHandPath = "Root/Hand_L";
        public const string RightHandPath = "Root/Hand_R";
        public const float DefaultSampleRate = 30f;

        /// <summary>把一份 ActorTake 写成标准 Unity .anim 文件；返回是否落盘成功。</summary>
        public static bool WriteAnimationClipYaml(ActorTake take, string path, out string error, string clipName = null)
        {
            error = null;
            if (take == null) { error = "take 为空"; return false; }
            if (string.IsNullOrEmpty(path)) { error = "path 为空"; return false; }
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, BuildYaml(take, clipName ?? take.takeId ?? "ActorTake"), new UTF8Encoding(false));
                return true;
            }
            catch (System.Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        sealed class Curve3
        {
            public string path;
            public readonly List<Keyframe> xs = new List<Keyframe>();
            public readonly List<Keyframe> ys = new List<Keyframe>();
            public readonly List<Keyframe> zs = new List<Keyframe>();
        }

        public static string BuildYaml(ActorTake take, string clipName)
        {
            float duration = take != null ? Mathf.Max(0.01f, take.duration) : 0.01f;
            var posCurves = new List<Curve3>();
            var eulerCurves = new List<Curve3>();

            var rootPos = new Curve3 { path = RootPath };
            var rootEuler = new Curve3 { path = RootPath };
            if (take != null && take.keyframes != null && take.keyframes.Count > 0)
            {
                Vector3 prev = Vector3.zero;
                bool hasPrev = false;
                for (int i = 0; i < take.keyframes.Count; i++)
                {
                    var k = take.keyframes[i];
                    float t = Mathf.Max(0f, k.time);
                    rootPos.xs.Add(new Keyframe(t, k.position.x));
                    rootPos.ys.Add(new Keyframe(t, k.position.y));
                    rootPos.zs.Add(new Keyframe(t, k.position.z));
                    Vector3 e = Unwrap(k.rotation.eulerAngles, prev, ref hasPrev);
                    prev = e;
                    rootEuler.xs.Add(new Keyframe(t, e.x));
                    rootEuler.ys.Add(new Keyframe(t, e.y));
                    rootEuler.zs.Add(new Keyframe(t, e.z));
                }
                posCurves.Add(rootPos);
                eulerCurves.Add(rootEuler);
            }

            if (take != null && take.performanceFrames != null && take.performanceFrames.Count > 0)
            {
                AddPoseCurves(take.performanceFrames, HeadPath, f => f.headPosition, f => f.headRotation, posCurves, eulerCurves);
                AddPoseCurves(take.performanceFrames, LeftHandPath, f => f.leftHandPosition, f => f.leftHandRotation, posCurves, eulerCurves);
                AddPoseCurves(take.performanceFrames, RightHandPath, f => f.rightHandPosition, f => f.rightHandRotation, posCurves, eulerCurves);
            }

            var sb = new StringBuilder(16384);
            var inv = CultureInfo.InvariantCulture;
            sb.Append("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!74 &7400000\nAnimationClip:\n");
            sb.Append("  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n");
            sb.Append("  m_Name: ").Append(Sanitize(clipName)).Append('\n');
            sb.Append("  serializedVersion: 8\n  m_Legacy: 0\n  m_Compressed: 0\n  m_UseHighQualityCurve: 1\n");
            sb.Append("  m_RotationCurves: []\n  m_CompressedRotationCurves: []\n");
            AppendCombinedCurves(sb, "m_EulerCurves", eulerCurves, inv);
            AppendCombinedCurves(sb, "m_PositionCurves", posCurves, inv);
            sb.Append("  m_ScaleCurves: []\n  m_FloatCurves: []\n  m_PPtrCurves: []\n");
            sb.Append("  m_SampleRate: ").Append(((int)DefaultSampleRate).ToString(inv)).Append('\n');
            sb.Append("  m_WrapMode: 0\n  m_Bounds:\n    m_Center: {x: 0, y: 0, z: 0}\n    m_Extent: {x: 0, y: 0, z: 0}\n");
            sb.Append("  m_ClipBindingConstant:\n    genericBindings:\n");
            for (int i = 0; i < posCurves.Count; i++) AppendBinding(sb, posCurves[i].path, 1, 0);
            for (int i = 0; i < eulerCurves.Count; i++) AppendBinding(sb, eulerCurves[i].path, 4, 4);
            sb.Append("    pptrCurveMapping: []\n");
            sb.Append("  m_AnimationClipSettings:\n    serializedVersion: 2\n    m_AdditiveReferencePoseClip: {fileID: 0}\n    m_AdditiveReferencePoseTime: 0\n");
            sb.Append("    m_StartTime: 0\n    m_StopTime: ").Append(F(duration, inv)).Append('\n');
            sb.Append("    m_OrientationOffsetY: 0\n    m_Level: 0\n    m_CycleOffset: 0\n    m_HasAdditiveReferencePose: 0\n");
            sb.Append("    m_LoopTime: 0\n    m_LoopBlend: 0\n    m_LoopBlendOrientation: 0\n    m_LoopBlendPositionY: 0\n    m_LoopBlendPositionXZ: 0\n");
            sb.Append("    m_KeepOriginalOrientation: 0\n    m_KeepOriginalPositionY: 1\n    m_KeepOriginalPositionXZ: 0\n    m_HeightFromFeet: 0\n    m_Mirror: 0\n");

            sb.Append("  m_EditorCurves:\n");
            for (int i = 0; i < posCurves.Count; i++)
            {
                AppendScalar(sb, posCurves[i].path, "m_LocalPosition.x", posCurves[i].xs, inv);
                AppendScalar(sb, posCurves[i].path, "m_LocalPosition.y", posCurves[i].ys, inv);
                AppendScalar(sb, posCurves[i].path, "m_LocalPosition.z", posCurves[i].zs, inv);
            }
            for (int i = 0; i < eulerCurves.Count; i++)
            {
                AppendScalar(sb, eulerCurves[i].path, "localEulerAnglesRaw.x", eulerCurves[i].xs, inv);
                AppendScalar(sb, eulerCurves[i].path, "localEulerAnglesRaw.y", eulerCurves[i].ys, inv);
                AppendScalar(sb, eulerCurves[i].path, "localEulerAnglesRaw.z", eulerCurves[i].zs, inv);
            }

            if (eulerCurves.Count == 0) sb.Append("  m_EulerEditorCurves: []\n");
            else
            {
                sb.Append("  m_EulerEditorCurves:\n");
                for (int i = 0; i < eulerCurves.Count; i++)
                {
                    AppendEmptyScalar(sb, eulerCurves[i].path, "m_LocalEulerAngles.x");
                    AppendEmptyScalar(sb, eulerCurves[i].path, "m_LocalEulerAngles.y");
                    AppendEmptyScalar(sb, eulerCurves[i].path, "m_LocalEulerAngles.z");
                }
            }
            sb.Append("  m_HasGenericRootTransform: 0\n  m_HasMotionFloatCurves: 0\n  m_Events: []\n");
            return sb.ToString();
        }

        delegate Vector3 PosGetter(PerformancePoseFrame f);
        delegate Quaternion RotGetter(PerformancePoseFrame f);

        static void AddPoseCurves(List<PerformancePoseFrame> frames, string path, PosGetter getPos, RotGetter getRot,
            List<Curve3> posCurves, List<Curve3> eulerCurves)
        {
            var pos = new Curve3 { path = path };
            var eul = new Curve3 { path = path };
            Vector3 prev = Vector3.zero;
            bool hasPrev = false;
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                float t = Mathf.Max(0f, f.time);
                Vector3 p = getPos(f);
                pos.xs.Add(new Keyframe(t, p.x));
                pos.ys.Add(new Keyframe(t, p.y));
                pos.zs.Add(new Keyframe(t, p.z));
                Vector3 e = Unwrap(getRot(f).eulerAngles, prev, ref hasPrev);
                prev = e;
                eul.xs.Add(new Keyframe(t, e.x));
                eul.ys.Add(new Keyframe(t, e.y));
                eul.zs.Add(new Keyframe(t, e.z));
            }
            posCurves.Add(pos);
            eulerCurves.Add(eul);
        }

        /// <summary>欧拉角跨 ±180° 时按最短路径展开，防止播放时角色瞬间翻转。</summary>
        static Vector3 Unwrap(Vector3 raw, Vector3 prev, ref bool hasPrev)
        {
            if (!hasPrev) { hasPrev = true; return raw; }
            return new Vector3(
                prev.x + Mathf.DeltaAngle(prev.x, raw.x),
                prev.y + Mathf.DeltaAngle(prev.y, raw.y),
                prev.z + Mathf.DeltaAngle(prev.z, raw.z));
        }

        static void AppendCombinedCurves(StringBuilder sb, string key, List<Curve3> curves, CultureInfo inv)
        {
            if (curves.Count == 0) { sb.Append("  ").Append(key).Append(": []\n"); return; }
            sb.Append("  ").Append(key).Append(":\n");
            for (int i = 0; i < curves.Count; i++)
            {
                var c = curves[i];
                sb.Append("  - curve:\n      serializedVersion: 2\n      m_Curve:\n");
                for (int k = 0; k < c.xs.Count; k++)
                {
                    sb.Append("      - serializedVersion: 3\n");
                    sb.Append("        time: ").Append(F(c.xs[k].time, inv)).Append('\n');
                    sb.Append("        value: {x: ").Append(F(c.xs[k].value, inv))
                      .Append(", y: ").Append(F(c.ys[k].value, inv))
                      .Append(", z: ").Append(F(c.zs[k].value, inv)).Append("}\n");
                    sb.Append("        inSlope: {x: 0, y: 0, z: 0}\n        outSlope: {x: 0, y: 0, z: 0}\n");
                    sb.Append("        tangentMode: 0\n        weightedMode: 0\n");
                    sb.Append("        inWeight: {x: 0, y: 0.33333334, z: 0.33333334}\n");
                    sb.Append("        outWeight: {x: 0, y: 0.33333334, z: 0.33333334}\n");
                }
                sb.Append("      m_PreInfinity: 2\n      m_PostInfinity: 2\n      m_RotationOrder: 4\n");
                sb.Append("    path: ").Append(c.path).Append('\n');
            }
        }

        static void AppendBinding(StringBuilder sb, string path, int attribute, int customType)
        {
            uint hash = unchecked((uint)Animator.StringToHash(path));
            sb.Append("    - serializedVersion: 2\n");
            sb.Append("      path: ").Append(hash.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("      attribute: ").Append(attribute).Append('\n');
            sb.Append("      script: {fileID: 0}\n      typeID: 4\n");
            sb.Append("      customType: ").Append(customType).Append('\n');
            sb.Append("      isPPtrCurve: 0\n      isIntCurve: 0\n      isSerializeReferenceCurve: 0\n      metaData: 0\n");
        }

        static void AppendScalar(StringBuilder sb, string path, string attribute, List<Keyframe> keys, CultureInfo inv)
        {
            sb.Append("  - serializedVersion: 2\n    curve:\n      serializedVersion: 2\n      m_Curve:\n");
            for (int i = 0; i < keys.Count; i++)
            {
                sb.Append("      - serializedVersion: 3\n");
                sb.Append("        time: ").Append(F(keys[i].time, inv)).Append('\n');
                sb.Append("        value: ").Append(F(keys[i].value, inv)).Append('\n');
                sb.Append("        inSlope: 0\n        outSlope: 0\n        tangentMode: 0\n        weightedMode: 0\n        inWeight: 0\n        outWeight: 0\n");
            }
            sb.Append("      m_PreInfinity: 2\n      m_PostInfinity: 2\n      m_RotationOrder: 4\n");
            sb.Append("    attribute: ").Append(attribute).Append('\n');
            sb.Append("    path: ").Append(path).Append('\n');
            sb.Append("    classID: 4\n    script: {fileID: 0}\n    flags: 0\n");
        }

        static void AppendEmptyScalar(StringBuilder sb, string path, string attribute)
        {
            sb.Append("  - serializedVersion: 2\n    curve:\n      serializedVersion: 2\n      m_Curve: []\n");
            sb.Append("      m_PreInfinity: 2\n      m_PostInfinity: 2\n      m_RotationOrder: 4\n");
            sb.Append("    attribute: ").Append(attribute).Append('\n');
            sb.Append("    path: ").Append(path).Append('\n');
            sb.Append("    classID: 4\n    script: {fileID: 0}\n    flags: 0\n");
        }

        static string F(float v, CultureInfo inv) => v.ToString("0.######", inv);

        static string Sanitize(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "ActorTake";
            var sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }
            return sb.ToString();
        }
    }
}
