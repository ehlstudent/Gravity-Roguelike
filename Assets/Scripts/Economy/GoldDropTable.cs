using UnityEngine;

namespace GravityRoguelike.Economy
{
    [CreateAssetMenu(menuName = "Economy/Enemy Gold Drop")]
    public sealed class GoldDropTable : ScriptableObject
    {
        [Min(1)] public int minimum = 1, maximum = 3;
        public GoldPickup pickup;
        [Range(0,1)] public float extraCoinChance = .10f;
        public float Mean => (minimum + Mathf.Max(minimum, maximum)) * .5f + extraCoinChance;
        public int Roll(System.Random random) => random.Next(minimum, Mathf.Max(minimum,maximum)+1)
            + (random.NextDouble() < extraCoinChance ? 1 : 0);
    }
}
