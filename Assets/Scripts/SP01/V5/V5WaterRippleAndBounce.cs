// 海岸果冻岛 · 可触碰微缩玩具反馈（Round 3）：
//  · 点触水面 → 2D 扩散水纹环（标准 URP/Unlit 材质缩放 + 淡出，无自定义 Shader）+ 清脆水滴声；
//  · 轻触/摆放建筑、小树 → 果冻 Q 弹缩放曲线（Squash & Stretch）+ 轻快木质反馈音。
// 边界：只做玩具级视觉/音频反馈，不改业务状态；波纹对象用完即销毁，避免材质/网格泄漏。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01.V5
{
    /// <summary>挂在海面碰撞体上的标记：射线/手指点中它时生成水纹，而不是选中成物件。</summary>
    public sealed class V5WaterSurface : MonoBehaviour
    {
        public static int TapCount { get; private set; }
        public static Vector3 LastTapPoint { get; private set; }
        public static void Reset() { TapCount = 0; LastTapPoint = Vector3.zero; }

        public void Tap(Vector3 world)
        {
            TapCount++;
            LastTapPoint = world;
            V5WaterRippleAndBounce.SpawnRipple(world);
            V5WaterRippleAndBounce.PlayWater();
            var island = V5CoastalIslandCase.Instance;
            if (island != null) island.OnWaterTapped(world);
            V5AtollJellyCase.Instance?.OnWaterTapped(world);
        }

        public static bool HandleTap(Collider c, Vector3 world)
        {
            if (c == null) return false;
            var water = c.GetComponentInParent<V5WaterSurface>();
            if (water == null) return false;
            water.Tap(world);
            return true;
        }
    }

    public sealed class V5WaterRippleAndBounce : MonoBehaviour
    {
        sealed class Ripple
        {
            public GameObject go;
            public Material mat;
            public float age, life = 1.45f, start = 0.016f, end = 0.24f;
            public float frameAlpha = 0.95f;
        }
        sealed class BounceState
        {
            public Transform t;
            public Vector3 baseScale;
            public float age, life = 0.34f;
        }

        static V5WaterRippleAndBounce s_Instance;
        readonly List<Ripple> m_Ripples = new List<Ripple>();
        readonly Dictionary<Transform, BounceState> m_Bounces = new Dictionary<Transform, BounceState>();
        AudioSource m_Audio;
        static AudioClip s_WaterClip, s_WoodClip;
        static Texture2D[] s_RingFrames;
        static Material s_RippleBase;
        public static int ActiveRipples => s_Instance != null ? s_Instance.m_Ripples.Count : 0;
        public static int RippleSerial { get; private set; }
        public static int BounceSerial { get; private set; }
        public static string LastSfx { get; private set; } = "";

        public static V5WaterRippleAndBounce Ensure()
        {
            if (s_Instance != null) return s_Instance;
            var found = FindAnyObjectByType<V5WaterRippleAndBounce>();
            if (found == null) found = new GameObject("[V5WaterFX]").AddComponent<V5WaterRippleAndBounce>();
            s_Instance = found;
            return found;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Instance = null;
            RippleSerial = 0;
            BounceSerial = 0;
            LastSfx = "";
            s_WaterClip = null;
            s_WoodClip = null;
            if (s_RingFrames != null) { for (int i = 0; i < s_RingFrames.Length; i++) if (s_RingFrames[i] != null) Destroy(s_RingFrames[i]); }
            s_RingFrames = null;
            if (s_RippleBase != null) Destroy(s_RippleBase);
            s_RippleBase = null;
            V5WaterSurface.Reset();
        }

        public static void SpawnRipple(Vector3 world)
        {
            var inst = Ensure();
            if (inst == null) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Ripple_" + (++RippleSerial);
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.position = world + Vector3.up * 0.004f;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(0.016f, 0.016f, 1f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            // 每道波纹一份材质实例 + 8 帧由亮到透的环形贴图（标准 Unlit/Transparent，缩放 + 贴图透明度淡出）。
            var mat = new Material(RippleMaterial()) { name = "M_CoastalRipple_" + RippleSerial };
            mat.mainTexture = RingFrame(0);
            mr.sharedMaterial = mat;
            inst.m_Ripples.Add(new Ripple { go = go, mat = mat, frameAlpha = 0.95f });
        }

        public static void Bounce(Transform t)
        {
            if (t == null) return;
            var inst = Ensure();
            if (inst == null) return;
            BounceSerial++;
            if (!inst.m_Bounces.TryGetValue(t, out var b) || b == null)
                inst.m_Bounces[t] = new BounceState { t = t, baseScale = t.localScale, age = 0f };
            else
            {
                b.age = 0f;
                b.life = 0.34f;
            }
        }

        public static void PlayWater()
        {
            LastSfx = "water";
            var inst = Ensure();
            inst.Play(WaterClip(), 0.55f);
        }

        public static void PlayWood()
        {
            LastSfx = "wood";
            var inst = Ensure();
            inst.Play(WoodClip(), 0.5f);
        }

        public static bool TryGetRipple(int index, out Vector3 pos, out float scale, out float alpha)
        {
            pos = Vector3.zero; scale = 0f; alpha = 0f;
            if (s_Instance == null || index < 0 || index >= s_Instance.m_Ripples.Count) return false;
            var r = s_Instance.m_Ripples[index];
            if (r.go == null) return false;
            pos = r.go.transform.position;
            scale = r.go.transform.localScale.x;
            alpha = r.frameAlpha;
            return true;
        }

        public static Vector3 LastRipplePosition
        {
            get
            {
                if (s_Instance == null || s_Instance.m_Ripples.Count == 0) return Vector3.zero;
                var r = s_Instance.m_Ripples[s_Instance.m_Ripples.Count - 1];
                return r.go != null ? r.go.transform.position : Vector3.zero;
            }
        }

        public static void ClearAll()
        {
            if (s_Instance == null) return;
            for (int i = 0; i < s_Instance.m_Ripples.Count; i++) s_Instance.DestroyRipple(s_Instance.m_Ripples[i]);
            s_Instance.m_Ripples.Clear();
            foreach (var kv in s_Instance.m_Bounces) if (kv.Value?.t != null) kv.Value.t.localScale = kv.Value.baseScale;
            s_Instance.m_Bounces.Clear();
        }

        void Play(AudioClip clip, float volume)
        {
            if (clip == null) return;
            if (m_Audio == null)
            {
                m_Audio = gameObject.AddComponent<AudioSource>();
                m_Audio.playOnAwake = false;
                m_Audio.spatialBlend = 0f;
                m_Audio.loop = false;
            }
            m_Audio.PlayOneShot(clip, volume);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = m_Ripples.Count - 1; i >= 0; i--)
            {
                var r = m_Ripples[i];
                if (r.go == null) { m_Ripples.RemoveAt(i); continue; }
                r.age += dt;
                float u = Mathf.Clamp01(r.age / r.life);
                float s = Mathf.Lerp(r.start, r.end, Mathf.Sqrt(u));
                r.go.transform.localScale = new Vector3(s, s, 1f);
                int fi = Mathf.Min(7, Mathf.FloorToInt(u * 8f));
                r.frameAlpha = 0.95f * (7 - fi) / 7f;
                if (r.mat != null) r.mat.mainTexture = RingFrame(fi);
                if (r.age >= r.life)
                {
                    DestroyRipple(r);
                    m_Ripples.RemoveAt(i);
                }
            }
            if (m_Bounces.Count > 0)
            {
                List<Transform> done = null;
                foreach (var kv in m_Bounces)
                {
                    var b = kv.Value;
                    if (b.t == null) { (done ??= new List<Transform>()).Add(kv.Key); continue; }
                    b.age += dt;
                    float u = Mathf.Clamp01(b.age / b.life);
                    float damp = 1f - u;
                    float wave = Mathf.Sin(u * Mathf.PI * 3f) * damp;
                    float sy = 1f - 0.20f * wave;
                    float sxz = 1f + 0.12f * wave;
                    b.t.localScale = new Vector3(b.baseScale.x * sxz, b.baseScale.y * sy, b.baseScale.z * sxz);
                    if (u >= 1f)
                    {
                        b.t.localScale = b.baseScale;
                        (done ??= new List<Transform>()).Add(kv.Key);
                    }
                }
                if (done != null) for (int i = 0; i < done.Count; i++) m_Bounces.Remove(done[i]);
            }
        }

        void DestroyRipple(Ripple r)
        {
            if (r == null) return;
            if (r.go != null) Destroy(r.go);
            if (r.mat != null) Destroy(r.mat);
        }

        void OnDestroy()
        {
            ClearAll();
            if (s_Instance == this) s_Instance = null;
        }

        static Material RippleMaterial()
        {
            if (s_RippleBase != null) return s_RippleBase;
            // 内置 Unlit/Transparent：只吃贴图 RGBA（不依赖顶点色/自定义 shader），双面、SrcAlpha 混合，编辑器与设备都可直接显示。
            var shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            var m = new Material(shader) { name = "M_CoastalRipple" };
            m.mainTexture = RingFrame(0);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", RingFrame(0));
            m.renderQueue = 3000;
            s_RippleBase = m;
            return m;
        }

        static Texture2D RingFrame(int frame)
        {
            if (s_RingFrames == null)
            {
                s_RingFrames = new Texture2D[8];
                const int n = 64;
                for (int f = 0; f < 8; f++)
                {
                    float fade = (7 - f) / 7f;
                    var px = new Color32[n * n];
                    for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.80f) / 0.21f);
                        float inner = Mathf.Clamp01(1f - Mathf.Abs(r - 0.48f) / 0.10f) * 0.75f;
                        float a = Mathf.Clamp01(ring + inner) * fade;
                        // 纯白高亮环，盖在青绿海面上清晰可辨。
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                    }
                    s_RingFrames[f] = new Texture2D(n, n, TextureFormat.RGBA32, false)
                    {
                        name = "CoastalRippleRing" + f, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                    };
                    s_RingFrames[f].SetPixels32(px);
                    s_RingFrames[f].Apply(false, false);
                }
            }
            return s_RingFrames[Mathf.Clamp(frame, 0, 7)];
        }

        static AudioClip WaterClip()
        {
            if (s_WaterClip != null) return s_WaterClip;
            const int hz = 22050;
            int n = (int)(hz * 0.16f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)hz;
                float env = Mathf.Exp(-t * 24f);
                float f = Mathf.Lerp(1750f, 780f, t / 0.16f);
                data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.35f;
            }
            s_WaterClip = AudioClip.Create("CoastalDrop", n, 1, hz, false);
            s_WaterClip.SetData(data, 0);
            return s_WaterClip;
        }

        static AudioClip WoodClip()
        {
            if (s_WoodClip != null) return s_WoodClip;
            const int hz = 22050;
            int n = (int)(hz * 0.11f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)hz;
                float env = Mathf.Exp(-t * 38f);
                float s = Mathf.Sin(2f * Mathf.PI * 260f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.25f;
                data[i] = s * env * 0.4f;
            }
            s_WoodClip = AudioClip.Create("CoastalWoodTap", n, 1, hz, false);
            s_WoodClip.SetData(data, 0);
            return s_WoodClip;
        }
    }
}
