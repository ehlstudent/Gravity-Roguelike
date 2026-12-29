using UnityEngine;
using GravityRoguelike.Economy;

[CreateAssetMenu(menuName = "Enemies/Slime Boss Definition")]
public sealed class BossDefinition : ScriptableObject
{
    [Header("Tank")]
    [Min(1)] public float scale = 2f;
    [Min(1)] public int healthMultiplier = 12;
    [Range(0, .95f)] public float resistance = .25f;
    [Range(0, 1)] public float knockbackResistance = 1;
    [Range(.05f, 1)] public float movementMultiplier = 1f;
    [Tooltip("Allow one short Hurt reaction below the enrage threshold, while chasing.")]
    public bool thresholdStagger;
    [Range(.01f, 1)] public float enrageHealth = .5f;
    [Min(1)] public int spikeDamageMultiplier = 2;
    [Min(1)] public float spikeKnockbackMultiplier = 1.4f;
    public GoldDropTable reward;
    [Min(1)] public int goldPiles = 8;

    [Header("Attack selection")]
    [Min(.1f)] public float decisionInterval = .3f;
    [Min(.1f)] public float chaosCooldown = 7f;
    [Range(.1f, 1)] public float enragedCooldownMultiplier = .8f;

    [Header("Chaos Launch")]
    [Min(.1f)] public float telegraphSeconds = .85f;
    [Min(1)] public int minLaunches = 3, maxLaunches = 3;
    [Min(.1f)] public float launchSpeed = 34f;
    [Min(.02f)] public float wallPause = .18f;
    [Range(.01f, 1)] public float contactHealthFraction = .65f;
    [Min(0)] public float heavyKnockback = 18;
    [Min(.02f)] public float heavyKnockbackSeconds = .6f;
    [Min(0)] public int gravityChanges = 2;
    [Min(.1f)] public float gravityInterval = .9f;
    [Min(.1f)] public float exhaustedSeconds = 2f;
    [Min(1)] public float exhaustedDamageMultiplier = 1.5f;
    [Range(0, 1)] public float exhaustedMoveMultiplier = .2f;

    [Header("Spike attack and contact")]
    [Range(.1f, 1)] public float hitboxShrink = .85f;
    [Min(.1f)] public float spikeReach = 1.75f;
    [Min(.01f)] public float spikeWidth = .08f;
    [Min(0)] public float spikeCooldown = .7f;
    [Min(.01f)] public float spikeWindup = .45f;
    [Min(.01f)] public float spikeWindupFloor = .35f;
    [Range(0, 1)] public float comboChance = .25f;
    [Range(0, 1)] public float enragedComboChance = .45f;

    [Header("Flight warnings")]
    [Min(.1f)] public float cruiseSpeed = 29f;
    [Min(0)] public float burstSeconds = .14f;
    [Min(.01f)] public float laneTelegraphTime = .5f;
    [Min(.01f)] public float laneFloor = .4f;
    [Min(0)] public float gravitySeparation = .2f;
    [Min(.01f)] public float recoveryWarning = .4f;

    [Header("Suction")]
    [Tooltip("Maximum suction reach in boss body widths. Solid terrain blocks the pull.")]
    [Min(1)] public float suctionRange = 4.5f;
    [Min(0)] public float suctionCooldown = 8f;
    [Min(0)] public float suctionGrace = 2f;
    [Min(.01f)] public float inhaleTime = .8f;
    [Min(.01f)] public float inhaleFloor = .5f;
    [Min(.01f)] public float pullDuration = 2.5f;
    [Min(.01f)] public float pullRamp = .5f;
    [Min(0)] public float pullForce = 32f;
    [Min(0)] public float maxPullSpeed = 12f;
    [Header("One-time reinforcements at enrage")]
    public ShadowSlimeEnemy minionPrefab;
    [Min(0)] public int minionCount = 2;
    [Min(1)] public float minionSpawnDistance = 4f;

    public float Windup(bool enraged) => Mathf.Max(spikeWindupFloor, spikeWindup * (enraged ? enragedCooldownMultiplier : 1));
}
