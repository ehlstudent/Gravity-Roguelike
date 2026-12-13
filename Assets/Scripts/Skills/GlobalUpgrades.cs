using UnityEngine;

namespace GravityRoguelike.Combat
{
    /// <summary>
    /// Holds upgrade values that apply to every weapon (sword, bow, staff).
    /// Weapons read these values themselves. Upgrade levels are tracked by UpgradeManager.
    /// Put this component somewhere in the Player hierarchy.
    /// </summary>
    public class GlobalUpgrades : MonoBehaviour
    {
        private const float MinIntervalMultiplier = 0.1f;

        [Tooltip("Player Health used by Maniac and Regeneration. Found in the player hierarchy if empty.")]
        [SerializeField] private Health playerHealth;

        /// <summary>
        /// Multiplier for the time of an attack cycle: 1 = base, 0.85 = 15% shorter.
        /// Weapons multiply their attack interval (and animation length) with it.
        /// </summary>
        public float AttackIntervalMultiplier =>
            Mathf.Max(MinIntervalMultiplier, levelIntervalMultiplier * itemIntervalMultiplier);

        private float levelIntervalMultiplier = 1f;   // from the attack speed upgrade (level-up)
        private float itemIntervalMultiplier = 1f;    // from rapid fire chips (items)

        /// <summary>Multiplier for all damage the player's attacks deal (Maniac: 2). Applied last, after all other bonuses.</summary>
        public float DamageMultiplier { get; private set; } = 1f;

        /// <summary>Health restored per kill (Regeneration). 0 = no healing.</summary>
        public int HealPerKill { get; private set; }

        /// <summary>Finds missing references and resets all upgrades once when the scene starts.</summary>
        private void Awake()
        {
            ResetUpgrades();
        }

        /// <summary>Starts listening to all hits, to detect kills.</summary>
        private void OnEnable()
        {
            Health.AnyDamaged += OnAnyDamaged;
        }

        /// <summary>Stops listening. Important because the event is static and outlives this object.</summary>
        private void OnDisable()
        {
            Health.AnyDamaged -= OnAnyDamaged;
        }

        /// <summary>Heals the player if this hit killed an enemy.</summary>
        private void OnAnyDamaged(Health target, DamageInfo info)
        {
            if (HealPerKill <= 0 || playerHealth == null) return;
            // Only deaths count, and not the player's own.
            if (!target.IsDead || target.GetComponent<PlayerController2D>() != null) return;
            playerHealth.Heal(HealPerKill);
        }

        /// <summary>Sets the attack interval level; each level makes the interval reductionPerLevel shorter.</summary>
        public void ApplyAttackIntervalLevel(int level, float reductionPerLevel)
        {
            float reduction = Mathf.Max(0f, reductionPerLevel) * Mathf.Max(0, level);
            levelIntervalMultiplier = Mathf.Max(MinIntervalMultiplier, 1f - reduction);
        }

        /// <summary>
        /// Item bonus (Schnellfeuer-Chip): multiplies the attack interval with factor, down to minMultiplier.
        /// Returns false if the item cap is already reached, so the pickup stays on the floor.
        /// </summary>
        public bool ApplyItemAttackSpeed(float factor, float minMultiplier)
        {
            if (itemIntervalMultiplier <= minMultiplier + 0.001f) return false;
            itemIntervalMultiplier = Mathf.Max(minMultiplier, itemIntervalMultiplier * Mathf.Clamp(factor, 0.1f, 1f));
            return true;
        }

        /// <summary>Removes item bonuses only (level-up upgrades stay), e.g. when a new run starts.</summary>
        public void ResetItemBonuses() => itemIntervalMultiplier = 1f;

        /// <summary>Maniac: level 1 multiplies damage and locks max health; level 0 removes both.</summary>
        public void ApplyManiacLevel(int level, float damageMultiplier, int fixedMaxHealth)
        {
            bool active = level > 0;
            DamageMultiplier = active ? Mathf.Max(1f, damageMultiplier) : 1f;
            if (playerHealth != null)
                playerHealth.SetMaxHealthOverride(active ? Mathf.Max(1, fixedMaxHealth) : 0);
        }

        /// <summary>Regeneration: each level heals healPerLevel more per kill (1 / 2 / 3 with healPerLevel = 1).</summary>
        public void ApplyRegenerationLevel(int level, int healPerLevel)
        {
            HealPerKill = Mathf.Max(0, level) * Mathf.Max(0, healPerLevel);
        }

        /// <summary>Applies DamageMultiplier to a damage value. Never returns less than 1.</summary>
        public int ScaleDamage(int baseDamage)
        {
            return Mathf.Max(1, Mathf.RoundToInt(baseDamage * DamageMultiplier));
        }

        /// <summary>
        /// Scales damage for anything that belongs to a player (weapon, projectile owner).
        /// Returns the unchanged value if no GlobalUpgrades exists.
        /// </summary>
        public static int ScaleDamageFor(Component source, int baseDamage)
        {
            GlobalUpgrades upgrades = source != null ? FindFor(source) : null;
            return upgrades != null ? upgrades.ScaleDamage(baseDamage) : baseDamage;
        }

        /// <summary>Removes all global upgrade effects, e.g. at the start of a new run.</summary>
        public void ResetUpgrades()
        {
            levelIntervalMultiplier = 1f;
            itemIntervalMultiplier = 1f;
            DamageMultiplier = 1f;
            HealPerKill = 0;
            if (playerHealth != null) playerHealth.SetMaxHealthOverride(0);
        }

        /// <summary>Searches this object's parents first, then the whole player hierarchy.</summary>
        private T FindInPlayer<T>() where T : Component
        {
            T found = GetComponentInParent<T>(true);
            if (found == null) found = transform.root.GetComponentInChildren<T>(true);
            return found;
        }

        /// <summary>
        /// Finds the GlobalUpgrades of the player a weapon belongs to (parents first, then the whole hierarchy).
        /// Returns null if there is none; weapons then behave as before.
        /// </summary>
        public static GlobalUpgrades FindFor(Component weapon)
        {
            GlobalUpgrades found = weapon.GetComponentInParent<GlobalUpgrades>(true);
            if (found == null)
                found = weapon.transform.root.GetComponentInChildren<GlobalUpgrades>(true);
            return found;
        }
    }
}
