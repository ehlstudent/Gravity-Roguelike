using UnityEngine;

namespace GravityRoguelike.World.Visuals
{
    /// <summary>
    /// All tunable lighting values in one asset. Create one with Assets > Create > Gravity Roguelike > Lighting Profile
    /// and save it as Resources/Lighting/LightingProfile to use it everywhere. Without an asset the defaults below apply.
    /// </summary>
    [CreateAssetMenu(menuName = "Gravity Roguelike/Lighting Profile", fileName = "LightingProfile")]
    public sealed class LightingProfile : ScriptableObject
    {
        public const string ResourcePath = "Lighting/LightingProfile";

        [Header("Global light (only while a player is in the scene)")]
        [Tooltip("Brightness of everything the player light does not reach.")]
        [Range(0f, 1f)] public float globalIntensity = 0.02f;
        public Color globalColor = new Color(0.62f, 0.55f, 0.85f);
        [Tooltip("Seconds to fade between menu brightness and the dark run.")]
        [Min(0f)] public float fadeTime = 0.8f;

        [Header("Player light")]
        public Color playerColor = new Color(1f, 0.93f, 0.82f);
        [Min(0f)] public float playerIntensity = 1.1f;
        [Tooltip("Fully lit inside this radius (world units).")]
        [Min(0f)] public float playerInnerRadius = 2.5f;
        [Tooltip("The light fades out until this radius (world units).")]
        [Min(0.1f)] public float playerOuterRadius = 10f;
        [Tooltip("0 = soft fade, 1 = hard edge.")]
        [Range(0f, 1f)] public float playerFalloff = 0.6f;
        [Tooltip("Shadows from walls. Off by default: generated rooms make them expensive.")]
        public bool playerShadows;
        [Range(0f, 1f)] public float playerShadowIntensity = 0.9f;

        private static LightingProfile cached;

        /// <summary>The asset from Resources, or a default instance when there is none.</summary>
        public static LightingProfile LoadDefault()
        {
            if (cached != null) return cached;
            cached = Resources.Load<LightingProfile>(ResourcePath);
            if (cached == null)
            {
                cached = CreateInstance<LightingProfile>();
                cached.name = "Default Lighting Profile";
                cached.hideFlags = HideFlags.DontSave;
            }
            return cached;
        }
    }
}
