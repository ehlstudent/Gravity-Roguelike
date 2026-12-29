using System;
using System.Collections.Generic;

namespace GravityRoguelike.World
{
    public enum EncounterType { Normal, Hard, Merchant, Boss }

    // A row describes the options after clearing one room. All branches rejoin
    // at the next decision, so the number of prepared rooms grows linearly.
    public sealed class PortalRun
    {
        public const int RoomCount = 10;
        public const int MaxChoices = 3;
        private readonly EncounterType[][] rows = new EncounterType[RoomCount][];
        private readonly int[] path = new int[RoomCount];
        private readonly bool[] counted = new bool[RoomCount];
        public int CurrentOption => path[Depth];
        private string roomLabel;
        public string RoomLabel => roomLabel ??= Depth == 0
            ? $"1/{RoomCount}"
            : $"{Depth + 1}{(char)('A' + CurrentOption)}/{RoomCount}";
        public int PreviousOption => Depth > 0 ? path[Depth - 1] : -1;
        public int Depth { get; private set; }
        public int BossOffers { get; private set; }
        public int MerchantOffers { get; private set; }
        public bool Open { get; private set; }
        public IReadOnlyList<EncounterType> Options(int depth) => rows[depth];

        public PortalRun(int seed, int normalWeight, int hardWeight, bool merchants, bool bosses)
        {
            var rng = new Random(seed ^ 0x504F5254);
            double normalChance = Math.Max(1, normalWeight) /
                (Math.Max(1, normalWeight) + (double)Math.Max(1, hardWeight));
            for (int section = 0; section < 3; section++)
            {
                // Boss weights 1:3:6 within each section. Reserve a different
                // merchant slot, never making the last room a shop.
                int roll = rng.Next(10);
                int boss = !bosses ? -1 : roll == 0 ? 0 : roll < 4 ? 1 : 2;
                int merchant = -1;
                if (merchants)
                {
                    var slots = new List<int> { 0, 1 };
                    if (section < 2) slots.Add(2);
                    slots.Remove(boss);
                    merchant = slots[rng.Next(slots.Count)];
                }
                for (int i = 0; i < 3; i++)
                {
                    bool normal = rng.NextDouble() < normalChance;
                    var row = new List<EncounterType> { normal ? EncounterType.Normal : EncounterType.Hard };
                    if (i == boss) row.Add(EncounterType.Boss);
                    if (i == merchant) row.Add(EncounterType.Merchant);
                    if (row.Count == 1 || rng.Next(2) == 0)
                        row.Add(normal ? EncounterType.Hard : EncounterType.Normal);
                    for (int j = row.Count - 1; j > 0; j--)
                    {
                        int k = rng.Next(j + 1);
                        (row[j], row[k]) = (row[k], row[j]);
                    }
                    rows[section * 3 + i] = row.ToArray();
                }
            }
            rows[RoomCount - 1] = Array.Empty<EncounterType>();
        }

        private readonly List<BossId> defeatedBosses = new List<BossId>();
        public IReadOnlyList<BossId> DefeatedBosses => defeatedBosses;
        internal void RecordDefeat(BossId id) => defeatedBosses.Add(id);

        public void Reset()
        {
            defeatedBosses.Clear();
            Array.Clear(counted, 0, counted.Length);
            Depth = BossOffers = MerchantOffers = 0;
            roomLabel = null;
            Open = false;
        }

        public bool Reveal()
        {
            if (Open || rows[Depth].Length == 0) return false;
            Open = true;
            if (counted[Depth]) return true;
            counted[Depth] = true;
            foreach (var type in rows[Depth])
            {
                if (type == EncounterType.Boss) BossOffers++;
                if (type == EncounterType.Merchant) MerchantOffers++;
            }
            return true;
        }

        public bool Choose(int index)
        {
            if (!Open || index < 0 || index >= rows[Depth].Length) return false;
            Open = false;
            path[++Depth] = index;
            roomLabel = null;
            return true;
        }

        public bool Back()
        {
            if (Depth == 0) return false;
            Depth--;
            roomLabel = null;
            Open = false;
            return true;
        }
    }
}
