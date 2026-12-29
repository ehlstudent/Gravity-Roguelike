using System.Collections.Generic;
using UnityEngine;

namespace GravityRoguelike.World
{
    public sealed class RedCoinChallenge
    {
        public const int Count = 8;
        public const int Reward = 20;
        public const float Duration = 30f;
        public readonly Vector2 Plate;
        public readonly Vector2[] Coins;
        private readonly bool[] taken = new bool[Count];
        private float deadline;
        public int Collected { get; private set; }
        public bool Running { get; private set; }
        public bool Finished { get; private set; }
        public bool Won => Collected == Count;
        public float Remaining(float now) => Running ? Mathf.Max(0, deadline - now) : 0;

        private RedCoinChallenge(Vector2 plate, Vector2[] coins)
        {
            Plate = plate;
            Coins = coins;
        }

        // Keep the order of one verified route. Skip loops, the entrance and the plate.
        public static RedCoinChallenge Plan(Vector2 spawn, Vector2 plate, IReadOnlyList<Vector2> trace)
        {
            var points = new List<Vector2>();
            foreach (var point in trace)
            {
                if ((point - spawn).sqrMagnitude < 4f || (point - plate).sqrMagnitude < 4f) continue;
                bool clear = true;
                foreach (var previous in points)
                    if ((point - previous).sqrMagnitude < 2.56f) { clear = false; break; }
                if (clear) points.Add(point);
            }
            if (points.Count < Count) return null;
            var coins = new Vector2[Count];
            for (int i = 0; i < Count; i++)
                coins[i] = points[i * (points.Count - 1) / (Count - 1)];
            return new RedCoinChallenge(plate, coins);
        }

        public void Start(float now)
        {
            if (Running || Finished) return;
            Running = true;
            deadline = now + Duration;
        }

        public bool Expire(float now)
        {
            if (!Running || now < deadline) return false;
            Running = false;
            Finished = true;
            return true;
        }

        public bool Collect(int index, float now)
        {
            if (!Running || now >= deadline || taken[index]) return false;
            taken[index] = true;
            if (++Collected == Count)
            {
                Running = false;
                Finished = true;
            }
            return true;
        }

        public void Reset()
        {
            System.Array.Clear(taken, 0, Count);
            Collected = 0;
            Running = Finished = false;
        }
    }
}
