using UnityEngine;

namespace GravityRoguelike.World.Stages
{
    /// <summary>
    /// How hard stage N is. Endless: every value keeps growing (with caps where the game
    /// would break). Tune the numbers here.
    /// </summary>
    public readonly struct StageDifficulty
    {
        /// <summary>1-based stage number.</summary>
        public readonly int Stage;
        public readonly int RoomCount;
        /// <summary>Chance that a combat room is a hard room.</summary>
        public readonly float HardChance;
        public readonly float MerchantChance;
        /// <summary>Multiplier for enemy max health.</summary>
        public readonly float EnemyHealth;
        /// <summary>Multiplier for enemy damage.</summary>
        public readonly float EnemyDamage;
        /// <summary>Extra kills needed to open a combat room.</summary>
        public readonly int ExtraKills;
        /// <summary>Changes every few stages: room colours, enemy set, boss variant.</summary>
        public readonly int Theme;
        /// <summary>Every 5th stage: guaranteed merchant (and later a healing spot).</summary>
        public readonly bool IsMilestone;

        public const int StagesPerTheme = 4;
        public const int MilestoneEvery = 5;

        private StageDifficulty(int stage)
        {
            Stage = Mathf.Max(1, stage);
            int s = Stage - 1;
            RoomCount = Mathf.Min(12 + s, 20);
            HardChance = Mathf.Min(.2f + .05f * s, .6f);
            MerchantChance = .6f;
            EnemyHealth = 1f + .15f * s;
            EnemyDamage = 1f + .10f * s;
            ExtraKills = Mathf.Min(s / 2, 6);
            Theme = s / StagesPerTheme;
            IsMilestone = Stage % MilestoneEvery == 0;
        }

        public static StageDifficulty For(int stage) => new StageDifficulty(stage);

        public override string ToString() =>
            $"Stage {Stage}: {RoomCount} rooms, hard {HardChance:P0}, HP x{EnemyHealth:0.00}, dmg x{EnemyDamage:0.00}, +{ExtraKills} kills, theme {Theme}{(IsMilestone ? ", milestone" : "")}";
    }
}
