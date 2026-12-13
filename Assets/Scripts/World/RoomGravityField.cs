using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityRoguelike.World
{
    [Serializable]
    public sealed class FractureSettings
    {
        [Min(0.01f)] public float minStrength = 9.81f;
        [Min(0.01f)] public float maxStrength = 18f;
        public AnimationCurve strengthByDepth = AnimationCurve.EaseInOut(0, 0, 1, 1);
        public AnimationCurve nonSouthChance = AnimationCurve.Linear(0, 0, 1, 0.75f);
        [Min(0)] public float hysteresis = 0.06f;
        [Range(0, 1)] public float opposingBorderDamping = 0.16f;
        [Min(0)] public float terminalSpeedFactor = 1f;
        public bool compensateJump = true;
        [Min(0)] public float knockbackMultiplier = 1f;
        [Min(1)] public int searchBudget = 6000;
        [Min(1)] public int replayTickBudget = 24000;
        public bool showFlow = true;
        [Range(0, 0.12f)] public float tintAlpha = 0.035f;
        [Range(0, 0.5f)] public float flowAlpha = 0.16f;
        [Range(1, 32)] public int flowDensity = 10;
        public bool showCompass = true;
        public Vector2 compassPosition = new Vector2(20, 172);
        public bool showGizmos = true;
    }

    public readonly struct GravitySection
    {
        public readonly Rect Bounds;
        public readonly GravityDirection Direction;
        public GravitySection(Rect bounds, GravityDirection direction)
        { Bounds = bounds; Direction = direction; }
    }

    public sealed class RoomGravityField : MonoBehaviour
    {
        private static readonly List<RoomGravityField> fields = new List<RoomGravityField>();
        public static bool HasFields => fields.Count != 0;
        public event Action<int, GravityDirection> OnSectionGravityChanged;
        public event Action<GravityBody, int, int> OnSectionEntered;
        public FractureSettings Settings { get; private set; }
        public Rect Bounds { get; private set; }
        public Vector2 Entry { get; private set; }
        public int Configuration { get; private set; }
        private float depthRadius;
        public void Initialize(Rect bounds, int configuration, Vector2 entry, FractureSettings settings)
        {
            Bounds = bounds;
            Configuration = configuration;
            Settings = settings;
            SetEntry(entry);
            if (!fields.Contains(this)) fields.Add(this);
        }

        public void SetEntry(Vector2 entry)
        {
            Entry = entry;
            Vector2 far = new Vector2(Mathf.Max(Mathf.Abs(entry.x - Bounds.xMin), Mathf.Abs(entry.x - Bounds.xMax)),
                Mathf.Max(Mathf.Abs(entry.y - Bounds.yMin), Mathf.Abs(entry.y - Bounds.yMax)));
            depthRadius = Mathf.Max(far.magnitude, 0.001f);
        }

        private void OnDisable() => fields.Remove(this);
        private void OnEnable() { if (Settings != null && !fields.Contains(this)) fields.Add(this); }
        public static RoomGravityField At(Vector2 position)
        {
            foreach (var field in fields) if (field.Bounds.Contains(position)) return field;
            return null;
        }
        public static Vector2Int DownAt(Vector2 position)
        {
            var field = At(position);
            return field == null ? Vector2Int.RoundToInt(Physics2D.gravity.normalized) :
                Axis(DirectionAt(field.Configuration, field.SectionAt(position)));
        }
        public static Vector2Int Axis(GravityDirection d)
        {
            switch (d)
            {
                case GravityDirection.Left: return Vector2Int.left;
                case GravityDirection.Right: return Vector2Int.right;
                case GravityDirection.Up: return Vector2Int.up;
                default: return Vector2Int.down;
            }
        }
        public static int SeedConfiguration(int seed, int index, float chance)
        {
            if (index == 0) return 0;
            var random = new System.Random(seed);
            int config = 0;
            for (int i = 0; i < 4; i++)
                if (random.NextDouble() < chance) config |= random.Next(1, 4) << (2 * i);
            return config;
        }

        public static GravityDirection DirectionAt(int configuration, int section) =>
            (GravityDirection)((configuration >> (section * 2)) & 3);

        public static int Turn(int config, int section, bool clockwise)
        {
            Vector2Int down = Axis(DirectionAt(config, section));
            var v = clockwise ? new Vector2Int(down.y, -down.x) : new Vector2Int(-down.y, down.x);
            GravityDirection d = v.x < 0 ? GravityDirection.Left : v.x > 0 ? GravityDirection.Right :
                v.y > 0 ? GravityDirection.Up : GravityDirection.Down;
            int shift = 2 * section;
            return (config & ~(3 << shift)) | ((int)d << shift);
        }

        public int SectionAt(Vector2 p, int previous = -1)
        {
            Vector2 delta = p - Bounds.center;
            float margin = Settings.hysteresis;
            bool right = previous >= 0 && Mathf.Abs(delta.x) <= margin ? (previous & 1) != 0 : delta.x >= 0;
            bool upper = previous >= 0 && Mathf.Abs(delta.y) <= margin ? (previous & 2) != 0 : delta.y >= 0;
            return (right ? 1 : 0) + (upper ? 2 : 0);
        }

        public GravitySection GetSection(int index)
        {
            Vector2 size = Bounds.size * 0.5f;
            Vector2 min = Bounds.min + new Vector2((index & 1) * size.x, (index >> 1) * size.y);
            return new GravitySection(new Rect(min, size), DirectionAt(Configuration, index));
        }
        public float Depth01(Vector2 position) => Mathf.Clamp01(Vector2.Distance(Entry, position) / depthRadius);
        public float Strength(Vector2 position) => Mathf.Lerp(Settings.minStrength, Mathf.Max(Settings.minStrength, Settings.maxStrength),
            Settings.strengthByDepth.Evaluate(Depth01(position)));
        public Vector2 GetGravity(Vector2 position, int previous = -1) =>
            (Vector2)Axis(DirectionAt(Configuration, SectionAt(position, previous))) * Strength(position);
        public void Rotate(int section, bool clockwise)
        {
            Configuration = Turn(Configuration, section, clockwise);
            OnSectionGravityChanged?.Invoke(section, DirectionAt(Configuration, section));
        }
        internal void Enter(GravityBody body, int from, int to) => OnSectionEntered?.Invoke(body, from, to);

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (Settings == null || !Settings.showGizmos) return;
            for (int i = 0; i < 4; i++)
            {
                var section = GetSection(i);
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireCube(section.Bounds.center, section.Bounds.size);
                Vector2 v = Axis(section.Direction);
                Vector2 tip = section.Bounds.center + 2 * v;
                Gizmos.DrawLine(section.Bounds.center, tip);
                Vector2 side = new Vector2(-v.y, v.x) * 0.35f;
                Gizmos.DrawLine(tip, tip - v * 0.55f + side);
                Gizmos.DrawLine(tip, tip - v * 0.55f - side);
                UnityEditor.Handles.Label(section.Bounds.center, $"{section.Direction}  {Strength(section.Bounds.center):F1}");
            }
        }
#endif
    }
}
