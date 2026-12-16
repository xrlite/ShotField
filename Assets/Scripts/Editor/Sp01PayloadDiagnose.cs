using System;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShotField.EditorTools
{
    // 诊断 SpatialAdapter 载荷导出：直接反射调用包内 ExportAll，并抓取期间所有 Error。
    public static class Sp01PayloadDiagnose
    {
        static readonly StringBuilder Sb = new StringBuilder();
        static int _errs;

        public static string Run()
        {
            Sb.Length = 0;
            _errs = 0;
            Application.LogCallback cb = OnLog;
            Application.logMessageReceived += cb;
            try
            {
                var asm = FindAsm();
                if (asm == null) return "asm_not_found";
                var t = asm.GetType("ByteDance.PICO.SpatialAdapter.Exporter.Editor.AssetExportManager");
                if (t == null) return "type_not_found";
                var m = t.GetMethod("ExportAll", BindingFlags.Public | BindingFlags.Static);
                if (m == null) return "method_not_found";
                var init = t.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static);
                if (init != null)
                {
                    init.Invoke(null, new object[] { false });
                    Sb.AppendLine("Initialize_false_ok");
                }
                m.Invoke(null, new object[] { false });
                Sb.AppendLine("ExportAll_false_returned");
            }
            catch (Exception e)
            {
                Sb.AppendLine("EX " + e.GetType().Name + ": " + e.Message);
                if (e.InnerException != null) Sb.AppendLine("INNER " + e.InnerException.GetType().Name + ": " + e.InnerException.Message);
            }
            finally
            {
                Application.logMessageReceived -= cb;
            }
            Sb.AppendLine("errors_during_export=" + _errs);
            return Sb.ToString();
        }

        public static string RunScene()
        {
            Sb.Length = 0;
            _errs = 0;
            Application.LogCallback cb = OnLog;
            Application.logMessageReceived += cb;
            try
            {
                var asm = FindAsm();
                if (asm == null) return "asm_not_found";
                var t = asm.GetType("ByteDance.PICO.SpatialAdapter.Exporter.Editor.AssetExportManager");
                if (t == null) return "type_not_found";
                var m = t.GetMethod("ExportAsset", BindingFlags.Public | BindingFlags.Static);
                if (m == null) return "method_not_found";
                var r = m.Invoke(null, new object[] { "Assets/Scenes/SP01_MVP.unity" });
                Sb.AppendLine("ExportAsset_result=" + r);
            }
            catch (Exception e)
            {
                Sb.AppendLine("EX " + e.GetType().Name + ": " + e.Message);
                if (e.InnerException != null)
                {
                    Sb.AppendLine("INNER " + e.InnerException.GetType().Name + ": " + e.InnerException.Message);
                    Sb.AppendLine("TRACE " + e.InnerException.StackTrace);
                }
            }
            finally
            {
                Application.logMessageReceived -= cb;
            }
            Sb.AppendLine("errors_during_export=" + _errs);
            return Sb.ToString();
        }

        public static string State()
        {
            var sb = new StringBuilder();
            var sp = Application.streamingAssetsPath + "/SpatialAdapterExport";
            sb.AppendLine("exists=" + System.IO.Directory.Exists(sp));
            if (System.IO.Directory.Exists(sp))
            {
                foreach (var f in System.IO.Directory.GetFiles(sp, "*", System.IO.SearchOption.AllDirectories))
                {
                    sb.AppendLine("  " + f.Substring(sp.Length) + " " + new System.IO.FileInfo(f).Length);
                }
            }
            var temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SpatialAdapterExport");
            sb.AppendLine("temp=" + temp + " exists=" + System.IO.Directory.Exists(temp));
            return sb.ToString();
        }

        static Assembly FindAsm()
        {
            foreach (var type in TypeCache.GetTypesWithAttribute<InitializeOnLoadAttribute>())
            {
                if (type.Namespace == "ByteDance.PICO.SpatialAdapter.Exporter.Editor")
                    return type.Assembly;
            }
            return null;
        }

        static void OnLog(string cond, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                _errs++;
                Sb.AppendLine("[ERR] " + cond);
            }
        }
    }
}
