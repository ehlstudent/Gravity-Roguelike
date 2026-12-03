using UnityEngine;

namespace GravityRoguelike.Combat
{
    // New values always go at the END: Unity saves enums as numbers,
    // so inserting in the middle would change the type of existing assets.
    public enum GlobalUpgradeType
    {
        AttackInterval,
        Maniac,
        Regeneration
    }

    [CreateAssetMenu(
        fileName = "GlobalUpgrade",
        menuName = "Gravity Roguelike/Upgrades/Global Upgrade")]
    public sealed class GlobalUpgradeDefinition : UpgradeDefinition
    {
        [Header("Global Upgrade")]
        [SerializeField] private GlobalUpgradeType upgradeType;

        [Header("Attack Interval")]
        [Tooltip("How much shorter the attack interval gets per level. 0.15 gives 0.85x / 0.70x / 0.55x.")]
        [SerializeField, Range(0f, 0.3f)] private float intervalReductionPerLevel = 0.15f;

        [Header("Maniac")]
        [Tooltip("Multiplier for all player damage while Maniac is active.")]
        [SerializeField, Min(1f)] private float maniacDamageMultiplier = 2f;
        [Tooltip("Fixed max health while Maniac is active. Items cannot change it.")]
        [SerializeField, Min(1)] private int maniacMaxHealth = 1;

        [Header("Regeneration")]
        [Tooltip("Health healed per kill for each level. 1 gives 1 / 2 / 3.")]
        [SerializeField, Min(1)] private int healPerLevel = 1;

        /// <summary>Maniac only has one level, whatever is set in the Inspector.</summary>
        public override int MaxLevel => upgradeType == GlobalUpgradeType.Maniac ? 1 : base.MaxLevel;

        /// <summary>Only offered if the player has a GlobalUpgrades component.</summary>
        public override bool IsAvailable(UpgradeContext context)
        {
            return context.GetPlayerComponent<GlobalUpgrades>() != null;
        }

        /// <summary>Forwards the level to GlobalUpgrades. Level 0 removes the effect.</summary>
        public override void Apply(UpgradeContext context, int level)
        {
            GlobalUpgrades upgrades = context.GetPlayerComponent<GlobalUpgrades>();
            if (upgrades == null)
            {
                Debug.LogWarning($"Cannot apply '{UpgradeName}': no GlobalUpgrades component was found on the player.");
                return;
            }

            level = Mathf.Clamp(level, 0, MaxLevel);

            switch (upgradeType)
            {
                case GlobalUpgradeType.AttackInterval:
                    upgrades.ApplyAttackIntervalLevel(level, intervalReductionPerLevel);
                    break;
                case GlobalUpgradeType.Maniac:
                    upgrades.ApplyManiacLevel(level, maniacDamageMultiplier, maniacMaxHealth);
                    break;
                case GlobalUpgradeType.Regeneration:
                    upgrades.ApplyRegenerationLevel(level, healPerLevel);
                    break;
            }
        }
    }
}
