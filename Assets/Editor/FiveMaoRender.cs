#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShotField.EditorTools
{
    public static class FiveMaoRender
    {
        private static bool _queued;

        public static string Stills(string folder)
        {
            if (!Directory.Exists(folder)) return "Create the checked evidence folder first.";
            using var cut = CurrentCut();
            if (!FilmCaptureRig.TryCreateTarget(cut.Camera, 960, 540, out var target, out string error)) return error;
            try
            {
                for (int i=0;i<FiveMaoCut.ShotNumbers.Length;i++)
                {
                    cut.Apply(i,i==1?.79f:i==6?.80f:.57f);
                    FilmCaptureRig.RenderStill(cut.Camera,target,Path.Combine(folder,$"Shot_{FiveMaoCut.ShotNumbers[i]:00}.png"));
                }
                return "8 desktop render references / 960x540";
            }
            finally
            {
                target.Release(); UnityEngine.Object.DestroyImmediate(target);
                cut.Apply(2,.61f);
            }
        }

        public static string QueueMovie(string outputPath)
        {
            if (_queued) return "Render already queued.";
            if (File.Exists(outputPath)) return "Output already exists; choose a new version.";
            if (!Directory.Exists(Path.GetDirectoryName(outputPath))) return "Evidence directory missing.";
            using (CurrentCut()) { }
            _queued=true;
            EditorApplication.CallbackFunction pending = null;
            pending = () =>
            {
                EditorApplication.update -= pending;
                Render(outputPath);
            };
            EditorApplication.update += pending;
            return "Queued 8-shot 52-second Editor render.";
        }

        private static FiveMaoCut CurrentCut()
        {
            var scene=SceneManager.GetActiveScene();
            if (scene.path!=FiveMaoSetBuilder.ScenePath) throw new InvalidOperationException("Open FiveMaoNight scene first.");
            var set=scene.GetRootGameObjects().FirstOrDefault(x=>x.name=="FiveMao_Night_Set");
            if (set==null) throw new InvalidOperationException("Missing FiveMao_Night_Set.");
            return new FiveMaoCut(set.transform);
        }

        private static void Render(string outputPath)
        {
            FiveMaoCut cut=null;
            try
            {
                cut=CurrentCut();
                float[] timeMarks = {4f,12.7f,19.7f,26.8f,31.8f,36.8f,44.2f,48.5f};
                using var skins = cut.FreezeSkins();
                string result=FilmCaptureRigVideo.RenderMovie(cut.Camera,1920,1080,24,52f,
                    t => { cut.Seek(t); skins.Sample(); }, outputPath,
                    p=>{ if (Mathf.RoundToInt(p*52f)%8==0) Debug.Log($"[FiveMao] encoding {p:P0}"); },
                    timeMarks,Path.GetDirectoryName(outputPath));
                File.WriteAllText(outputPath+".txt",result);
                Debug.Log("[FiveMao] "+result);
            }
            catch(Exception ex)
            {
                File.WriteAllText(outputPath+".txt",ex.ToString());
                Debug.LogError("[FiveMao] "+ex.Message);
            }
            finally
            {
                try { cut?.Apply(2,.61f); } finally { cut?.Dispose(); }
                _queued=false;
            }
        }
    }
}
#endif
