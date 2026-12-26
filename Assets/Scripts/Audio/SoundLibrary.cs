using System.Collections.Generic;
using UnityEngine;

namespace GravityRoguelike.Audio
{
    /// <summary>Volume channels. Master scales all others.</summary>
    public enum AudioCategory { Master, SFX, Ambient, UI }

    /// <summary>Every sound the game can trigger. Clips come from Resources/Audio/&lt;folder&gt;.</summary>
    public enum SoundId
    {
        AttackSwing, AttackHit, BowShot, MageCast,
        PlayerHurt, EnemyHurt, EnemyDeath,
        ItemPickup, HeartPickup, GoldPickup,
        GravityTurn, GravityBlocked,
        UiHover, UiClick,
        Drip, Wind, Rumble, CaveLoop
    }

    /// <summary>How one SoundId is played: clip variants, loudness, pitch range and spam guard.</summary>
    public sealed class SoundDefinition
    {
        public readonly SoundId id;
        public readonly string folder;
        public readonly AudioCategory category;
        public readonly float volume;
        public readonly float pitchMin;
        public readonly float pitchMax;
        public readonly float minInterval;
        public AudioClip[] clips;
        public int lastIndex = -1;
        public float lastPlayedAt = -999f;

        public SoundDefinition(SoundId id, string folder, AudioCategory category, float volume,
            float pitchMin, float pitchMax, float minInterval)
        {
            this.id = id; this.folder = folder; this.category = category; this.volume = volume;
            this.pitchMin = pitchMin; this.pitchMax = pitchMax; this.minInterval = minInterval;
        }

        /// <summary>Random variant, never the same one twice in a row (if there are several).</summary>
        public AudioClip PickClip()
        {
            if (clips == null || clips.Length == 0) return null;
            if (clips.Length == 1) return clips[0];
            int index = Random.Range(0, clips.Length - 1);
            if (index >= lastIndex) index++;
            lastIndex = index;
            return clips[index];
        }

        public float PickPitch() => Random.Range(pitchMin, pitchMax);
    }

    /// <summary>
    /// Central sound table. Tweak volumes / pitch ranges here. To replace a placeholder,
    /// drop new clips into the matching Resources/Audio folder (all clips there are variants).
    /// </summary>
    public static class SoundLibrary
    {
        private static Dictionary<SoundId, SoundDefinition> table;

        private static IEnumerable<SoundDefinition> Definitions()
        {
            const AudioCategory sfx = AudioCategory.SFX, amb = AudioCategory.Ambient, ui = AudioCategory.UI;
            yield return new SoundDefinition(SoundId.AttackSwing, "SFX/AttackSwing", sfx, .55f, .90f, 1.12f, .05f);
            yield return new SoundDefinition(SoundId.AttackHit, "SFX/AttackHit", sfx, .80f, .88f, 1.10f, .03f);
            yield return new SoundDefinition(SoundId.BowShot, "SFX/BowShot", sfx, .55f, .92f, 1.10f, .05f);
            yield return new SoundDefinition(SoundId.MageCast, "SFX/MageCast", sfx, .45f, .90f, 1.12f, .08f);
            yield return new SoundDefinition(SoundId.PlayerHurt, "SFX/PlayerHurt", sfx, .85f, .94f, 1.06f, .15f);
            yield return new SoundDefinition(SoundId.EnemyHurt, "SFX/EnemyHurt", sfx, .45f, .85f, 1.20f, .04f);
            yield return new SoundDefinition(SoundId.EnemyDeath, "SFX/EnemyDeath", sfx, .70f, .85f, 1.15f, .04f);
            yield return new SoundDefinition(SoundId.ItemPickup, "SFX/ItemPickup", sfx, .65f, .98f, 1.04f, .05f);
            yield return new SoundDefinition(SoundId.HeartPickup, "SFX/HeartPickup", sfx, .65f, .98f, 1.04f, .05f);
            yield return new SoundDefinition(SoundId.GoldPickup, "SFX/GoldPickup", sfx, .50f, .92f, 1.12f, .03f);
            yield return new SoundDefinition(SoundId.GravityTurn, "SFX/GravityTurn", sfx, .70f, .92f, 1.08f, .10f);
            yield return new SoundDefinition(SoundId.GravityBlocked, "SFX/GravityBlocked", sfx, .55f, .95f, 1.05f, .25f);
            yield return new SoundDefinition(SoundId.UiHover, "UI/UiHover", ui, .35f, .95f, 1.08f, .04f);
            yield return new SoundDefinition(SoundId.UiClick, "UI/UiClick", ui, .60f, .97f, 1.03f, .05f);
            yield return new SoundDefinition(SoundId.Drip, "Ambient/Drip", amb, .45f, .80f, 1.25f, 0f);
            yield return new SoundDefinition(SoundId.Wind, "Ambient/Wind", amb, .40f, .85f, 1.15f, 0f);
            yield return new SoundDefinition(SoundId.Rumble, "Ambient/Rumble", amb, .60f, .85f, 1.10f, 0f);
            yield return new SoundDefinition(SoundId.CaveLoop, "Ambient/CaveLoop", amb, .55f, 1f, 1f, 0f);
        }

        public static SoundDefinition Get(SoundId id)
        {
            if (table == null) Load();
            return table.TryGetValue(id, out var definition) ? definition : null;
        }

        private static void Load()
        {
            table = new Dictionary<SoundId, SoundDefinition>();
            foreach (var definition in Definitions())
            {
                definition.clips = Resources.LoadAll<AudioClip>("Audio/" + definition.folder);
                if (definition.clips.Length == 0)
                    Debug.LogWarning($"[Audio] No clips in Resources/Audio/{definition.folder} for {definition.id}.");
                table[definition.id] = definition;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => table = null;
    }
}
