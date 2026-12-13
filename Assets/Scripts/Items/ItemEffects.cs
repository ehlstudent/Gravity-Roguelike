using GravityRoguelike.Combat;
using GravityRoguelike.Progression;
using UnityEngine;

namespace GravityRoguelike.Items
{
    /// <summary>What each item does to the player. Tune the values here.</summary>
    public static class ItemEffects
    {
        public const int HeartHeal = 1;
        public const int MaxHealthBonus = 1;
        public const int DamageBonus = 1;
        public const float SpeedMultiplier = 1.15f;
        /// <summary>Boots stop stacking at this multiple of the base speed.</summary>
        public const float MaxSpeedMultiplier = 1.6f;
        /// <summary>Extra jumps in the air from double jump modules (on top of the player's normal air jump).</summary>
        public const int MaxExtraAirJumps = 2;
        /// <summary>Each rapid fire chip multiplies the attack interval with this (0.85 = 15% faster).</summary>
        public const float RapidFireIntervalFactor = 0.85f;
        /// <summary>Rapid fire chips stop stacking at this interval multiplier.</summary>
        public const float MinRapidFireInterval = 0.6f;

        /// <summary>Returns true when the item was used and the pickup should disappear.</summary>
        public static bool TryApply(ItemType type, PlayerController2D player)
        {
            if (player == null) return false;
            switch (type)
            {
                case ItemType.Heart:
                {
                    Health health = FindHealth(player);
                    return health != null && health.Heal(HeartHeal); // Stays on the floor at full HP.
                }
                case ItemType.MaxHealthCrystal:
                {
                    Health health = FindHealth(player);
                    return health != null && health.AddMaxHealth(MaxHealthBonus); // Stays on the floor at 10 hearts.
                }
                case ItemType.DamageShard:
                {
                    // Bonus damage is read by every weapon (sword, arrows, mage spells).
                    PlayerUpgrades.AddBonusDamage(DamageBonus);
                    return true;
                }
                case ItemType.SpeedBoots:
                {
                    float capped = player.BaseMoveSpeed * MaxSpeedMultiplier;
                    player.SetMoveSpeed(Mathf.Min(player.MoveSpeed * SpeedMultiplier, capped));
                    return true;
                }
                case ItemType.DoubleJumpModule:
                    return player.AddAirJump(MaxExtraAirJumps); // Stays on the floor at the cap.
                case ItemType.GlideCapsule:
                    return player.UnlockGlide(); // Stays on the floor if the player can already glide.
                case ItemType.RapidFireChip:
                {
                    GlobalUpgrades upgrades = GlobalUpgrades.FindFor(player);
                    if (upgrades == null)
                    {
                        Debug.LogWarning("ItemEffects: the player has no GlobalUpgrades, so the rapid fire chip does nothing.", player);
                        return false;
                    }
                    return upgrades.ApplyItemAttackSpeed(RapidFireIntervalFactor, MinRapidFireInterval); // Stays at the cap.
                }
                default:
                    return false;
            }
        }

        /// <summary>Short text shown when the item is picked up, e.g. "+1 Max HP".</summary>
        public static string Describe(ItemType type)
        {
            switch (type)
            {
                case ItemType.Heart: return $"+{HeartHeal} HP";
                case ItemType.MaxHealthCrystal: return $"+{MaxHealthBonus} Max HP";
                case ItemType.DamageShard: return $"+{DamageBonus} Damage";
                case ItemType.SpeedBoots: return $"+{Mathf.RoundToInt((SpeedMultiplier - 1f) * 100f)}% Speed";
                case ItemType.DoubleJumpModule: return "+1 Air Jump";
                case ItemType.GlideCapsule: return "Glide (hold Jump)";
                case ItemType.RapidFireChip: return $"+{Mathf.RoundToInt((1f - RapidFireIntervalFactor) * 100f)}% Attack Speed";
                default: return string.Empty;
            }
        }

        /// <summary>Removes all item bonuses and the XP level, e.g. when a new run starts.</summary>
        public static void ResetUpgrades(PlayerController2D player)
        {
            PlayerExperience.Reset();
            PlayerUpgrades.Reset();
            if (player == null) return;
            Health health = player.GetComponent<Health>();
            if (health != null) health.ResetMaxHealth();
            Sword sword = player.GetComponentInChildren<Sword>(true);
            if (sword != null) sword.ResetDamage();
            player.ResetMoveSpeed();
            player.ResetItemAbilities();
            GlobalUpgrades upgrades = GlobalUpgrades.FindFor(player);
            if (upgrades != null) upgrades.ResetItemBonuses();
        }

        private static Health FindHealth(PlayerController2D player)
        {
            Health health = player.GetComponent<Health>();
            if (health == null)
                Debug.LogWarning("ItemEffects: add a Health component to the player for hearts and crystals.", player);
            return health;
        }
    }
}
