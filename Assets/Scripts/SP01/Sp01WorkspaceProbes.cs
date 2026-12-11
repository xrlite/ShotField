// 让「灯」和「机位」也能被射线选中：属性区要按选中对象切换，前提是它们有可命中的身体。
// 只补命中体（BoxCollider）与身份（Sp01Piece），不改灯本身、不改相机位姿、不写场景文件。
// 运行时补：PXR 场景里灯是空物体，编辑器点不到；这层只服务于工作台交互。

using UnityEngine;

namespace ShotField.SP01
{
    public static class Sp01WorkspaceProbes
    {
        public static int Ensure()
        {
            int n = 0;
            n += Tag<Light>("LIGHT_", 0.16f);
            n += Tag<Camera>("CAM_SP01", 0.20f, "SP01ShotCam");
            return n;
        }

        static int Tag<T>(string prefix, float size, string nameFilter = null) where T : Component
        {
            var all = Object.FindObjectsByType<T>(FindObjectsInactive.Include);
            int n = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i];
                if (c == null) continue;
                if (nameFilter != null && !c.name.StartsWith(nameFilter)) continue;
                if (c.GetComponent<Sp01Piece>() != null) continue;
                var box = c.GetComponent<BoxCollider>();
                if (box == null) box = c.gameObject.AddComponent<BoxCollider>();
                box.size = Vector3.one * size;
                var p = c.gameObject.AddComponent<Sp01Piece>();
                p.pieceId = prefix + Clean(c.name);
                n++;
            }
            return n;
        }

        static string Clean(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "x";
            return raw.Replace(' ', '_').Replace('/', '_');
        }
    }
}
