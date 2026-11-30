using System;
using GravityRoguelike.Combat;
using UnityEngine;

namespace GravityRoguelike.Progression
{
    /// <summary>
    /// Player level and kill-based XP for the current run. Every kill is 1 XP;
    /// each level needs more kills than the one before. Tune the values here.
    /// </summary>
    public static class PlayerExperience
    {
        /// <summary>Kills needed to go from level 1 to level 2.</summary>
        public const int BaseKills = 3;
        /// <summary>Extra kills for the step from level 1 to 2; the curve below scales it up.</summary>
        public const int ExtraKillsPerLevel = 2;
        /// <summary>
        /// Shape of the curve: 1 = linear (3, 5, 7, 9), 2 = quadratic (3, 5, 11, 21).
        /// Values in between grow faster than linear but much gentler than exponential.
        /// 1.5 gives 3, 5, 9, 13, 19, 25, 32, 40, 48, 57.
        /// </summary>
        public const float GrowthExponent = 1.5f;

        public static int Level { get; private set; } = 1;
        /// <summary>Kills collected towards the next level (starts at 0 again after a level-up).</summary>
        public static int Kills { get; private set; }
        public static int KillsForNextLevel => KillsNeeded(Level);
        /// <summary>0..1 fill of the XP bar.</summary>
        public static float Progress => (float)Kills / KillsForNextLevel;

        /// <summary>Fired with the new level. Hook rewards here, e.g. health.AddMaxHealth(1).</summary>
        public static event Action<int> LevelUp;
        /// <summary>Fired after every kill, level-up and reset.</summary>
        public static event Action Changed;

        /// <summary>BaseKills + ExtraKillsPerLevel * (level - 1) ^ GrowthExponent, rounded.</summary>
        public static int KillsNeeded(int level) =>
            BaseKills + Mathf.RoundToInt(ExtraKillsPerLevel * Mathf.Pow(Mathf.Max(1, level) - 1, GrowthExponent));

        /// <summary>Back to level 1, e.g. for a new run.</summary>
        public static void Reset()
        {
            Level = 1;
            Kills = 0;
            Changed?.Invoke();
        }

        public static void AddKill()
        {
            Kills++;
            if (Kills >= KillsForNextLevel)
            {
                Kills -= KillsForNextLevel;
                Level++;
                Debug.Log($"[PlayerExperience] Level up! Now level {Level}, next level needs {KillsForNextLevel} kills.");
                LevelUp?.Invoke(Level);
            }
            Changed?.Invoke();
        }

        // Statics survive between Play sessions when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LevelUp = null;
            Changed = null;
            Level = 1;
            Kills = 0;
        }

        // Later than SubsystemRegistration, where Health clears its AnyDamaged event.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ListenForKills()
        {
            Health.AnyDamaged -= OnAnyDamaged;
            Health.AnyDamaged += OnAnyDamaged;
        }

        // AnyDamaged fires exactly once with the killing hit, so a target is never counted twice.
        private static void OnAnyDamaged(Health health, DamageInfo info)
        {
            if (health.IsDead && health.GetComponent<PlayerController2D>() == null) AddKill();
        }
    }
}
