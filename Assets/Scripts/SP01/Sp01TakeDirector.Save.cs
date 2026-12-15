using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01TakeDirector
    {
        // Saving a set must not invent a B take or leave the director on another camera.
        public string SaveBoth()
        {
            if (!rig || Sp01Projects.Home) return "请先打开作品";
            if (Sp01ToolRail.Recording || IsReplaying || Sp01ExportBridge.FilmBusy) return "请先结束拍摄或回看";
            string active = rig.ActiveCamera;
            var camera = rig.filmCamera;
            var time = rig.Playhead;
            bool writing = false;
            try
            {
                if (string.IsNullOrEmpty(Sp01ProjectDocument.SaveFromScene())) return "场景保存失败";
                if (!m_DirtyA && !m_DirtyB) return "场景已保存，镜头未改动";
                writing = true;
                if (m_DirtyA) m_DirtyA = !StoreEdit("A");
                if (m_DirtyB) m_DirtyB = !StoreEdit("B");
                return m_DirtyA || m_DirtyB ? "场景已保存，镜头保存失败" : "场景与机位调整已保存";
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[SP01DIR] save failed: {e.GetType().Name} {e.Message}");
                return "保存失败，请重试";
            }
            finally
            {
                if (writing && camera)
                {
                    if (camera.GetComponent<Sp01CameraItem>()) rig.SetActiveCamera(camera);
                    else rig.PlaceAt(active, time);
                }
            }
        }

        bool StoreEdit(string id)
        {
            var take = rig.LoadShot(id)?.actorTake;
            return !string.IsNullOrEmpty(rig.RecordShot(id, take == null ? null : ActorTake.FromDto(take)));
        }
    }
}
