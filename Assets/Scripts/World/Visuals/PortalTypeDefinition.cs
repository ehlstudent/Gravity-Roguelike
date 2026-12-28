using UnityEngine;

namespace GravityRoguelike.World.Visuals
{
    [CreateAssetMenu(menuName = "Gravity Roguelike/Portal appearance")]
    public sealed class PortalTypeDefinition : ScriptableObject
    {
        public const int MaxFogParticles = 32;
        public Material surface;
        public Sprite riftSprite;
        public Sprite riftSpriteC;
        public Color primary, secondary, rim;
        [Range(0,1)] public float fracture = .5f;
        [Min(0)] public float lightRadius = 1.6f;
        [Range(0,.6f)] public float lightIntensity = .22f;
        [Range(.5f,.8f)] public float reactionTime = .65f;
        [Range(0,.12f)] public float gravityBias = .045f;
        [Range(0,16)] public int moteCount = 6;
        [Range(0,6)] public int smokeCount;
        [Range(0,4)] public int orbitingRunes;
        [Range(0,3)] public int fogLayers;
        [Range(0,MaxFogParticles)] public int fogCap;
        [Range(.5f,3)] public float fogRadiusInWidths = 2.2f;
        [Range(0,.18f)] public float fogAlpha = .075f;
    }
}
