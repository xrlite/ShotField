using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using static ShotField.Core.StudioSoundCatalog;

namespace ShotField.SP01
{
    // Creative workspace only. Never add these sources to the film's timeline.
    [DisallowMultipleComponent]
    public sealed class Sp01Sound : MonoBehaviour
    {
        static readonly string[] Titles = { "天光入室", "搭景手记", "末班车窗" };
        static readonly float[] Gains = { 0f, .14f, .28f, .46f };
        static readonly string[] Levels = { "关", "轻", "中", "强" };
        AudioSource bed, rain, cue;
        Transform listener, canopy;
        AudioListener ownedListener;
        int song, volume, ambience, effects;
        bool recording, replay, inside;
        float nextSearch;
        readonly AudioClip[] clips = new AudioClip[7];
        public string Status => $"配乐《{Titles[song]}》 · {Levels[volume]}   环境 · {Levels[ambience]}   提示 · {Levels[effects]}";
        public int SongIndex => song;
        public int MusicLevel => volume;
        public int AmbienceLevel => ambience;
        public int CueLevel => effects;
        public static string SongName(int i) => Titles[Mathf.Clamp(i, 0, Titles.Length - 1)];
        public static string LevelName(int i) => Levels[Mathf.Clamp(i, 0, Levels.Length - 1)];

        AudioSource Voice(string label, bool loop)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.dopplerLevel = 0;
            source.spatialBlend = 0; // PICO Spatial 6.3 lacks a spatializer. Pan manually below.
            source.volume = 0;
            return source;
        }

        static int Setting(string key, int max, int fallback)
            => Mathf.Clamp(PlayerPrefs.GetInt("SP01.Sound." + key, fallback), 0, max);

        void Awake()
        {
            song = Setting("song", 2, 0);
            volume = Setting("volume", 3, 2);
            ambience = Setting("ambience", 3, 2);
            effects = Setting("effects", 3, 1);
        }

