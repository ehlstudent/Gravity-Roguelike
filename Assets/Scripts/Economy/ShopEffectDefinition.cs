using UnityEngine;

namespace GravityRoguelike.Economy
{
    public enum ShopEffect { Vitality, Damage, Movement, Haste, Jump, Magnet, Heal, Shield, Bounty, Lifesteal, Pierce, Reach, Immunity }

    [CreateAssetMenu(menuName = "Economy/Shop Effect")]
    public sealed class ShopEffectDefinition : ScriptableObject
    {
        public ShopEffect stat;
        [Min(0.01f)] public float amount = 1;
    }
}
