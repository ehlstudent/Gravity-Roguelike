using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GravityRoguelike.Economy
{
    [CreateAssetMenu(menuName = "Economy/Merchant Pool")]
    public sealed class ShopPoolDefinition : ScriptableObject
    {
        public GravityRoguelike.Run.ClassDefinition warrior, archer, mage;
        public GravityRoguelike.Run.ClassDefinition ClassFor(PlayerController2D player) =>
            player.GetComponentInChildren<GravityRoguelike.Combat.MageSpellController>(true) != null ? mage :
            player.GetComponentInChildren<GravityRoguelike.Combat.ArcherBow>(true) != null ? archer : warrior;
        public ShopItemDefinition[] items;
        [Min(1)] public int stockSize = 6;
        [Min(1)] public int rerollPrice = 4;
        [Min(2)] public int minimumSpacing = 3, maximumSpacing = 4;
        [Min(0)] public float visitMarkup = .08f, stackMarkup = .12f;
        public Sprite portrait, stall, coin, tablet, frame;
        [Min(.1f)] public float tradeRadius = 4;
        public Key interactKey = Key.F;
        public AudioClip arrivalSound, buySound;
        public string[] greetings = { "Warm yourself, traveler. Take a look." };
        public string[] thanks = { "A fair trade. May it serve you well." };
        public string[] refusals = { "A few more coins, traveler." };
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public Key debugGoldKey = Key.F9;
        [Min(1)] public int debugGold = 60;
#endif

        // Windows are counted in route rooms (one-based). Never consume the layout RNG.
        public bool[] MerchantSlots(int seed, int count, int boss)
        {
            var slots = new bool[count];
            var rng = new System.Random(unchecked(seed ^ 0x4D455243));
            int earliest = Mathf.Max(2, minimumSpacing) - 1;
            int extra = Mathf.Max(0, maximumSpacing - Mathf.Max(2, minimumSpacing));
            while (earliest < count - 1)
            {
                int last = Mathf.Min(count - 2, earliest + extra);
                int slot = rng.Next(earliest, last + 1);
                if (slot == boss) slot = slot < last ? slot + 1 : slot - 1;
                if (slot >= earliest && slot != boss) slots[slot] = true;
                earliest = Mathf.Max(earliest, slot) + Mathf.Max(2, minimumSpacing);
            }
            return slots;
        }
    }
}
