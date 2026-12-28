using System;
using System.Collections.Generic;

namespace GravityRoguelike.World
{
    public enum BossId { Bat, Slime }
    public enum BossFallback { LeastRecentlyDefeated, Random, RepeatLast }
    public enum BossOverride { Automatic, Bat, Slime }

    public interface IBossEncounter
    {
        bool EncounterActive { get; }
        string DisplayName { get; }
        event Action<BossId> BossDefeated;
    }

    public static class BossSelector
    {
        public static BossId Choose(IReadOnlyList<BossId> history, BossFallback fallback)
        {
            int bat = -1, slime = -1;
            for (int i=0; i<history.Count; i++)
                if (history[i] == BossId.Bat) bat = i;
                else slime = i;
            if (bat < 0) return BossId.Bat;
            if (slime < 0) return BossId.Slime;
            if (fallback == BossFallback.RepeatLast) return history[history.Count-1];
            if (fallback == BossFallback.Random)
            {
                // A replay of this defeat history produces the same choice, independent of map RNG.
                int seed = 17;
                for (int i=0; i<history.Count; i++) seed = unchecked(seed*31 + (int)history[i]+1);
                return (BossId)new Random(seed).Next(2);
            }
            return bat < slime ? BossId.Bat : BossId.Slime;
        }
    }
}

