#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using ShotField.RuntimeUI;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShotField.EditorTools
{
    public static class WarmHallW1LookCapture
    {
        private const string PoseFile = "Scripts/Editor/LookPoses/w1_poses.json";

        [Serializable]
        private sealed class PoseSet
        {
            public Pose[] poses;
        }

        [Serializable]
        private sealed class Pose
        {
            public string name, mode;
            public Vector3 position, lookAt;
            public float fov;
            public int width, height;
        }

        [Serializable]
        private sealed class Evidence
        {
            public string camera, quality, pipeline, mode, sceneMd5, commit;
            public Vector3 position, rotation;
            public float fov;
            public int width, height, gameViewDrawCalls, gameViewTriangles, realtimeLights;
        }

        public static string Capture(string name, string stage, string folderName, string commit)
        {
            if (stage != "before" && stage != "after") throw new ArgumentException(nameof(stage));
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var tabletop = Object.FindAnyObjectByType<TabletopDirector>();
            if (!Application.isPlaying || scene.path != BuildAndroid.ScenePath || tabletop == null)
                throw new InvalidOperationException("Load SC01_Main in Play Mode.");

            var poses = JsonUtility.FromJson<PoseSet>(File.ReadAllText(Path.Combine(Application.dataPath, PoseFile)));
            var pose = Array.Find(poses.poses, item => item.name == name);
            if (pose == null || tabletop.currentMode.ToString() != pose.mode)
                throw new InvalidOperationException($"Capture {name} requires the authored pose and matching scale mode.");

            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../05_验证记录/2026-11", folderName));
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, name + "_" + stage);
            if (File.Exists(path + ".png") || File.Exists(path + ".json"))
                throw new IOException("Capture already exists: " + path);
            var quality = QualitySettings.GetQualityLevel();
            var mobile = Array.IndexOf(QualitySettings.names, "Mobile");
            if (mobile < 0) throw new InvalidOperationException("Mobile quality is unavailable.");

            var holder = new GameObject("W1Look_" + name) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                QualitySettings.SetQualityLevel(mobile, true);
                var camera = holder.AddComponent<Camera>();
                camera.enabled = false;
                camera.allowHDR = false;
                camera.nearClipPlane = 0.04f;
                camera.farClipPlane = 50f;
                camera.fieldOfView = pose.fov;
                camera.aspect = (float)pose.width / pose.height;
                holder.transform.SetPositionAndRotation(pose.position,
                    Quaternion.LookRotation(pose.lookAt - pose.position));
                EnablePostProcessing(camera);
                var metadata = Measure(camera, pose, scene.path, commit);
                File.WriteAllBytes(path + ".png", FrameExportUtility.RenderCameraToPng(camera, pose.width, pose.height));
                File.WriteAllText(path + ".json", JsonUtility.ToJson(metadata, true));
                return path + ".png";
            }
            finally
            {
                Object.DestroyImmediate(holder);
                QualitySettings.SetQualityLevel(quality, true);
            }
        }

        private static void EnablePostProcessing(Camera camera)
        {
            const string typeName = "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime";
            var component = camera.gameObject.AddComponent(Type.GetType(typeName, true));
            var settings = new SerializedObject(component);
            settings.FindProperty("m_RenderPostProcessing").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Evidence Measure(Camera camera, Pose pose, string scenePath, string commit)
        {
            var data = new Evidence
            {
                camera = camera.name, quality = QualitySettings.names[QualitySettings.GetQualityLevel()],
                pipeline = GraphicsSettings.currentRenderPipeline.name, mode = pose.mode, commit = commit,
                position = camera.transform.position, rotation = camera.transform.eulerAngles,
                fov = pose.fov, width = pose.width, height = pose.height,
                gameViewDrawCalls = UnityStats.drawCalls, gameViewTriangles = UnityStats.triangles
            };
            using (var md5 = MD5.Create())
            using (var input = File.OpenRead(scenePath))
                data.sceneMd5 = BitConverter.ToString(md5.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (light.enabled && light.lightmapBakeType == LightmapBakeType.Realtime) data.realtimeLights++;
            return data;
        }
    }
}
#endif
