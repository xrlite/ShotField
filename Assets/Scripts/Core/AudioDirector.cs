using UnityEngine;
using UnityEngine.Audio;

namespace ShotField.Core
{
    public enum SfxId { TabChanged, CardOpened, PlayPause, Stop, Shutter, ExportComplete, Error, Gateway }

    /// <summary>Routes calibrated audio assets through mixer groups and plays cues at their world event positions.</summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        private const string ResourceFolder = "ShotFieldAudio/";
        private const int VoiceCount = 6;
        private static AudioDirector _instance;
        private readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        private AudioClip[] _clips;
        private AudioSource _bgm;
        private AudioMixerGroup _sfxGroup;
        // 防连发叠音：同一 cue 0.12s 内只触发一次（界面短促反馈克制）。
        private static readonly System.Collections.Generic.Dictionary<int, float> _lastCue = new System.Collections.Generic.Dictionary<int, float>();
        private const float CueCooldown = 0.12f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetInstance() { _instance = null; _lastCue.Clear(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            if (_instance == null) new GameObject("AudioDirector").AddComponent<AudioDirector>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this) { enabled = false; return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            var bgmGroup = FindMaster("ShotFieldBgm");
            _sfxGroup = FindMaster("ShotFieldSfx");
            _bgm = gameObject.AddComponent<AudioSource>();
            _bgm.playOnAwake = false;
            _bgm.loop = true;
            _bgm.spatialBlend = 0f;
            _bgm.outputAudioMixerGroup = bgmGroup;

            var ids = (SfxId[])System.Enum.GetValues(typeof(SfxId));
            _clips = new AudioClip[ids.Length];
            foreach (var id in ids) _clips[(int)id] = Resources.Load<AudioClip>(ResourceFolder + id);
            SetBgm(Resources.Load<AudioClip>(ResourceFolder + "Bgm"));
        }

        public static void SetBgm(AudioClip clip)
        {
            if (clip == null || _instance == null || _instance._bgm.outputAudioMixerGroup == null) return;
            if (_instance._bgm.clip == clip && _instance._bgm.isPlaying) return;
            _instance._bgm.clip = clip;
            _instance._bgm.Play();
            Debug.Log($"[ShotField Audio] bgm={clip.name} loop=on");
        }

        /// <summary>环境音尺度区分：1:20 沙盘微缩（音量低、2D 干声）vs 1:1 片场空间（音量满、带空间感）。</summary>
        public static void SetEnvironmentScale(bool immersive)
        {
            if (_instance == null || _instance._bgm == null) return;
            _instance._bgm.volume = immersive ? 0.85f : 0.5f;
            _instance._bgm.spatialBlend = immersive ? 0.25f : 0f;
            Debug.Log($"[ShotField Audio] env scale={(immersive ? "1:1片场" : "1:20沙盘")} vol={_instance._bgm.volume:F2} spatial={_instance._bgm.spatialBlend:F2}");
        }

        public static void PlaySfx(SfxId id, Vector3 position)
        {
            if (_instance == null || _instance._sfxGroup == null || _instance._clips == null) return;
            int index = (int)id;
            if (index < 0 || index >= _instance._clips.Length) return;
            AudioClip clip = _instance._clips[index];
            if (clip == null) return;
            float now = Time.unscaledTime;
            if (_lastCue.TryGetValue(index, out float last) && now - last < CueCooldown) return; // 去重，不连发
            _lastCue[index] = now;
            Debug.Log($"[ShotField Audio] cue={id} pos={position.ToString("F2")} clip={clip.name}");
            _instance.PlayAt(clip, position);
        }

        private void PlayAt(AudioClip clip, Vector3 position)
        {
            for (int i = 0; i < _voices.Length; i++)
            {
                var voice = _voices[i];
                if (voice == null)
                {
                    var emitter = new GameObject("SfxVoice");
                    emitter.transform.SetParent(transform, false);
                    voice = _voices[i] = emitter.AddComponent<AudioSource>();
                    voice.playOnAwake = false;
                    voice.spatialBlend = 1f;
                    voice.outputAudioMixerGroup = _sfxGroup;
                }
                if (voice.isPlaying) continue;
                voice.transform.position = position;
                voice.PlayOneShot(clip);
                return;
            }
        }

        private static AudioMixerGroup FindMaster(string resource)
        {
            var mixer = Resources.Load<AudioMixer>(resource);
            if (mixer == null) return null;
            foreach (var group in mixer.FindMatchingGroups("Master"))
                if (group.name == "Master") return group;
            return null;
        }
    }
}
