using UnityEngine;

namespace GravityRoguelike.World.Visuals
{
    /// <summary>
    /// The look of one room: tile tints, fog, dust and parallax colours. AtmosphereDirector picks one per
    /// room depth, so every generated room fits without hand placement. Create your own with
    /// Assets > Create > Gravity Roguelike > Room Theme and assign them on an AtmosphereDirector.
    /// </summary>
    [CreateAssetMenu(menuName = "Gravity Roguelike/Room Theme", fileName = "RoomTheme")]
    public sealed class RoomTheme : ScriptableObject
    {
        [Header("Tiles")]
        public Color wallTint = Color.white;
        public Color backgroundTint = Color.white;

        [Header("Parallax (behind the room, unlit silhouettes)")]
        public Color farRocks = new Color(0.16f, 0.09f, 0.26f, 0.7f);
        public Color debris = new Color(0.3f, 0.18f, 0.48f, 0.45f);

        [Header("Room light (invisible key light that lights the whole room)")]
        public Color keyLight = new Color(0.85f, 0.42f, 1f);
        [Min(0f)] public float keyLightIntensity = 0.35f;

        [Header("Atmosphere")]
        public Color fog = new Color(0.35f, 0.18f, 0.6f, 0.12f);
        [Tooltip("Dust is lit by the player light, so it only shows close to the player.")]
        public Color dust = new Color(0.8f, 0.7f, 1f, 0.6f);

        public static RoomTheme Create(string themeName, Color wall, Color background, Color farRocks, Color debris, Color fog, Color dust, Color keyLight)
        {
            var theme = CreateInstance<RoomTheme>();
            theme.name = themeName;
            theme.hideFlags = HideFlags.DontSave;
            theme.wallTint = wall;
            theme.backgroundTint = background;
            theme.farRocks = farRocks;
            theme.debris = debris;
            theme.fog = fog;
            theme.dust = dust;
            theme.keyLight = keyLight;
            return theme;
        }

        /// <summary>Built-in themes, one per depth band: violet, deep blue, ember. All stay dark and purple-black.</summary>
        public static RoomTheme[] Defaults() => new[]
        {
            Create("Violet Hollow", new Color(0.86f, 0.8f, 1f), new Color(0.6f, 0.5f, 0.8f),
                new Color(0.16f, 0.09f, 0.26f, 0.7f), new Color(0.32f, 0.18f, 0.5f, 0.45f),
                new Color(0.38f, 0.2f, 0.65f, 0.12f), new Color(0.8f, 0.7f, 1f, 0.6f), new Color(0.85f, 0.42f, 1f)),
            Create("Abyssal Drift", new Color(0.76f, 0.82f, 1f), new Color(0.42f, 0.46f, 0.75f),
                new Color(0.08f, 0.1f, 0.24f, 0.7f), new Color(0.16f, 0.24f, 0.48f, 0.45f),
                new Color(0.18f, 0.26f, 0.6f, 0.12f), new Color(0.65f, 0.8f, 1f, 0.6f), new Color(0.45f, 0.55f, 1f)),
            Create("Ember Rift", new Color(0.95f, 0.8f, 0.9f), new Color(0.62f, 0.38f, 0.58f),
                new Color(0.22f, 0.07f, 0.18f, 0.7f), new Color(0.48f, 0.16f, 0.36f, 0.45f),
                new Color(0.55f, 0.16f, 0.4f, 0.13f), new Color(1f, 0.65f, 0.8f, 0.6f), new Color(1f, 0.45f, 0.72f)),
        };
    }
}
