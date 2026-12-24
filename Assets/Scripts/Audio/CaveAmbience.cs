using UnityEngine;

namespace GravityRoguelike.Audio
{
    /// <summary>
    /// Looping cave drone plus random one-shot layers (drips, wind gusts, distant rumble)
    /// with random pan, pitch and loudness. Layers wait while the game is paused; the drone
    /// gets quieter in menus.
    /// </summary>
    public class CaveAmbience : MonoBehaviour
    {
        [System.Serializable]
        public class Layer
        {
            public SoundId sound;
            public Vector2 intervalSeconds;
            public Vector2 volume = new Vector2(.5f, 1f);
            [Range(0, 1)] public float maxPan = .8f;
            [HideInInspector] public float timer;

            public Layer() { }

            public Layer(SoundId sound, float minInterval, float maxInterval, float minVolume, float maxVolume, float maxPan)
            {
                this.sound = sound;
                intervalSeconds = new Vector2(minInterval, maxInterval);
                volume = new Vector2(minVolume, maxVolume);
                this.maxPan = maxPan;
            }

            public void Reset() => timer = Random.Range(intervalSeconds.x, intervalSeconds.y);
        }

        [SerializeField, Range(0, 1)] private float pausedDroneFactor = .45f;
        [SerializeField] private Layer[] layers =
        {
            new Layer(SoundId.Drip, 3f, 8f, .35f, 1f, .85f),
            new Layer(SoundId.Wind, 10f, 20f, .5f, 1f, .6f),
            new Layer(SoundId.Rumble, 30f, 60f, .6f, 1f, .3f),
        };

        private AudioSource drone;
        private float droneFactor = 1f;

        private void Start()
        {
            var definition = SoundLibrary.Get(SoundId.CaveLoop);
            var child = new GameObject("Cave Drone");
            child.transform.SetParent(transform, false);
            drone = child.AddComponent<AudioSource>();
            drone.loop = true;
            drone.playOnAwake = false;
            drone.spatialBlend = 0f;
            drone.clip = definition != null ? definition.PickClip() : null;
            drone.outputAudioMixerGroup = AudioManager.Instance != null ? AudioManager.Instance.Group(AudioCategory.Ambient) : null;
            UpdateDroneVolume();
            if (drone.clip != null)
            {
                drone.time = Random.Range(0f, drone.clip.length * .9f); // do not always start at the same spot
                drone.Play();
            }
            foreach (var layer in layers) layer.Reset();
        }

        private void Update()
        {
            bool paused = Time.timeScale <= 0f;
            droneFactor = Mathf.MoveTowards(droneFactor, paused ? pausedDroneFactor : 1f, Time.unscaledDeltaTime * 1.5f);
            UpdateDroneVolume();
            if (paused) return;
            foreach (var layer in layers)
            {
                layer.timer -= Time.deltaTime;
                if (layer.timer > 0f) continue;
                layer.Reset();
                AudioManager.PlayPanned(layer.sound, Random.Range(-layer.maxPan, layer.maxPan),
                    Random.Range(layer.volume.x, layer.volume.y));
            }
        }

        private void UpdateDroneVolume()
        {
            if (drone == null) return;
            var definition = SoundLibrary.Get(SoundId.CaveLoop);
            float baseVolume = definition != null ? definition.volume : .5f;
            float factor = AudioManager.Instance != null ? AudioManager.Instance.SourceFactor(AudioCategory.Ambient) : 1f;
            drone.volume = baseVolume * factor * droneFactor;
        }
    }
}
