// SP01 交付物出口：把 Core 里已经写好的导出能力接到 SP01 现有数据上。
//
// 不新建第二套导出，也不新建第二套数据结构：
//   镜头数据 = Sp01TakeDirector.Snapshot()（ShotData，与 ShotLibrary 同源）
//   表演数据 = Sp01Performance.BuildTake()（ActorTake）
//   护照     = ShotPassportStore / ShotPassportMapper（Core 既有）
//   参考包   = ShotPackageExporter / ShotPackageDynamicExporter（Core 既有）
//   链清单   = ChainExporter + TimelineChainModel.AddCapture(ShotData)（Core 既有）
//   交接文本 = Sp01HandoffText（SP01 既有，此前没有任何代码调用它）
//   成片视频 = IPrevisVideoRecorder 的既有实现 VideoRecorderController
//
// 为什么单独一个组件：Sp01Root 已贴着 200 行红线，导出属于交付出口，不该挤进录制入口。

using System.Collections.Generic;
using System.IO;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01ExportBridge : MonoBehaviour
    {
        [Tooltip("留空自动取同物体上的 Sp01ShotRig")]
        public Sp01ShotRig rig;
        [Tooltip("留空自动取同物体上的 Sp01Performance")]
        public Sp01Performance perf;
        [Tooltip("留空自动取同物体上的 Sp01TakeDirector")]
        public Sp01TakeDirector director;
        [Tooltip("留空自动取 Sp01PassportData 上的 ShotLibrary")]
        public ShotLibrary library;

        [Header("白模参考帧")]
        public int clayWidth = 512;
        public int clayHeight = 288;
        public int clayFps = 12;
        [Range(1, 120)] public int clayFrameCount = 12;
        [Tooltip("导出全部交付物时附带标准 Unity .anim 表演动作资产")]
        public bool exportAnimWithDeliverables = true;

        /// <summary>本次导出的回执行；每行都是「实际路径 + 实际字节数」。</summary>
        public List<string> LastReport { get; } = new List<string>();

        /// <summary>交付物根目录：跟随 SP01 的存档口径，设备端落到应用私有目录。</summary>
        public string ExportRoot => Path.Combine(Sp01Root.SaveDirOverride, "Exports");

        public UnityEngine.Camera FilmCamera => rig != null ? rig.filmCamera : null;

        void Awake() => ResolveRefs();

        void ResolveRefs()
        {
            if (rig == null) rig = GetComponent<Sp01ShotRig>();
            if (perf == null) perf = GetComponent<Sp01Performance>();
            if (director == null) director = GetComponent<Sp01TakeDirector>();
            if (library == null)
            {
                var go = transform.Find("Sp01PassportData");
                if (go != null) library = go.GetComponent<ShotLibrary>();
            }
        }

        /// <summary>抓一帧白模画面（PNG 字节）。离屏渲染，完事立即释放，不留常驻 RT。</summary>
        public byte[] GrabClayFrame()
        {
            var cam = FilmCamera;
            if (cam == null) return null;
            int w = Mathf.Clamp(clayWidth, 1, SystemInfo.maxTextureSize);
            int h = Mathf.Clamp(clayHeight, 1, SystemInfo.maxTextureSize);
            float oldAspect = cam.aspect;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            Texture2D tex = null;
            try
            {
                cam.targetTexture = rt;
                cam.aspect = (float)w / h;
                PrevisCameraRender.RenderScene(cam);
                RenderTexture.active = rt;
                tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
                tex.Apply(false);
                // 参考帧也是给人看、给模型看的：读回值是线性域，不编码会整体偏暗。
                PrevisCameraRender.EncodeLinearToSrgb(tex);
                return tex.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = prevActive;
                cam.targetTexture = prevTarget;
                cam.aspect = oldAspect;
                if (tex != null) Destroy(tex);
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>沿某一机位的轨迹等间隔抓一组白模帧，抓完把相机与演员都放回原位。</summary>
        public List<byte[]> CollectClayFrames(string cam)
        {
            var frames = new List<byte[]>();
            if (rig == null || FilmCamera == null) return frames;
            string restore = rig.ActiveCamera;
            var shot = rig.LoadShot(cam)?.ToShot();
            if (shot?.trajectory == null) return frames;
            float dur = shot.trajectory.totalDuration;
            int n = Mathf.Clamp(clayFrameCount, 1, 120);
            // 白模帧是给外部生成用的参考：人物必须跟着走，否则参考里只有镜头在动。
            var cast = perf != null && perf.lead != null ? perf.lead.parent : null;
            var saved = CaptureCast(cast);
            try
            {
                for (int i = 0; i < n; i++)
                {
                    float u = n == 1 ? 0f : (float)i / (n - 1);
                    if (!rig.CameraOf(cam)) continue;
                    if (perf != null) perf.ApplyAt(u);
                    PlaceRecorded(cam, shot, dur * u);
                    var png = GrabClayFrame();
                    if (png != null) frames.Add(png);
                }
            }
            finally
            {
                RestoreCast(cast, saved);
                rig.Cut(restore, restore == "B" ? rig.bDuration : 0f);
            }
            return frames;
        }

        /// <summary>一次出齐 SP01 的全部交付物：先落 A/B 护照，再出包、清单与交接文本。</summary>
        public void ExportAllDeliverables()
        {
            LastReport.Clear();
            ResolveRefs();
            if (director == null || rig == null)
            {
                Note("[SP01EXP] 缺 Sp01TakeDirector 或 Sp01ShotRig，导出终止。");
                return;
            }
            string active = rig.ActiveCamera;
            try
            {
                if (rig.LoadShot("A") == null && rig.LoadShot("B") == null) { Note("请先拍摄并保存镜头"); return; }
                Directory.CreateDirectory(ExportRoot);
                WriteHandoffText();
                ExportReferenceZips();
                ExportDynamicZip(rig.LoadShot("B") != null ? "B" : "A");
                ExportChainManifest();
                if (exportAnimWithDeliverables) ExportPerformanceToUnityAnim();
                Note("已导出：" + ExportRoot + "（参考包 + 交接说明，设备端不出视频）");
            }
            finally { rig.Cut(active, active == "B" ? rig.bDuration : 0f); }
        }

        /// <summary>把当前表演（ActorTake）导出为标准 Unity .anim 动作资产，返回落盘路径（失败返回 null）。</summary>
        public string ExportPerformanceToUnityAnim(string cam = null)
        {
            ResolveRefs();
            ActorTake take = null;
            if (rig != null)
            {
                string which = string.IsNullOrEmpty(cam) ? rig.ActiveCamera : cam;
                var shot = rig.LoadShot(which)?.ToShot();
                if (shot?.take != null && shot.take.keyframes != null && shot.take.keyframes.Count > 0)
                    take = shot.take;
            }
            var recorder = V5.V5ActorPerformanceRecorder.Instance;
            string actor = recorder?.ActiveId ?? take?.actorId;
            if (actor != null && string.IsNullOrEmpty(cam)) take = recorder?.Take(actor) ?? take;
            if (take == null && perf != null) take = perf.BuildTake();
            if (take == null || take.keyframes == null || take.keyframes.Count == 0)
            {
                Note("[SP01EXP] .anim 导出：没有可用的表演数据（先排走位或录一条表演）");
                return null;
            }
            try
            {
                Directory.CreateDirectory(ExportRoot);
                string name = string.IsNullOrEmpty(take.takeId) ? "performance" : take.takeId;
                string path = Path.Combine(ExportRoot, name + ".anim");
                if (!Sp01AnimClipExporter.WriteAnimationClipYaml(take, path, out string err, name))
                {
                    Note("[SP01EXP] .anim 导出失败：" + err);
                    return null;
                }
                NoteArtifact("Unity .anim 动作资产", path);
                return path;
            }
            catch (System.Exception e)
            {
                Note("[SP01EXP] .anim 导出失败：" + e.GetType().Name + " " + e.Message);
                return null;
            }
        }

        internal void WriteBookends(ShotPassportDto dto, string first, string last)
        {
            ResolveRefs();
            var shot = dto.ToShot();
            var camera = FilmCamera;
            if (!camera || shot?.trajectory == null || shot.trajectory.Count == 0)
                throw new InvalidDataException("缺少镜头轨迹");
            var pose = new Pose(camera.transform.position, camera.transform.rotation);
            float fov = camera.fieldOfView;
            var stage = Sp01EntityRegistry.Stage;
            var saved = CaptureCast(stage);
            var props = FindObjectsByType<V5.V5PhysicalPropInteract>();
            using var isolation = Sp01CaptureIsolation.Hide(camera);
            try
            {
                void Capture(float u, string path)
                {
                    float t = shot.trajectory.totalDuration * u;
                    perf?.ApplyAt(u);
                    V5.V5ActorPerformanceRecorder.Instance?.ApplyTracks(t);
                    if (shot.take != null)
                    {
                        var actor = Sp01EntityRegistry.Resolve(shot.take.actorId)?.Anchor;
                        if (actor && shot.take.TrySamplePose(t, out var frame))
                            V5.V5CharacterSwapper.Bind(actor, shot.take.actorId).Pose(frame);
                        else if (actor && shot.take.Count > 0 && shot.take.takeId?.StartsWith("SP01_") == true)
                        {
                            var key = shot.take.Evaluate(t);
                            actor.SetLocalPositionAndRotation(key.position, key.rotation);
                        }
                    }
                    foreach (var prop in props) prop.Follow();
                    var point = shot.trajectory.Evaluate(t);
                    if (camera.GetComponent<Sp01CameraItem>())
                    {
                        camera.transform.SetPositionAndRotation(point.position, point.rotation);
                        camera.fieldOfView = point.fieldOfView;
                    }
                    else rig.ApplyPlacement(point.position, point.rotation, point.fieldOfView);
                    var bytes = GrabClayFrame();
                    if (bytes == null || bytes.Length == 0) throw new IOException("抓帧失败");
                    File.WriteAllBytes(path, bytes);
                }
                Capture(0, first);
                Capture(1, last);
            }
            finally
            {
                RestoreCast(stage, saved);
                camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
                camera.fieldOfView = fov;
            }
        }

        void Note(string line)
        {
            LastReport.Add(line);
            Debug.Log(line);
        }

        /// <summary>回执一行：只报实际存在的文件，报实际字节数，没落盘就直说没落盘。</summary>
        void NoteArtifact(string label, string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                Note("[SP01EXP] " + label + "：未生成");
                return;
            }
            Note("[SP01EXP] " + label + " path=" + path + " bytes=" + new FileInfo(path).Length);
        }
    }
}
