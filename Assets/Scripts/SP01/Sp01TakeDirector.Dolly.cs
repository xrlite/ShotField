using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    // Author a B track in the existing sandbox coordinate convention.
    public sealed partial class Sp01TakeDirector
    {
        public string PushFromView(bool save)
        {
            var eye = Camera.main;
            var site = FindAnyObjectByType<Sp01OnSite>();
            var perf = FindAnyObjectByType<Sp01Performance>();
            var bridge = FindAnyObjectByType<Sp01ExportBridge>();
            if (!site || !site.Inside || !eye || !rig || !library || !bridge || !perf || !perf.lead)
                return "请先进入片场并选择演员";
            if (Sp01ToolRail.Recording || Sp01ExportBridge.Exporting) return "请等待当前拍摄完成";
            if (save)
            {
                if (Active != "B") return "先设置 B 机推镜";
                try
                {
                    if (string.IsNullOrEmpty(rig.RecordShot("B", perf.BuildTake()))) return "机位保存失败";
                }
                catch (System.Exception e) { Debug.LogException(e); return "未能保存镜头"; }
                bridge.ExportTimelineVideo(0f);
                return Sp01ExportBridge.Exporting ? "已存 B 机 · 正在出片" : "请检查导出回执";
            }
            var b = rig.CameraOf("B");
            var before = Snapshot("B");
            if (!b || !b.transform.parent || before == null) return "B 机尚未就绪";
            var origin = eye.transform.position;
            var aim = Sp01ShotRig.AimPointOf(perf.lead, rig.aimHeight);
            var delta = aim - origin;
            if (delta.magnitude < .35f) return "请稍微后退再取景";
            var travel = delta.normalized * Mathf.Min(.22f, delta.magnitude * .16f);
            if (Physics.SphereCast(origin, .045f, travel.normalized, out _, travel.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return "前方有遮挡，请换位置";
            var track = new CameraTrajectory();
            for (int i = 0; i <= 30; i++)
            {
                float t = i / 30f;
                var pos = origin + travel * Mathf.SmoothStep(0, 1, t);
                track.AddPoint(t * Mathf.Max(.5f, perf.duration),
                    b.transform.parent.InverseTransformPoint(pos) * Sp01ShotRig.BaseScale,
                    Quaternion.LookRotation(aim - pos), Mathf.Clamp(eye.fieldOfView + 9f, 48f, 65f));
            }
            if (!rig.ApplyTrajectory("B", track)) return "未能设置机位";
            MarkDirty("B");
            library.RecordUndo(before);
            library.UpsertSilent(Snapshot("B"));
            return "已从眼前设置 B 机推镜 · 可撤销";
        }
    }
}