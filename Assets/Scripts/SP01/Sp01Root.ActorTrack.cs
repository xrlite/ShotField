using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01Root
    {
        ActorTake BeginActorTrack()
        {
            if (!m_Actor) return null;
            var item = m_Actor.GetComponent<Sp01WorldItem>();
            return new ActorTake { takeId = item ? "SP01_Local_1" : "SP01_E3", actorId = item ? item.Id : m_Actor.name };
        }

        void LateUpdate()
        {
            if (m_ActiveTake == null || !m_Actor || !m_Recorder ||
                m_Recorder.CurrentState != ShotField.RuntimeUI.CameraMotionRecorder.State.Recording) return;
            float t = m_Recorder.rawTrajectory.totalDuration;
            if (t > m_ActiveTake.duration) SampleActor(t, "motion");
        }

        void SampleActor(float t, string tag)
        {
            if (m_ActiveTake == null || !m_Actor) return;
            bool local = m_ActiveTake.takeId == "SP01_Local_1";
            m_ActiveTake.AddKeyframe(t, local ? m_Actor.localPosition : m_Actor.position,
                local ? m_Actor.localRotation : m_Actor.rotation, tag);
        }

        void NormalizeAndSyncRig()
        {
            var traj = m_ActiveShot != null ? m_ActiveShot.trajectory : null;
            if (traj == null || traj.Count == 0) return;
            if (Stage != null && m_FilmCamera != null && m_FilmCamera.transform.IsChildOf(Stage) &&
                Mathf.Abs(Stage.lossyScale.x - Sp01ShotRig.BaseScale) > 0.01f)
            {
                for (int i = 0; i < traj.points.Count; i++)
                {
                    var pt = traj.points[i];
                    pt.position = Stage.InverseTransformPoint(pt.position) * Sp01ShotRig.BaseScale;
                    traj.points[i] = pt;
                }
            }
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            if (rig == null) return;
            if (m_ActiveShot.cameraId == Sp01ShotRig.CameraIdA) rig.ApplyTrajectory("A", traj, false);
            else if (m_ActiveShot.cameraId == Sp01ShotRig.CameraIdB) rig.ApplyTrajectory("B", traj, false);
        }
    }
}
