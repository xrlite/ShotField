using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ShotField.Tests.EditMode
{
    /// <summary>标准 Unity .anim 导出硬门槛：Editor 能识别为 AnimationClip、曲线绑定非空、采样值一致、挂载采样姿态变化。</summary>
    public sealed class V5AnimExportEditModeTests
    {
        static Type FindType(string fullName)
        {
#pragma warning disable UAC0005
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullName, false);
                if (t != null) return t;
            }
#pragma warning restore UAC0005
            return null;
        }

        static object NewFrame(Type frameT, float time, Vector3 rootPos, Quaternion rootRot, Vector3 headPos)
        {
            var frame = Activator.CreateInstance(frameT);
            void Set(string n, object v) => frameT.GetField(n).SetValue(frame, v);
            Set("time", time);
            Set("rootPosition", rootPos);
            Set("rootRotation", rootRot);
            Set("headPosition", headPos);
            Set("headRotation", Quaternion.identity);
            Set("leftHandPosition", headPos + Vector3.left * 0.2f);
            Set("leftHandRotation", Quaternion.identity);
            Set("rightHandPosition", headPos + Vector3.right * 0.2f);
            Set("rightHandRotation", Quaternion.identity);
            return frame;
        }

        [Test]
        public void Sp01AnimClipExporter_ProducesLoadableClipWithMatchingCurvesAndSampling()
        {
            var expT = FindType("ShotField.SP01.Sp01AnimClipExporter");
            Assert.IsNotNull(expT, "Sp01AnimClipExporter type missing");
            var takeT = FindType("ShotField.Core.ActorTake");
            Assert.IsNotNull(takeT, "ActorTake type missing");
            var frameT = FindType("ShotField.Core.PerformancePoseFrame");
            Assert.IsNotNull(frameT, "PerformancePoseFrame type missing");

            var take = Activator.CreateInstance(takeT);
            takeT.GetField("takeId").SetValue(take, "Take_EditProbe");
            takeT.GetMethod("AddKeyframe").Invoke(take, new object[] { 0f, new Vector3(0f, 0f, 0f), Quaternion.identity, "start" });
            takeT.GetMethod("AddKeyframe").Invoke(take, new object[] { 0.5f, new Vector3(0.5f, 0.1f, 0f), Quaternion.Euler(0f, 45f, 0f), "mid" });
            takeT.GetMethod("AddKeyframe").Invoke(take, new object[] { 1f, new Vector3(1f, 0.2f, 0f), Quaternion.Euler(0f, 90f, 0f), "end" });

            var listT = typeof(System.Collections.Generic.List<>).MakeGenericType(frameT);
            var frames = (IList)Activator.CreateInstance(listT);
            frames.Add(NewFrame(frameT, 0f, Vector3.zero, Quaternion.identity, new Vector3(0f, 1.5f, 0f)));
            frames.Add(NewFrame(frameT, 1f, Vector3.zero, Quaternion.identity, new Vector3(0.5f, 1.5f, 0f)));
            takeT.GetField("performanceFrames").SetValue(take, frames);

            string dir = "Assets/TmpAnimExporterTest";
            Directory.CreateDirectory(dir);
            string path = dir + "/Take_EditProbe.anim";
            if (File.Exists(path)) File.Delete(path);
            var method = expT.GetMethod("WriteAnimationClipYaml", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(method, "WriteAnimationClipYaml missing");
            var args = new object[] { take, path, null, "Take_EditProbe" };
            bool ok = (bool)method.Invoke(null, args);
            Assert.IsTrue(ok, "write failed: " + args[2]);
            try
            {
                AssetDatabase.Refresh();
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                Assert.IsNotNull(clip, "Editor failed to load exported .anim as AnimationClip");
                var bindings = AnimationUtility.GetCurveBindings(clip);
                Assert.IsNotEmpty(bindings, "GetCurveBindings empty");
                bool hasRootPos = false, hasRootRot = false, hasHeadPos = false;
                foreach (var b in bindings)
                {
                    if (b.path == "Root" && b.propertyName == "m_LocalPosition.x") hasRootPos = true;
                    if (b.path == "Root" && b.propertyName == "localEulerAnglesRaw.y") hasRootRot = true;
                    if (b.path == "Root/Head" && b.propertyName == "m_LocalPosition.x") hasHeadPos = true;
                }
                Assert.IsTrue(hasRootPos && hasRootRot && hasHeadPos, "missing expected bindings:\n" + DumpBindings(bindings));

                var rootX = AnimationUtility.GetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve("Root", typeof(Transform), "m_LocalPosition.x"));
                Assert.IsNotNull(rootX, "Root x curve null");
                Assert.AreEqual(0.5f, rootX.Evaluate(0.5f), 0.01f, "Root x at 0.5 must match source 0.5");
                Assert.AreEqual(1.0f, rootX.Evaluate(1.0f), 0.01f, "Root x at 1.0 must match source 1.0");
                var rootYaw = AnimationUtility.GetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve("Root", typeof(Transform), "localEulerAnglesRaw.y"));
                Assert.IsNotNull(rootYaw, "Root euler y curve null");
                Assert.AreEqual(45f, rootYaw.Evaluate(0.5f), 2f, "Root yaw at 0.5 must match 45");
                var headX = AnimationUtility.GetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve("Root/Head", typeof(Transform), "m_LocalPosition.x"));
                Assert.IsNotNull(headX, "Head x curve null");
                Assert.AreEqual(0.25f, headX.Evaluate(0.5f), 0.02f, "Head x at 0.5 must match 0.25");

                // 挂载采样：创建 Root/Head 层级，clip.SampleAnimation 0.5s 后姿态应随时间变化且等于曲线值。
                var host = new GameObject("ActorHost");
                var root = new GameObject("Root");
                root.transform.SetParent(host.transform, false);
                var head = new GameObject("Head");
                head.transform.SetParent(root.transform, false);
                try
                {
                    clip.SampleAnimation(host, 0.5f);
                    Assert.AreEqual(0.5f, root.transform.localPosition.x, 0.02f, "sampled root x at 0.5s");
                    Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(0f, root.transform.localEulerAngles.y)), 30f,
                        "sampled root yaw should move at 0.5s");
                    Assert.AreEqual(0.25f, head.transform.localPosition.x, 0.05f, "sampled head x at 0.5s");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(host);
                }
            }
            finally
            {
                AssetDatabase.DeleteAsset(dir);
            }
        }

        static string DumpBindings(EditorCurveBinding[] bs)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var b in bs) sb.Append(b.path).Append(" | ").Append(b.propertyName).Append('\n');
            return sb.ToString();
        }
    }
}
