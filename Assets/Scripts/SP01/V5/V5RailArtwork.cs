using UnityEngine;

namespace ShotField.SP01.V5
{
    // Paths use the same 96-unit grid as the design sheet. Rasterize once per badge, never per frame.
    public sealed class V5RailArtwork : MonoBehaviour
    {
        Texture2D image;
        Material editorMaterial;

        public static void Place(Transform parent, string key, Vector2 offset, Vector2 size)
        {
            bool panel = key == "panel";
            var mount = new GameObject("Artwork_" + key).transform;
            mount.SetParent(parent, false);
            mount.gameObject.layer = 5;
            mount.localPosition = new Vector3(offset.x, offset.y, panel ? .0015f : -.012f);
            var art = mount.gameObject.AddComponent<V5RailArtwork>();
            art.image = panel ? Panel(size) : Glyph(key);
            if (Application.isMobilePlatform)
            {
                // Existing safe dynamic texture bridge. Keep the registered block behind it on failure.
                mount.localScale = new Vector3(size.x, size.y, .0001f);
                var still = Sp01DeviceStill.EnsureWorld(mount, size, art.image);
                if (still && !still.HasImage) still.gameObject.SetActive(false);
                return;
            }
            var quad = Sp01RailGfx.Quad("Ink", mount, size, art.image, -.002f);
            quad.gameObject.layer = 5;
            art.editorMaterial = quad.GetComponent<MeshRenderer>().sharedMaterial;
            if (!panel)
            {
                // The editor quad uses standard URP alpha blending. Device ink has its own opaque backing.
                var mat = art.editorMaterial;
                mat.SetFloat("_Surface", 1);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
        }

        void OnDestroy()
        {
            if (image) Destroy(image);
            if (editorMaterial) Destroy(editorMaterial);
        }

        static Texture2D Panel(Vector2 size)
        {
            int w = 768, h = Mathf.Clamp(Mathf.RoundToInt(w * size.y / size.x), 64, 640);
            var pixels = new Color32[w*h];
            for (int y = 0; y < h; y++)
            {
                Color c = Color.Lerp(new Color32(20,20,23,255), new Color32(34,34,39,255), (float)y/h);
                for (int x = 0; x < w; x++)
                {
                    float d = Mathf.Min(x,w-1-x);
                    float edge = Mathf.Min(y, h-1-y);
                    var p = new Vector2(Mathf.Max(0, 23-d), Mathf.Max(0, 23-edge));
                    pixels[y*w+x] = p.sqrMagnitude > 23*23 ? new Color32(12,12,14,255) :
                        p.sqrMagnitude > 21*21 ? new Color32(110,110,118,255) : (Color32)c;
                }
            }
            return Bake(pixels,w,h);
        }

        static Texture2D Bake(Color32[] colors, int w, int h)
        {
            var t = new Texture2D(w,h,TextureFormat.RGBA32,true) {
                name = "ShotField_Ink", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            t.SetPixels32(colors);
            t.Apply(true, false);
            return t;
        }

        static Texture2D Glyph(string key)
        {
            const int n = 144;
            const float scale = n / 96f;
            var pixels = new Color32[n*n];
            var ink = new Color32(245,245,247,255);
            bool mobile = Application.isMobilePlatform;
            for (int y = 0; y < n; y++)
            {
                var bg = Color.Lerp(new Color32(32,32,36,255), new Color32(48,48,54,255), (float)y/n);
                for (int x = 0; x < n; x++) pixels[y*n+x] = mobile ? bg : new Color32(245,245,247,0);
            }

            void Line(Vector2 a, Vector2 b, float r = 2f)
            {
                var delta = b-a;
                float length = Mathf.Max(.0001f, delta.sqrMagnitude);
                int x0 = Mathf.Max(0,Mathf.FloorToInt((Mathf.Min(a.x,b.x)-r-1)*scale));
                int y0 = Mathf.Max(0,Mathf.FloorToInt((Mathf.Min(a.y,b.y)-r-1)*scale));
                int x1 = Mathf.Min(n,Mathf.CeilToInt((Mathf.Max(a.x,b.x)+r+1)*scale));
                int y1 = Mathf.Min(n,Mathf.CeilToInt((Mathf.Max(a.y,b.y)+r+1)*scale));
                for (int y=y0; y<y1; y++)
                for (int x=x0; x<x1; x++)
                {
                    var v = new Vector2(x+.5f,y+.5f)/scale-a;
                    float d = (v-delta*Mathf.Clamp01(Vector2.Dot(v,delta)/length)).magnitude;
                    int i = (n-1-y)*n+x;
                    pixels[i] = Color.Lerp(pixels[i],ink,(r-d)*scale+.5f);
                }
            }
            void Stroke(params float[] p)
            {
                for (int j=2; j<p.Length; j+=2)
                    Line(new Vector2(p[j-2],p[j-1]),new Vector2(p[j],p[j+1]));
            }
            void Arc(float x, float y, float r, float start=0, float end=360)
            {
                Vector2 Point(float t) => new Vector2(x+r*Mathf.Cos(t*Mathf.Deg2Rad),y+r*Mathf.Sin(t*Mathf.Deg2Rad));
                for (float t=start; t<end; t+=9) Line(Point(t),Point(Mathf.Min(t+9,end)));
            }
            switch (key)
            {
                case "record":
                    Arc(48,48,32);
                    ink = new Color32(255,59,48,255);
                    Line(new Vector2(48,48),new Vector2(48,48),24);
                    break;
                case "lock":
                    Arc(48,31,18,180,360);
                    Stroke(30,31,30,40,66,40,66,31);
                    Stroke(24,40,72,40,78,46,78,76,72,82,24,82,18,76,18,46,24,40);
                    Arc(48,59,4); Stroke(48,63,48,69); break;
                case "camera":
                    Stroke(12,29,18,23,59,23,65,29,65,67,59,73,18,73,12,67,12,29);
                    Stroke(65,37,84,28,84,68,65,59); Stroke(25,41,53,41,46,34); Stroke(53,55,25,55,32,62); break;
                case "actor": Arc(48,29,16); Arc(48,80,30,180,360); Stroke(18,80,78,80); break;
                case "back":
                    Stroke(10,28,48,10,86,28,48,46,10,28); Stroke(10,46,48,64,86,46);
                    Stroke(10,63,43,80); Stroke(65,60,55,70,65,80); Stroke(55,70,78,70,86,82); break;
                case "undo": Stroke(33,20,13,40,33,60); Stroke(13,40,61,40); Arc(61,58,18,-90,90); Stroke(61,76,40,76); break;
                case "play": Stroke(30,18,81,48,30,78,30,18); break;
                case "cut": Arc(23,69,12); Arc(73,69,12); Stroke(32,60,77,16); Stroke(64,60,19,16); break;
                case "enter":
                    Stroke(55,13,80,13,80,83,55,83); Arc(35,21,6);
                    Stroke(13,50,18,37,35,35,52,48,61,48); Stroke(35,35,30,56,18,80); Stroke(30,56,44,63,48,81); break;
                default: Stroke(25,12,25,71,84,71); Stroke(12,25,71,25,71,84); break;
            }
            return Bake(pixels,n,n);
        }
    }
}
