using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ShotField.Core;
using ShotField.SP01.V5.Architecture;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public static class V5ProductionAspectAndDeliver
    {
        [Serializable] sealed class ShotNote
        {
            public string scene, shotId, camera, dialogue, action;
            public int revision;
            public double start, duration;
        }
        [Serializable] sealed class Production
        {
            public int width = 1920, height = 1080;
            public List<ShotNote> shots = new();
        }

        static Production data = new();
        static string file;
        public static int Width => data.width;
        public static int Height => data.height;
        public static float Aspect => Width / (float)Height;
        public static string Format => $"{Width} × {Height}";

        public static Vector2 Fit(float w, float h) =>
            new Vector2(Mathf.Min(w, h * Aspect), Mathf.Min(h, w / Aspect));

        public static Vector2Int PreviewSize(int edge)
        {
            var size = Fit(edge, edge);
            return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(size.x)), Mathf.Max(1, Mathf.RoundToInt(size.y)));
        }

        public static void LoadProject()
        {
            string path = Path.Combine(Sp01Root.SaveDirOverride, "production.json");
            if (path == file) return;
            var saved = File.Exists(path) ? JsonUtility.FromJson<Production>(File.ReadAllText(path)) : null;
            data = saved != null && Valid(saved.width, saved.height) ? saved : new Production();
            file = path;
            Apply(UnityEngine.Object.FindAnyObjectByType<Sp01ExportBridge>());
        }

        static bool Valid(int w, int h) => w > 0 && h > 0 && w <= SystemInfo.maxTextureSize &&
            h <= SystemInfo.maxTextureSize && (long)w * h <= int.MaxValue / 4;

        static void Persist()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + ".writing";
            File.WriteAllText(temp, JsonUtility.ToJson(data, true));
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }

        public static void Apply(Sp01ExportBridge bridge)
        {
            if (!bridge) return;
            bridge.clayWidth = Width;
            bridge.clayHeight = Height;
            if (bridge.FilmCamera) bridge.FilmCamera.aspect = Aspect;
            if (!bridge.rig) return;
            if (bridge.rig.cameraA) bridge.rig.cameraA.aspect = Aspect;
            if (bridge.rig.cameraB) bridge.rig.cameraB.aspect = Aspect;
        }

        public static string SetFormat(string spec)
        {
            if (Sp01ExportBridge.FilmBusy) return "出片期间不能切换画幅";
            LoadProject();
            var parts = (spec ?? "").Trim().Split('x','X','×',':','：');
            if (parts.Length != 2 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double a)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double b)
                || !(a > 0 && b > 0)) return "请复制比例或分辨率，例如 2.39:1 或 2048x858";
            bool ratio = spec.Contains(":") || spec.Contains("：");
            double scale = ratio ? 1920d / Math.Max(a,b) : 1;
            int w = ratio ? Math.Max(2, (int)Math.Round(a * scale / 2) * 2) : (int)a;
            int h = ratio ? Math.Max(2, (int)Math.Round(b * scale / 2) * 2) : (int)b;
            if (ratio && a == 2.39 && b == 1) { w = 2390; h = 1000; }
            if (!Valid(w,h) || !double.IsFinite(a+b) || (!ratio && (a != w || b != h)))
                return "分辨率超出设备限制或不是正整数";
            int oldW = Width, oldH = Height;
            data.width = w;
            data.height = h;
            try { Persist(); } catch { data.width = oldW; data.height = oldH; throw; }
            Apply(UnityEngine.Object.FindAnyObjectByType<Sp01ExportBridge>());
            return "画幅 " + Format;
        }

        static ShotPassportDto Shot(Sp01ExportBridge bridge)
        {
            if (!bridge || !bridge.rig || !bridge.FilmCamera) return null;
            var custom = bridge.FilmCamera.GetComponent<Sp01CameraItem>();
            string id = custom ? custom.GetComponent<Sp01Piece>()?.pieceId : bridge.rig.ActiveCamera;
            // 0.2.4：导出同样尊重用户在序列里明确选中的 Take，而不是一律取最新一条。
            var dto = bridge.rig.LoadShot(id, Sp01Sequence.SelectedTakeFor(id));
            return dto ?? bridge.rig.LoadShot(id);
        }

        // The list is ordered, with no fixed shot or duration budget.
        public static string SaveNote(Sp01ExportBridge bridge, string note)
        {
            LoadProject();
            var dto = Shot(bridge);
            if (dto?.cameraTrajectory == null) return "请先保存镜头";
            var fields = (note ?? "").Trim().Split(new[]{'|'}, 3);
            if (fields.Length != 3) return "复制 场次|台词|动作 后再点备注";
            var row = data.shots.Find(x => x.shotId == dto.shot_id && x.camera == dto.cameraId && x.revision == dto.revision);
            if (row == null) { row = new ShotNote(); data.shots.Add(row); }
            row.shotId = dto.shot_id;
            row.revision = dto.revision;
            row.camera = dto.cameraId;
            row.scene = fields[0];
            row.dialogue = fields[1];
            row.action = fields[2];
            row.duration = dto.cameraTrajectory.duration;
            double cursor = 0;
            foreach (var shot in data.shots) { shot.start = cursor; cursor += shot.duration; }
            Persist();
            return $"已存 {dto.shot_id} · 清单共 {data.shots.Count} 镜";
        }

        public static string Deliver(Sp01ExportBridge bridge, ActorTake edited)
        {
            LoadProject();
            var dto = Shot(bridge);
            if (dto?.cameraTrajectory == null || Sp01ToolRail.Recording || Sp01Session.Replaying || Sp01ExportBridge.FilmBusy)
                return "请先停机并保存当前镜头";
            Apply(bridge);
            var take = edited ?? dto.ToShot()?.take ?? bridge.perf?.BuildTake();
            if (take == null || take.Count == 0) return "请先录制或安排表演";
            var row = data.shots.Find(x => x.shotId == dto.shot_id && x.camera == dto.cameraId && x.revision == dto.revision);
            var plan = new HybridClipPlanDto {
                shotId = dto.shot_id, takeId = take.takeId, path = HybridRenderPath.Deterministic3D,
                startSeconds = row?.start ?? 0, durationSeconds = dto.cameraTrajectory.duration,
                referenceImages = new[]{"first.png","last.png"}, passportRef = "passport.json",
                handoffTextRef = "prompt.txt", animationClipRef = "performance.anim"
            };
            dto.actorTake = take.ToDto();
            dto.cameraExtras ??= new ShotPassportDto.CameraExtras();
            dto.cameraExtras.aspect = Aspect;
            string dir = Path.Combine(bridge.ExportRoot, "Hybrid_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff"));
            Directory.CreateDirectory(dir);
            string FileAt(string name) => Path.Combine(dir, name);
            if (!Sp01AnimClipExporter.WriteAnimationClipYaml(take, FileAt(plan.animationClipRef), out var error))
                return "动作导出失败 · " + error;
            bridge.WriteBookends(dto, FileAt("first.png"), FileAt("last.png"));
            File.WriteAllText(FileAt(plan.passportRef), JsonUtility.ToJson(dto, true));
            File.WriteAllText(FileAt("sequence.json"), JsonUtility.ToJson(data, true));
            File.WriteAllText(FileAt(plan.handoffTextRef),
                $"场次 {row?.scene}\n镜号 {dto.shot_id} / {dto.cameraId} / r{dto.revision}\n画幅 {Format}\n" +
                $"时长 {plan.durationSeconds:0.###} 秒\n意图 {dto.intent}\n台词 {row?.dialogue}\n动作 {row?.action}\n" +
                "以 first.png 和 last.png 为首尾构图，保持主体、服装和光向连续。运镜参考 passport.json。");
            File.WriteAllText(FileAt("plan.json"), JsonUtility.ToJson(plan, true));
            Debug.Log("[SP01IP] hybrid " + dir);
            return "已导出到 Exports/" + Path.GetFileName(dir);
        }
    }
}
