using System;
using GravityRoguelike.Economy;
using UnityEngine;

namespace GravityRoguelike.Combat
{
    /// <summary>Everything a single hit carries. A struct: copied cheaply, no garbage.</summary>
    public struct DamageInfo
    {
        public Transform attacker;
        public int amount;              // how much health to remove
        public Vector2 sourcePosition;  // where the hit came from (for knockback direction)
        public float knockbackForce;    // push strength, 0 = no knockback
    }

    /// <summary>One receiver per target; child colliders share this health pool.</summary>
    public class Health : MonoBehaviour
    {
        /// <summary>Upper limit for max health (also the number of hearts the HUD can show).</summary>
        public const int MaxHealthCap = 10;

        [SerializeField, Min(1)] private int maxHealth = 3;
        [Tooltip("Seconds of immunity after a hit. 0 for enemies, ~1 for the player.")]
        [SerializeField, Min(0f)] private float invincibilityDuration = 0f;
        [Tooltip("Untick if the owner handles its own death (animation, drops).")]
        [SerializeField] private bool deactivateOnDeath = true;

        private int maxHealthOverride; // 0 = no override

        // The override wins while it is active.
        public int MaxHealth => maxHealthOverride > 0 ? maxHealthOverride : maxHealth;
        public bool IsMaxHealthLocked => maxHealthOverride > 0;
        public int CurrentHealth { get; private set; }
        private bool deathCommitted;
        public bool IsDead => deathCommitted || CurrentHealth <= 0;


        // Fired after damage was applied (also for the killing hit)
        public event Action<DamageInfo> Damaged;
        // Fired once when health reaches 0, before the object is deactivated
        public event Action Died;

        /// <summary>
        /// Fired for every Health after damage was applied (also for the killing hit), before
        /// the object is deactivated. Used by global listeners such as GameVfx (hit flash, sparks).
        /// </summary>
        public static event Action<Health, DamageInfo> AnyDamaged;

        /// <summary>Clears the static event, which can survive between Play sessions (Reload Domain off).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { AnyDamaged = null; PlayerDamageScale = 1f; }

        /// <summary>
        /// Multiplier for damage the player takes (endless stages). Always rounded down:
        /// 1 damage stays 1 until the multiplier reaches 2 (stage 11 with +10 % per stage).
        /// </summary>
        public static float PlayerDamageScale { get; set; } = 1f;

        /// <summary>Sets max health to the starting value times <paramref name="factor"/> and fills it (enemies, no cap).</summary>
        public void ScaleMaxHealth(float factor)
        {
            if (baseMaxHealth <= 0) baseMaxHealth = maxHealth;
            maxHealth = Mathf.Max(1, Mathf.RoundToInt(baseMaxHealth * factor));
            CurrentHealth = MaxHealth;
        }

        private int baseMaxHealth;
        private float invincibleUntil;   // Time.time until which hits are ignored

        /// <summary>Remembers the starting max health, so bonuses can be removed later.</summary>
        private void Awake()
        {
            baseMaxHealth = maxHealth;
        }

        // A paused encounter resumes with the same health, unlike a fresh spawn.
        private bool resumeEncounter;
        internal void PauseEncounter() => resumeEncounter = true;

        private void OnEnable()
        {
            if (resumeEncounter)
            {
                resumeEncounter = false;
                return;
            }
            deathCommitted = false;
            CurrentHealth = Mathf.Max(1, MaxHealth);
            invincibleUntil = 0f;         // fresh start after re-enabling
        }

        /// <summary>Old entry point: plain damage with no direction. Still used where no source is known.</summary>
        public bool TakeDamage(int amount)
        {
            return TakeDamage(new DamageInfo { amount = amount });
        }

        /// <summary>Full hit with source and knockback. Returns false if ignored (dead, inactive, invincible).</summary>
        public bool TakeDamage(DamageInfo info)
        {
            if (info.amount <= 0) throw new ArgumentOutOfRangeException(nameof(info.amount));
            if (!isActiveAndEnabled || IsDead) return false;
            if (Time.time < invincibleUntil) return false;

            var run = RunEconomy.Current;
            bool playerHit = run != null && run.PlayerHealth == this;
            invincibleUntil = Time.time + invincibilityDuration + (playerHit ? run.Value(ShopEffect.Immunity) : 0f);
            if (playerHit && run.UseShield()) return false;
            // Always rounded down, so a hit only grows by a whole point once the multiplier gets there.
            if (playerHit && PlayerDamageScale > 1f)
                info.amount = Mathf.Max(1, Mathf.FloorToInt(info.amount * PlayerDamageScale + .0001f));
            if (!playerHit && run?.Player != null && info.attacker != null &&
                info.attacker.IsChildOf(run.Player.transform) && GetComponent<Enemy>() != null)
            {
                info.amount += Mathf.RoundToInt(run.Value(ShopEffect.Damage));
                run.Leech();
            }
            CurrentHealth = Mathf.Max(0, CurrentHealth - info.amount);
            bool lethal = CurrentHealth == 0;
            if (lethal) deathCommitted = true;
            try
            {
                Damaged?.Invoke(info);
                AnyDamaged?.Invoke(this, info);
            }
            finally
            {
                if (lethal)
                {
                    try { Died?.Invoke(); }
                    finally { if (deactivateOnDeath) gameObject.SetActive(false); }
                }
            }
            return true;
        }

        /// <summary>Returns false when inactive, dead or already at full health.</summary>
        public bool Heal(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (!isActiveAndEnabled || IsDead || CurrentHealth >= MaxHealth) return false;

            CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
            return true;
        }

        /// <summary>
        /// Raises the maximum (up to MaxHealthCap) and heals by the same amount (item: Max-HP-Kristall).
        /// Returns false when the cap is already reached or max health is locked.
        /// </summary>
        public bool AddMaxHealth(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (IsDead || IsMaxHealthLocked) return false;
            if (maxHealth >= MaxHealthCap) return false;
            int added = Mathf.Min(amount, MaxHealthCap - maxHealth);
            maxHealth += added;
            CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + added);
            return true;
        }

        /// <summary>Removes item bonuses, e.g. for a new run.</summary>
        public void ResetMaxHealth()
        {
            if (baseMaxHealth <= 0) return; // Awake has not run yet: nothing to undo.
            maxHealth = baseMaxHealth;
            CurrentHealth = Mathf.Min(CurrentHealth, MaxHealth);
        }

        /// <summary>Locks max health to a fixed value. 0 removes the lock.</summary>
        public void SetMaxHealthOverride(int value)
        {
            maxHealthOverride = Mathf.Clamp(value, 0, MaxHealthCap);
            CurrentHealth = Mathf.Min(CurrentHealth, MaxHealth);
        }
    }
}
