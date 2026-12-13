using GravityRoguelike.Combat;
using GravityRoguelike.Items;
using UnityEngine;

namespace GravityRoguelike.Progression
{
    public enum UpgradeType { Strength, MaxHealth, Speed }

    /// <summary>Level-up rewards. Tune the values here; LevelUpMenu only displays and picks them.</summary>
    public static class PlayerUpgrades
    {
        public const int StrengthBonus = 1;
        public const int MaxHealthBonus = 1;

        /// <summary>Extra damage on every player attack (sword, arrows, mage orbs and sweeps).</summary>
        public static int BonusDamage { get; private set; }

        /// <summary>Item bonus (Schadens-Splitter). Works for every class because all weapons read BonusDamage.</summary>
        public static void AddBonusDamage(int amount)
        {
            if (amount > 0) BonusDamage += amount;
        }

        /// <summary>The choices offered on every level-up, in card order.</summary>
        public static readonly UpgradeType[] Offered = { UpgradeType.Strength, UpgradeType.MaxHealth, UpgradeType.Speed };

        /// <summary>False when the upgrade would do nothing, e.g. 10 hearts or speed already at its cap.</summary>
        public static bool CanApply(UpgradeType type, PlayerController2D player)
        {
            if (player == null) return false;
            switch (type)
            {
                case UpgradeType.Strength:
                    return true;
                case UpgradeType.MaxHealth:
                    Health health = player.GetComponent<Health>();
                    return health != null && !health.IsMaxHealthLocked && health.MaxHealth < Health.MaxHealthCap;
                case UpgradeType.Speed:
                    return player.MoveSpeed < player.BaseMoveSpeed * ItemEffects.MaxSpeedMultiplier - 0.001f;
                default:
                    return false;
            }
        }

        public static bool Apply(UpgradeType type, PlayerController2D player)
        {
            if (!CanApply(type, player)) return false;
            switch (type)
            {
                case UpgradeType.Strength:
                    BonusDamage += StrengthBonus;
                    return true;
                case UpgradeType.MaxHealth:
                    return player.GetComponent<Health>().AddMaxHealth(MaxHealthBonus);
                case UpgradeType.Speed:
                    // Same step and cap as the speed boots item, so both share one limit.
                    float capped = player.BaseMoveSpeed * ItemEffects.MaxSpeedMultiplier;
                    player.SetMoveSpeed(Mathf.Min(player.MoveSpeed * ItemEffects.SpeedMultiplier, capped));
                    return true;
                default:
                    return false;
            }
        }

        public static string Title(UpgradeType type)
        {
            switch (type)
            {
                case UpgradeType.Strength: return $"+{StrengthBonus} Strength";
                case UpgradeType.MaxHealth: return $"+{MaxHealthBonus} Max Health";
                case UpgradeType.Speed: return $"+{Mathf.RoundToInt((ItemEffects.SpeedMultiplier - 1f) * 100f)}% Speed";
                default: return type.ToString();
            }
        }

        public static string Description(UpgradeType type)
        {
            switch (type)
            {
                case UpgradeType.Strength: return "All your attacks deal\nmore damage.";
                case UpgradeType.MaxHealth: return $"One more heart\n(up to {Health.MaxHealthCap}), filled.";
                case UpgradeType.Speed: return $"Run faster\n(up to +{Mathf.RoundToInt((ItemEffects.MaxSpeedMultiplier - 1f) * 100f)}%).";
                default: return string.Empty;
            }
        }

        /// <summary>Removes the strength bonus. Health and speed are reset by ItemEffects.ResetUpgrades.</summary>
        public static void Reset() => BonusDamage = 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => BonusDamage = 0;
    }
}