        IEnumerator Start()
        {
            var ear = FindAnyObjectByType<AudioListener>();
            if (!ear && Camera.main) ear = ownedListener = Camera.main.gameObject.AddComponent<AudioListener>();
            listener = ear ? ear.transform : null;
            bed = Voice("StudioMusic", true);
            rain = Voice("CanopyRain", true);
            cue = Voice("StudioCues", false);
            foreach (int i in new[] { song, 4, 5, 6, 3, (song + 1) % 3, (song + 2) % 3 })
            {
#if UNITY_EDITOR
                string uri = new System.Uri(System.IO.Path.Combine(SourceFolder, Files[i] + ".ogg")).AbsoluteUri;
#else
                string uri = Application.streamingAssetsPath + "/StudioSound/" + Files[i] + ".ogg";
                if (!uri.Contains("://")) uri = new System.Uri(uri).AbsoluteUri;
#endif
                using var request = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.OGGVORBIS);
                ((DownloadHandlerAudioClip)request.downloadHandler).compressed = i < 3;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("[SP01SOUND] unavailable " + Files[i] + " " + request.result);
                    continue;
                }
                clips[i] = DownloadHandlerAudioClip.GetContent(request);
                if (!clips[i]) continue;
                clips[i].name = Files[i];
                if (i == 3) rain.clip = clips[i];
                if (i == 4 && !Sp01Projects.Home) Chime(4);
                Debug.Log($"[SP01SOUND] {Files[i]} loaded {clips[i].length:F1}s {clips[i].channels}ch");
            }
        }

        void ApplySetting(string key, int value)
        {
            PlayerPrefs.SetInt("SP01.Sound." + key, value);
            PlayerPrefs.Save();
            Chime(5);
            Debug.Log("[SP01SOUND] " + Status);
        }

        public void SetSong(int i) { song = Mathf.Clamp(i, 0, 2); ApplySetting("song", song); }
        public void SetVolume(int i) { volume = Mathf.Clamp(i, 0, 3); ApplySetting("volume", volume); }
        public void SetAmbience(int i) { ambience = Mathf.Clamp(i, 0, 3); ApplySetting("ambience", ambience); }
        public void SetCue(int i) { effects = Mathf.Clamp(i, 0, 3); ApplySetting("effects", effects); }

        /// <summary>设置中心点击反馈：复用现有短促提示音，拍摄/回看时自动静音。</summary>
        public void Click() { Chime(5); }

        public string Change(string action)
        {
            string key;
            int value;
            switch (action)
            {
                case "soundtrack": key = "song"; value = song = (song + 1) % 3; break;
                case "soundvolume": key = "volume"; value = volume = (volume + 1) % 4; break;
                case "soundrain": key = "ambience"; value = ambience = (ambience + 1) % 4; break;
                case "soundcue": key = "effects"; value = effects = (effects + 1) % 4; break;
                default: return Status;
            }
            PlayerPrefs.SetInt("SP01.Sound." + key, value);
            PlayerPrefs.Save();
            Chime(5);
            Debug.Log("[SP01SOUND] " + Status);
            return Status;
        }

        void Chime(int i)
        {
            if (!cue || Sp01ToolRail.Recording || Sp01Session.Replaying || Sp01ExportBridge.FilmBusy) return;
            cue.Stop();
            cue.volume = Gains[effects];
            if (effects > 0 && clips[i]) cue.PlayOneShot(clips[i]);
        }

        void Update()
        {
            if (!bed || !listener) return;
            bool silent = Sp01ToolRail.Recording || Sp01Session.Replaying || Sp01ExportBridge.FilmBusy
                || Sp01CaptureIsolation.Suppressed;
            bool full = Sp01Root.Instance && Sp01Root.Instance.IsOneToOne;
            if (silent) cue.Stop();
            else if (recording || replay) Chime(6);
            else if (full != inside) Chime(5);
            recording = Sp01ToolRail.Recording;
            replay = Sp01Session.Replaying;
            inside = full;
            if (bed.clip != clips[song] && bed.volume < .001f)
            {
                bed.Stop();
                bed.clip = clips[song];
                if (bed.clip) Debug.Log("[SP01SOUND] selected " + bed.clip.name);
            }
            Fade(bed, silent || !bed.clip || bed.clip != clips[song] ? 0f :
                Gains[volume] * (full ? .22f : Sp01Projects.Home ? 1f : .58f), silent);
            if (!canopy && !Sp01Projects.Home && Time.unscaledTime > nextSearch)
            {
                nextSearch = Time.unscaledTime + 1f;
                canopy = Sp01EntityRegistry.Stage?.Find("ProjectPreview/IdeaSet/Canopy");
            }
            if (!canopy || !canopy.gameObject.activeInHierarchy || silent)
            {
                Fade(rain, 0, silent);
                return;
            }
            var delta = canopy.position - listener.position;
            var pan = Vector3.Dot(listener.right, delta.normalized) * .85f;
            rain.panStereo = Mathf.MoveTowards(rain.panStereo, pan, Time.unscaledDeltaTime * 4f);
            float falloff = 1f / (1f + .09f * delta.sqrMagnitude);
            Fade(rain, Gains[ambience] * (full ? 1.2f : .75f) * falloff, false);
        }

        static void Fade(AudioSource source, float target, bool silent)
        {
            if (!source.clip) return;
            if (target > 0 && !source.isPlaying)
            {
                source.UnPause();
                if (!source.isPlaying) source.Play();
            }
            source.volume = silent ? 0f : Mathf.MoveTowards(source.volume, target, .48f * Time.unscaledDeltaTime);
            if (target == 0 && source.volume == 0 && source.isPlaying) source.Pause();
        }

        void OnDestroy()
        {
            if (ownedListener) Destroy(ownedListener);
            foreach (var clip in clips) if (clip) Destroy(clip);
        }
    }
}
