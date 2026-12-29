using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace GravityRoguelike.Audio
{
    /// <summary>
    /// Plays all game sounds from a small pool of AudioSources. Created automatically, survives
    /// scene loads. Volumes (Master/SFX/Ambient/UI) are saved in PlayerPrefs.
    ///
    /// Optional AudioMixer: put a mixer at Resources/Audio/GameMixer with groups named
    /// "SFX", "Ambient" and "UI" (children of Master) and expose their volume as
    /// "MasterVolume", "SFXVolume", "AmbientVolume", "UIVolume". Without a mixer the
    /// volumes are applied directly on the AudioSources.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        private const int PoolSize = 16;
        private const string PrefsPrefix = "audio.volume.";
        private const string MixerPath = "Audio/GameMixer";
        private static readonly AudioCategory[] Categories =
            { AudioCategory.Master, AudioCategory.SFX, AudioCategory.Ambient, AudioCategory.UI };

        public static AudioManager Instance { get; private set; }
        /// <summary>Fired after a category volume changed (also used by CaveAmbience).</summary>
        public static event Action<AudioCategory, float> VolumeChanged;

        private readonly float[] volumes = { 1f, 1f, 1f, 1f };
        private readonly bool[] mixerControls = new bool[4];
        private readonly AudioMixerGroup[] groups = new AudioMixerGroup[4];
        private AudioMixer mixer;
        private AudioSource[] pool;
        private int nextSteal;
        private float muteUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; VolumeChanged = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("Audio Manager");
            DontDestroyOnLoad(go);
            go.AddComponent<AudioManager>();
            go.AddComponent<GameAudioHooks>();
            go.AddComponent<CaveAmbience>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            for (int i = 0; i < volumes.Length; i++)
                volumes[i] = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsPrefix + Categories[i], i == 0 ? .8f : 1f));
            mixer = Resources.Load<AudioMixer>(MixerPath);
            if (mixer != null)
            {
                for (int i = 0; i < groups.Length; i++)
                {
                    var found = mixer.FindMatchingGroups(Categories[i].ToString());
                    if (found != null && found.Length > 0) groups[i] = found[0];
                }
            }
            pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var child = new GameObject("Sfx " + i);
                child.transform.SetParent(transform, false);
                var source = child.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f; // 2D game: plain stereo, panned by screen position
                source.ignoreListenerPause = true;
                pool[i] = source;
            }
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start() => ApplyMixer(); // AudioMixer.SetFloat is ignored in Awake.

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        // Events fired while a scene sets itself up (initial gravity etc.) should stay silent.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => muteUntil = Time.unscaledTime + .4f;

        // ---------- Volume settings ----------

        public static float GetVolume(AudioCategory category) =>
            Instance != null ? Instance.volumes[(int)category] : PlayerPrefs.GetFloat(PrefsPrefix + category, 1f);

        public static void SetVolume(AudioCategory category, float value)
        {
            value = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefsPrefix + category, value);
            PlayerPrefs.Save();
            if (Instance != null)
            {
                Instance.volumes[(int)category] = value;
                Instance.ApplyMixer();
            }
            VolumeChanged?.Invoke(category, value);
        }

        private void ApplyMixer()
        {
            if (mixer == null) return;
            for (int i = 0; i < Categories.Length; i++)
            {
                float v = volumes[i];
                float db = v <= .0001f ? -80f : Mathf.Log10(v) * 20f;
                mixerControls[i] = mixer.SetFloat(Categories[i] + "Volume", db);
            }
        }

        /// <summary>Volume factor applied on the AudioSource for everything the mixer does not handle.</summary>
        public float SourceFactor(AudioCategory category)
        {
            float master = mixerControls[0] ? 1f : volumes[0];
            int i = (int)category;
            float own = i == 0 || mixerControls[i] ? 1f : volumes[i];
            return master * own;
        }

        public AudioMixerGroup Group(AudioCategory category) => groups[(int)category];

        // ---------- Playback ----------

        /// <summary>Plays a sound with random variant and pitch. Position (optional) pans it left/right.</summary>
        public static void Play(SoundId id, Vector3? worldPosition = null, float volumeScale = 1f, float pitchScale = 1f)
        {
            if (Instance != null) Instance.PlayInternal(id, worldPosition, volumeScale, pitchScale, null);
        }

        /// <summary>Like Play, with an explicit stereo pan (-1 left .. 1 right). Used by the ambience.</summary>
        public static void PlayPanned(SoundId id, float pan, float volumeScale = 1f, float pitchScale = 1f)
        {
            if (Instance != null) Instance.PlayInternal(id, null, volumeScale, pitchScale, pan);
        }

        private void PlayInternal(SoundId id, Vector3? position, float volumeScale, float pitchScale, float? pan)
        {
            var definition = SoundLibrary.Get(id);
            if (definition == null) return;
            if (definition.category != AudioCategory.UI && Time.unscaledTime < muteUntil) return;
            float now = Time.unscaledTime;
            if (now - definition.lastPlayedAt < definition.minInterval) return;
            var clip = definition.PickClip();
            if (clip == null) return;
            definition.lastPlayedAt = now;

            var source = FreeSource();
            source.clip = clip;
            source.outputAudioMixerGroup = Group(definition.category);
            source.volume = definition.volume * volumeScale * SourceFactor(definition.category);
            source.pitch = definition.PickPitch() * pitchScale;
            source.panStereo = pan ?? PanFor(position);
            source.loop = false;
            source.Play();
        }

        private AudioSource FreeSource()
        {
            foreach (var source in pool)
                if (!source.isPlaying) return source;
            // All busy: reuse in round-robin order (oldest sounds are usually the quietest by now).
            var stolen = pool[nextSteal];
            nextSteal = (nextSteal + 1) % pool.Length;
            stolen.Stop();
            return stolen;
        }

        private static float PanFor(Vector3? position)
        {
            if (!position.HasValue) return 0f;
            var camera = Camera.main;
            if (camera == null) return 0f;
            float x = camera.WorldToViewportPoint(position.Value).x;
            return Mathf.Clamp((x - .5f) * 1.2f, -.7f, .7f);
        }
    }
}
