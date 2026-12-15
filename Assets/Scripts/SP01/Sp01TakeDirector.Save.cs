using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01TakeDirector
    {
        public sealed class SaveReport
        {
            public bool ok;
            public bool partialSave;
            public string snapshotId = "";
            public readonly System.Collections.Generic.List<string> savedCameras = new System.Collections.Generic.List<string>();
            public readonly System.Collections.Generic.List<string> failedCameras = new System.Collections.Generic.List<string>();
            public string message = "";
        }

        // Saving a set must not invent a B take or leave the director on another camera.
        public string SaveBoth() => SaveVerified().message;

        public SaveReport SaveVerified()
        {
            var r = new SaveReport();
            bool hasProject = !Sp01Projects.Home || !string.IsNullOrEmpty(SceneEditStateStore.ProjectFolderOverride);
            if (!rig || !hasProject) { r.message = "请先打开作品"; return r; }
            if (Sp01ToolRail.Recording || IsReplaying || Sp01ExportBridge.FilmBusy) { r.message = "请先结束拍摄或回看"; return r; }
            string active = rig.ActiveCamera;
            var camera = rig.filmCamera;
            var time = rig.Playhead;
            bool writing = false;
            try
            {
                string docPath = Sp01ProjectDocument.SaveFromScene();
                if (string.IsNullOrEmpty(docPath)) { r.message = "场景保存失败"; return r; }
                r.snapshotId = "doc_r" + UnifiedProjectState.Current.SceneRevision + "_" + System.DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                if (!m_DirtyA && !m_DirtyB) { r.ok = true; r.message = "场景已保存，镜头未改动"; return r; }
                writing = true;
                if (m_DirtyA)
                {
                    if (StoreEdit("A")) { m_DirtyA = false; r.savedCameras.Add("A"); }
                    else r.failedCameras.Add("A");
                }
                if (m_DirtyB)
                {
                    if (StoreEdit("B")) { m_DirtyB = false; r.savedCameras.Add("B"); }
                    else r.failedCameras.Add("B");
                }
                r.partialSave = r.failedCameras.Count > 0;
                r.ok = !r.partialSave;
                r.message = r.partialSave ? "场景已保存，镜头保存失败" : "场景与机位调整已保存";
                return r;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[SP01DIR] save failed: {e.GetType().Name} {e.Message}");
                r.message = "保存失败，请重试";
                return r;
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
