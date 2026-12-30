using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityRoguelike.World.Stages
{
    public enum StageRoomType { Start, Combat, Hard, Merchant, Treasure, Boss, Exit }

    /// <summary>Grid directions; also the side of a room a portal sits on.</summary>
    public enum StageDirection { North = 0, East = 1, South = 2, West = 3 }

    /// <summary>One room of a stage: a cell on the stage grid plus its connections.</summary>
    public sealed class StageRoom
    {
        public int Id { get; internal set; }
        public Vector2Int Cell { get; internal set; }
        public StageRoomType Type { get; internal set; } = StageRoomType.Combat;
        /// <summary>Number of connections walked from the start room.</summary>
        public int Distance { get; internal set; }
        internal readonly StageRoom[] links = new StageRoom[4];

        /// <summary>The connected room in that direction, or null.</summary>
        public StageRoom Neighbor(StageDirection direction) => links[(int)direction];
        public bool HasLink(StageDirection direction) => links[(int)direction] != null;
        public int LinkCount
        {
            get { int n = 0; foreach (var link in links) if (link != null) n++; return n; }
        }
        public bool IsDeadEnd => LinkCount == 1;

        public IEnumerable<StageDirection> Links()
        {
            for (int i = 0; i < 4; i++)
                if (links[i] != null) yield return (StageDirection)i;
        }

        public override string ToString() => $"{Type} {Cell}";
    }

    /// <summary>
    /// The maze of one stage: 5x5 grid, only part of it is used, so every stage has a
    /// different shape. Deterministic for (seed, stage). Pure data, no scene objects.
    /// </summary>
    public sealed class StageLayout
    {
        public const int DefaultGridSize = 5;
        private const int Attempts = 32;
        /// <summary>Fewer dead ends than this means the maze is mostly one long corridor.</summary>
        private const int MinDeadEnds = 3;
        /// <summary>Boss distance above this share of the room count means a snake.</summary>
        private const float MaxBossDistanceShare = .6f;
        private static readonly Vector2Int[] Steps = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        public int Seed { get; }
        public int Stage { get; }
        public int GridSize { get; }
        public StageDifficulty Difficulty { get; }
        public IReadOnlyList<StageRoom> Rooms => rooms;
        public StageRoom Start { get; private set; }
        public StageRoom Boss { get; private set; }
        public StageRoom Exit { get; private set; }

        private readonly List<StageRoom> rooms = new List<StageRoom>();
        private readonly StageRoom[,] grid;

        public static StageDirection Opposite(StageDirection direction) => (StageDirection)(((int)direction + 2) % 4);
        public static Vector2Int Step(StageDirection direction) => Steps[(int)direction];

        public int DeadEndCount => rooms.FindAll(r => r.IsDeadEnd && r != Start).Count;

        public StageRoom At(Vector2Int cell) =>
            cell.x >= 0 && cell.y >= 0 && cell.x < GridSize && cell.y < GridSize ? grid[cell.x, cell.y] : null;

        private StageLayout(int seed, int stage, int gridSize, StageDifficulty difficulty)
        {
            Seed = seed; Stage = stage; GridSize = gridSize; Difficulty = difficulty;
            grid = new StageRoom[gridSize, gridSize];
        }

        /// <summary>Builds the stage. Retries with derived seeds until the boss is far enough from the start.</summary>
        public static StageLayout Generate(int seed, int stage, int gridSize = DefaultGridSize)
        {
            var difficulty = StageDifficulty.For(stage);
            int count = Mathf.Clamp(difficulty.RoomCount, 4, gridSize * gridSize);
            int minBossDistance = Mathf.Max(3, count / 3);
            int maxBossDistance = Mathf.CeilToInt(count * MaxBossDistanceShare);
            StageLayout best = null;
            int bestScore = int.MinValue;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                var rng = new System.Random(unchecked(seed * 486187739 + stage * 7919 + attempt * 104729));
                var layout = new StageLayout(seed, stage, gridSize, difficulty);
                layout.Grow(rng, count);
                layout.AddLoops(rng, rng.Next(1, 3));
                layout.AssignTypes(rng);
                int boss = layout.Boss.Distance, deadEnds = layout.DeadEndCount;
                bool far = boss >= minBossDistance, branchy = boss <= maxBossDistance && deadEnds >= MinDeadEnds;
                if (far && branchy) return layout;
                // Otherwise keep the closest miss: branching matters more than raw boss distance.
                int score = (far ? 100 : boss) + (branchy ? 200 : deadEnds * 10);
                if (score > bestScore) { bestScore = score; best = layout; }
            }
            return best;
        }

        private StageRoom Add(Vector2Int cell)
        {
            var room = new StageRoom { Id = rooms.Count, Cell = cell };
            rooms.Add(room);
            grid[cell.x, cell.y] = room;
            return room;
        }

        private static void Link(StageRoom a, StageRoom b)
        {
            for (int i = 0; i < 4; i++)
            {
                if (a.Cell + Steps[i] != b.Cell) continue;
                a.links[i] = b;
                b.links[(i + 2) % 4] = a;
                return;
            }
            throw new ArgumentException("Rooms are not grid neighbours.");
        }

        private int PlacedNeighbours(Vector2Int cell)
        {
            int n = 0;
            foreach (var step in Steps) if (At(cell + step) != null) n++;
            return n;
        }

        // Grow from a random start. Prefer cells touching exactly one room: that makes corridors
        // and branches instead of a filled block. Fall back to any free neighbour if stuck.
        private void Grow(System.Random rng, int count)
        {
            Start = Add(new Vector2Int(rng.Next(GridSize), rng.Next(GridSize)));
            var candidates = new List<(Vector2Int cell, StageRoom parent)>();
            while (rooms.Count < count)
            {
                for (int pass = 0; pass < 2 && candidates.Count == 0; pass++)
                {
                    foreach (var room in rooms)
                    foreach (var step in Steps)
                    {
                        var cell = room.Cell + step;
                        if (cell.x < 0 || cell.y < 0 || cell.x >= GridSize || cell.y >= GridSize || At(cell) != null) continue;
                        if (pass == 0 && PlacedNeighbours(cell) != 1) continue;
                        candidates.Add((cell, room));
                    }
                }
                if (candidates.Count == 0) break;
                var pick = candidates[rng.Next(candidates.Count)];
                candidates.Clear();
                Link(pick.parent, Add(pick.cell));
            }
        }

        // A few extra doors between rooms that are far apart in the tree, so the maze has loops.
        private void AddLoops(System.Random rng, int loops)
        {
            for (int tries = 0; loops > 0 && tries < 60; tries++)
            {
                var room = rooms[rng.Next(rooms.Count)];
                int dir = rng.Next(4);
                var other = At(room.Cell + Steps[dir]);
                if (other == null || room.links[dir] != null) continue;
                if (Distances(room)[other.Id] < 4) continue;
                Link(room, other);
                loops--;
            }
        }

        /// <summary>Walking distance (in doors) from one room to every room, by room id.</summary>
        public int[] Distances(StageRoom from)
        {
            var distance = new int[rooms.Count];
            for (int i = 0; i < distance.Length; i++) distance[i] = -1;
            var queue = new Queue<StageRoom>();
            distance[from.Id] = 0;
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var room = queue.Dequeue();
                foreach (var link in room.links)
                {
                    if (link == null || distance[link.Id] >= 0) continue;
                    distance[link.Id] = distance[room.Id] + 1;
                    queue.Enqueue(link);
                }
            }
            return distance;
        }

        private void AssignTypes(System.Random rng)
        {
            var fromStart = Distances(Start);
            foreach (var room in rooms) room.Distance = fromStart[room.Id];
            Start.Type = StageRoomType.Start;

            // Boss: a dead end at (or next to) the largest distance from the start.
            int far = 0;
            foreach (var room in rooms) far = Mathf.Max(far, room.Distance);
            var pool = rooms.FindAll(r => r != Start && r.IsDeadEnd && r.Distance >= far - 1);
            if (pool.Count == 0) pool = rooms.FindAll(r => r != Start && r.Distance == far);
            Boss = pool[rng.Next(pool.Count)];
            Boss.Type = StageRoomType.Boss;

            // Exit: far from the boss (players walk back with the key) and not too close to the start.
            var fromBoss = Distances(Boss);
            Exit = null;
            double bestScore = double.MinValue;
            foreach (var room in rooms)
            {
                if (room == Start || room == Boss || fromBoss[room.Id] < 2) continue;
                double score = fromBoss[room.Id] + room.Distance * .5 + rng.NextDouble() * .25;
                if (score > bestScore) { bestScore = score; Exit = room; }
            }
            if (Exit == null) Exit = rooms.Find(r => r != Start && r != Boss) ?? Boss;
            if (Exit != Boss) Exit.Type = StageRoomType.Exit;

            // Remaining dead ends: one merchant (always on milestone stages), then treasure.
            var deadEnds = rooms.FindAll(r => r.Type == StageRoomType.Combat && r.IsDeadEnd);
            Shuffle(deadEnds, rng);
            int next = 0;
            if (deadEnds.Count > next && (Difficulty.IsMilestone || rng.NextDouble() < Difficulty.MerchantChance))
                deadEnds[next++].Type = StageRoomType.Merchant;
            for (int treasures = 0; next < deadEnds.Count && treasures < 2; next++)
                if (rng.NextDouble() < .6) { deadEnds[next].Type = StageRoomType.Treasure; treasures++; }

            foreach (var room in rooms)
                if (room.Type == StageRoomType.Combat && rng.NextDouble() < Difficulty.HardChance)
                    room.Type = StageRoomType.Hard;
        }

        private static void Shuffle<T>(IList<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
