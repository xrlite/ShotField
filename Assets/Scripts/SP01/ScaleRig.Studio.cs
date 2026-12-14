using UnityEngine;
using ByteDance.PICO.SpatialAdapter;

namespace ShotField.SP01
{
    // This preference belongs to the viewer. Never serialize it into the film stage.
    public sealed partial class ScaleRig
    {
        GameObject room;
        bool studio;
        public bool StudioSelected => studio;
        public string ToggleStudio()
        {
            if (IsOneToOne || m_Blend < 1 || Sp01ToolRail.Recording) return "请先返回沙盘";
            if (!studio && !room && !CreateRoom()) return "工作室资源未就绪";
            var vol = Sp01Root.Instance ? Sp01Root.Instance.Volume : FindAnyObjectByType<SpatialCamera>();
            if (!vol || !sharedSpaceConfig || !fullSpaceConfig) return "空间窗口尚未就绪";
            studio = !studio;
            SyncSpatialWindow(false);
            ShowStudio(false);
            return studio ? "白昼工作室" : "透视沙盘";
        }

        bool CreateRoom()
        {
            var model = Resources.Load<GameObject>("Sp01Rooms/Daylight");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!model || !shader) return false;
            room = Instantiate(model);
            room.SetActive(false);
            room.name = "Sp01Daylight";
            room.transform.position = Vector3.down * .925f;
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(true))
            {
                // The studio shares the non-film mask used by the monitor and preview cameras.
                r.gameObject.layer = 5;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (!ColorUtility.TryParseHtmlString("#" + r.name.Substring(4), out var tint)) tint = Color.gray;
                var mat = new Material(shader) { name = r.name };
                mat.SetColor("_BaseColor", tint);
                mat.SetFloat("_Smoothness", .22f);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", tint.linear * .55f);
                r.sharedMaterial = mat;
                Sp01DeviceMaterial.RegisterRuntime(mat);
                Sp01DeviceMesh.Attach(r.gameObject);
            }
            return true;
        }

        void ShowStudio(bool full)
        {
            if (room && room.activeSelf != (studio && !full)) room.SetActive(studio && !full);
        }
    }
}