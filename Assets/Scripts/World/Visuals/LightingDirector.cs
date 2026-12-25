using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace GravityRoguelike.World.Visuals
{
    /// <summary>
    /// Dark run lighting: dims the scene's Global Light 2D while a player exists and carries a soft
    /// point light with the player. The light follows the position only and never rotates, so it looks
    /// the same in all four gravity directions. Adds itself to every scene; place one by hand to assign
    /// a specific LightingProfile.
    /// </summary>
    [DefaultExecutionOrder(1100)] // After camera follow and player movement.
    public sealed class LightingDirector : MonoBehaviour
    {
        [Tooltip("Optional. Empty: Resources/Lighting/LightingProfile, or built-in defaults.")]
        [SerializeField] private LightingProfile profile;

        private const float SearchInterval = 0.25f;

        private Light2D globalLight;
        private bool createdGlobalLight;
        private float originalIntensity = 1f;
        private Color originalColor = Color.white;
        private Light2D playerLight;
        private PlayerController2D player;
        private float nextSearch;
        private float darkness; // 0 = original brightness, 1 = full run darkness.

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoading()
        {
            SceneManager.sceneLoaded -= AddToScene; // Safe when domain reload is off.
            SceneManager.sceneLoaded += AddToScene;
        }

        private static void AddToScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (FindAnyObjectByType<LightingDirector>(FindObjectsInactive.Include) != null) return;
            new GameObject("Lighting Director").AddComponent<LightingDirector>();
        }

        private void Awake()
        {
            if (profile == null) profile = LightingProfile.LoadDefault();
            globalLight = FindGlobalLight();
            if (globalLight == null)
            {
                // Scenes without a global light would be pitch black once lights are in use.
                var go = new GameObject("Global Light 2D (auto)");
                go.transform.SetParent(transform, false);
                globalLight = go.AddComponent<Light2D>();
                globalLight.lightType = Light2D.LightType.Global;
                createdGlobalLight = true;
            }
            originalIntensity = globalLight.intensity;
            originalColor = globalLight.color;
            playerLight = CreatePlayerLight();
        }

        private void OnDisable()
        {
            // Leave the scene as it was, e.g. when the director is removed in the editor.
            if (globalLight != null && !createdGlobalLight)
            {
                globalLight.intensity = originalIntensity;
                globalLight.color = originalColor;
            }
            if (playerLight != null) playerLight.enabled = false;
        }

        private void OnEnable()
        {
            if (playerLight != null) playerLight.enabled = player != null;
        }

        private void LateUpdate()
        {
            // Unity's null check also covers a destroyed player, e.g. after class reselection.
            if (player == null && Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + SearchInterval;
                player = FindAnyObjectByType<PlayerController2D>();
            }
            bool inRun = player != null && player.isActiveAndEnabled;

            float step = profile.fadeTime > 0f ? Time.unscaledDeltaTime / profile.fadeTime : 1f;
            darkness = Mathf.MoveTowards(darkness, inRun ? 1f : 0f, step);
            if (globalLight != null)
            {
                globalLight.intensity = Mathf.Lerp(originalIntensity, profile.globalIntensity, darkness);
                globalLight.color = Color.Lerp(originalColor, profile.globalColor, darkness);
            }

            playerLight.enabled = inRun;
            if (!inRun) return;
            ApplyPlayerLightSettings();
            Vector3 position = player.transform.position;
            // Position only, upright in the world: gravity turns rotate the player, never the light.
            playerLight.transform.SetPositionAndRotation(new Vector3(position.x, position.y, 0f), Quaternion.identity);
            playerLight.intensity = profile.playerIntensity * darkness;
        }

        private Light2D CreatePlayerLight()
        {
            var go = new GameObject("Player Light 2D");
            go.transform.SetParent(transform, false);
            var light = go.AddComponent<Light2D>(); // Targets all sorting layers by default.
            light.lightType = Light2D.LightType.Point;
            light.blendStyleIndex = 0;
            light.enabled = false;
            return light;
        }

        // Cheap property writes, so changes in the profile asset show up live while playing.
        private void ApplyPlayerLightSettings()
        {
            playerLight.color = profile.playerColor;
            playerLight.pointLightInnerRadius = Mathf.Min(profile.playerInnerRadius, profile.playerOuterRadius);
            playerLight.pointLightOuterRadius = profile.playerOuterRadius;
            playerLight.falloffIntensity = profile.playerFalloff;
            playerLight.shadowsEnabled = profile.playerShadows;
            playerLight.shadowIntensity = profile.playerShadowIntensity;
        }

        private static Light2D FindGlobalLight()
        {
            foreach (var light in FindObjectsByType<Light2D>(FindObjectsSortMode.None))
                if (light.lightType == Light2D.LightType.Global) return light;
            return null;
        }
    }
}
