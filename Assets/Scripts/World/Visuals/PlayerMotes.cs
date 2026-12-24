using GravityRoguelike.VFX;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityRoguelike.World.Visuals
{
    /// <summary>
    /// Fine glittering motes that always float around the player, lit by the player light.
    /// Particles stay where they were born, so walking leaves a soft trail instead of dragging a cloud.
    /// Adds itself to every scene; place one by hand to tune it in the Inspector.
    /// </summary>
    [DefaultExecutionOrder(1060)] // After the player has moved.
    public sealed class PlayerMotes : MonoBehaviour
    {
        [SerializeField] private Color color = new Color(0.85f, 0.75f, 1f, 0.8f);
        [Tooltip("Radius of the area around the player where motes appear (world units).")]
        [SerializeField, Min(0.5f)] private float radius = 3.5f;
        [Tooltip("New motes per second.")]
        [SerializeField, Min(0f)] private float rate = 14f;
        [SerializeField, Min(0.1f)] private float minLifetime = 2f;
        [SerializeField, Min(0.1f)] private float maxLifetime = 4f;
        [SerializeField, Min(0.01f)] private float minSize = 0.04f;
        [SerializeField, Min(0.01f)] private float maxSize = 0.1f;

        private const float SearchInterval = 0.25f;
        private ParticleSystem motes;
        private PlayerController2D player;
        private float nextSearch;
        private static Material material;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoading()
        {
            SceneManager.sceneLoaded -= AddToScene; // Safe when domain reload is off.
            SceneManager.sceneLoaded += AddToScene;
        }

        private static void AddToScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (FindAnyObjectByType<PlayerMotes>(FindObjectsInactive.Include) != null) return;
            new GameObject("Player Motes").AddComponent<PlayerMotes>();
        }

        private void Awake()
        {
            var go = new GameObject("Motes");
            go.transform.SetParent(transform, false);
            motes = go.AddComponent<ParticleSystem>();
            motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = motes.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(minLifetime, maxLifetime);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.CeilToInt(rate * maxLifetime) + 10;
            main.gravityModifier = 0f;

            var emission = motes.emission;
            emission.rateOverTime = rate;

            // A flat disc in the XY plane around the player.
            var shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;
            shape.radiusThickness = 1f;
            shape.scale = new Vector3(1f, 1f, 0.01f);

            var noise = motes.noise; // Slow, lazy floating.
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.4f;
            noise.scrollSpeed = 0.2f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var fade = motes.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = MoteMaterial();
            renderer.sortingOrder = 5; // In front of walls and characters, behind UI.
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
        }

        private void LateUpdate()
        {
            if (player == null && Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + SearchInterval;
                player = FindAnyObjectByType<PlayerController2D>();
            }
            bool inRun = player != null && player.isActiveAndEnabled;
            if (!inRun)
            {
                if (motes.isPlaying) motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            Vector3 position = player.transform.position;
            motes.transform.SetPositionAndRotation(new Vector3(position.x, position.y, 0f), Quaternion.identity);
            if (!motes.isPlaying) motes.Play();
        }

        // Lit, so the motes glitter in the player light and vanish outside it.
        private static Material MoteMaterial()
        {
            if (material != null) return material;
            Shader lit = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (lit == null) return material = VfxAssets.ParticleMaterial;
            material = new Material(lit) { name = "Player Motes", mainTexture = VfxAssets.SoftCircle.texture };
            return material;
        }
    }
}
