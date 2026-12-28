using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace GravityRoguelike.World
{
    public enum GravityTurn { Left, Right, Flip }
    [Serializable]
    public sealed class FractureSettings
    {
        [Min(0.01f)] public float minStrength = 9.81f;
        [Min(0.01f)] public float maxStrength = 18f;
        public AnimationCurve strengthByDepth = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [Min(.25f)] public float horizonTurnDuration = 6f;
        [Min(1)] public float horizonPeakMultiplier = 1.25f;
        public AnimationCurve horizonStrengthByDepth = AnimationCurve.Linear(0,0,1,1);
        public AnimationCurve nonSouthChance = AnimationCurve.Linear(0, 0, 1, 0.75f);
        [Min(0)] public float hysteresis = 0.06f;
        [Range(.01f,.5f)] public float minimumSectionFraction = .2f;
        [Tooltip("Minimum width and height in world units (one unit per showcase tile).")]
        [Min(1)] public float minimumSectionSize = 3f;
        [Tooltip("Minimum seconds between section cues across all rooms.")]
        [Min(.5f)] public float pulseInterval = .65f;
        [Range(0f,.18f)] public float previewArrowAlpha = .14f;
        [Range(0, 1)] public float opposingBorderDamping = 0.16f;
        [Tooltip("Seconds after crossing into another section before its gravity takes over, so a fall does not bend " +
                 "the moment it touches a border. Q/E turns of the section you are in still apply at once. Zero switches immediately.")]
        [Min(0)] public float borderGravityDelay = 0.5f;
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
        private readonly Rect[] sections = new Rect[4];
        private bool verticalFirst;
        private float primary, secondaryA, secondaryB;
        public bool IsHorizon { get; private set; }
        public int ConvergingConfiguration { get; private set; }
        private readonly float[] revertAt = new float[4];
        private Coroutine reverting;
        private static readonly WaitForFixedUpdate PhysicsTick = new WaitForFixedUpdate();

        public void Initialize(Rect bounds, int configuration, Vector2 entry, FractureSettings settings, int layoutSeed = 0)
        {
            if (Mathf.Min(bounds.width,bounds.height) < 2 * settings.minimumSectionSize)
                throw new ArgumentException("Room is too small for four minimum-size gravity sections.", nameof(bounds));
            Bounds = bounds;
            Configuration = configuration;
            Settings = settings;
            var random = new System.Random(layoutSeed);
            verticalFirst = random.Next(2) == 0;
            float Split(float length)
            {
                float margin = Mathf.Max(Mathf.Clamp(settings.minimumSectionFraction,0,.5f), settings.minimumSectionSize / length);
                return Mathf.Lerp(margin, 1f-margin, (float)random.NextDouble());
            }
            primary = Split(verticalFirst ? bounds.width : bounds.height);
            secondaryA = Split(verticalFirst ? bounds.height : bounds.width);
            secondaryB = Split(verticalFirst ? bounds.height : bounds.width);
            for (int i = 0; i < sections.Length; i++)
            {
                bool right = (i & 1) != 0, upper = (i & 2) != 0;
                float x = bounds.xMin + bounds.width * (verticalFirst ? primary : upper ? secondaryB : secondaryA);
                float y = bounds.yMin + bounds.height * (verticalFirst ? (right ? secondaryB : secondaryA) : primary);
                sections[i] = Rect.MinMaxRect(right ? x : bounds.xMin, upper ? y : bounds.yMin,
                    right ? bounds.xMax : x, upper ? bounds.yMax : y);
            }
            SetEntry(entry);
            if (!fields.Contains(this)) fields.Add(this);
        }

        // Owned by the room so restoring still completes after the boss dies or is paused.
        internal int BossPendingSection { get; private set; } = -1;
        internal Vector2Int BossPendingDirection { get; private set; }
        internal float BossRemainingDelay => BossPendingSection < 0 ? 0 : Mathf.Max(0, applyBossAt - Time.time);
        private float applyBossAt, nextBossTurn;
        private int restoreConfiguration;
        private GravityTurn bossTurn;
        private bool bossSequence, restoring;
        private Coroutine bossClock;

        public bool BeginBossTurns()
        {
            if (bossSequence || restoring) return false;
            restoreConfiguration = IsHorizon ? ConvergingConfiguration : Configuration;
            bossSequence = true;
            return true;
        }

        public bool RequestBossTurn(int section, GravityTurn turn)
        {
            var rotator = GravityRotator.Instance;
            if ((!bossSequence && !restoring) || section < 0 || section >= 4 || rotator == null ||
                Time.time < nextBossTurn || BossPendingSection >= 0 ||
                (rotator.PendingField == this && rotator.PendingSection == section)) return false;
            bossTurn = turn;
            BossPendingSection = section;
            BossPendingDirection = Axis(DirectionAt(Turn(Configuration, section, turn), section));
            applyBossAt = Time.time + rotator.SwitchDelay;
            nextBossTurn = applyBossAt + Mathf.Max(rotator.TurnCooldown, Settings.pulseInterval);
            rotator.NotifySectionRequest(this, section, BossPendingDirection);
            if (rotator.SwitchDelay <= 0) ApplyBossTurn(rotator);
            if (bossClock == null) bossClock = StartCoroutine(TickBossTurns());
            return true;
        }

        internal void YieldBossRequest(int section)
        {
            if (BossPendingSection == section) BossPendingSection = -1;
        }

        public void RestoreBossTurns()
        {
            if (!bossSequence) return;
            BossPendingSection = -1;
            bossSequence = false;
            restoring = true;
            if (bossClock == null && isActiveAndEnabled) bossClock = StartCoroutine(TickBossTurns());
        }

        private void ApplyBossTurn(GravityRotator rotator)
        {
            int section = BossPendingSection;
            BossPendingSection = -1;
            rotator.ApplySection(this, section, bossTurn);
        }

        private IEnumerator TickBossTurns()
        {
            do
            {
                yield return PhysicsTick;
                var rotator = GravityRotator.Instance;
                if (rotator == null) continue;
                if (BossPendingSection >= 0 && Time.time >= applyBossAt) ApplyBossTurn(rotator);
                if (!restoring || BossPendingSection >= 0 || Time.time < nextBossTurn) continue;
                if (Configuration == restoreConfiguration) { restoring = false; continue; }
                for (int section = 0; section < 4; section++)
                {
                    var desired = DirectionAt(restoreConfiguration, section);
                    if (DirectionAt(Configuration, section) == desired) continue;
                    var turn = DirectionAt(Turn(Configuration, section, GravityTurn.Left), section) == desired ? GravityTurn.Left :
                        DirectionAt(Turn(Configuration, section, GravityTurn.Right), section) == desired ? GravityTurn.Right : GravityTurn.Flip;
                    RequestBossTurn(section, turn);
                    break;
                }
            } while (bossSequence || restoring || BossPendingSection >= 0);
            bossClock = null;
        }

        public void SetEntry(Vector2 entry)
        {
            Entry = entry;
            Vector2 far = new Vector2(Mathf.Max(Mathf.Abs(entry.x - Bounds.xMin), Mathf.Abs(entry.x - Bounds.xMax)),
                Mathf.Max(Mathf.Abs(entry.y - Bounds.yMin), Mathf.Abs(entry.y - Bounds.yMax)));
            depthRadius = Mathf.Max(far.magnitude, 0.001f);
        }

        internal void ConfigureHorizon(bool horizon)
        {
            IsHorizon = horizon;
            if (!horizon) return;
            int baseline = 0;
            for (int i=0;i<sections.Length;i++)
            {
                Vector2 toCenter = Bounds.center-sections[i].center;
                var dir = Mathf.Abs(toCenter.x)>Mathf.Abs(toCenter.y)
                    ? (toCenter.x>0 ? GravityDirection.Right : GravityDirection.Left)
                    : (toCenter.y>0 ? GravityDirection.Up : GravityDirection.Down);
                baseline |= (int)dir << (2*i);
            }
            ConvergingConfiguration = baseline;
        }

        internal void SetInitialDirections(int configuration)
        {
            Configuration = IsHorizon ? ConvergingConfiguration : configuration;
            Array.Clear(revertAt,0,revertAt.Length);
        }

        private void OnDisable()
        {
            fields.Remove(this);
            if (bossClock != null) StopCoroutine(bossClock);
            if (bossSequence || restoring) Configuration = restoreConfiguration;
            bossClock = null;
            bossSequence = restoring = false;
            BossPendingSection = -1;
            nextBossTurn = 0;
            if (reverting != null) StopCoroutine(reverting);
            reverting = null;
            if (IsHorizon) SetInitialDirections(ConvergingConfiguration);
        }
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

        public static int Turn(int config, int section, bool clockwise) =>
            Turn(config, section, clockwise ? GravityTurn.Left : GravityTurn.Right);

        public static int Turn(int config, int section, GravityTurn move)
        {
            Vector2Int down = Axis(DirectionAt(config, section));
            var v = move == GravityTurn.Flip ? -down : move == GravityTurn.Left ?
                new Vector2Int(down.y, -down.x) : new Vector2Int(-down.y, down.x);
            GravityDirection d = v.x < 0 ? GravityDirection.Left : v.x > 0 ? GravityDirection.Right :
                v.y > 0 ? GravityDirection.Up : GravityDirection.Down;
            int shift = 2 * section;
            return (config & ~(3 << shift)) | ((int)d << shift);
        }

        public int SectionAt(Vector2 p, int previous = -1)
        {
            if (previous >= 0)
            {
                Rect r = sections[previous];
                float m = Settings.hysteresis;
                if (p.x >= r.xMin-m && p.x < r.xMax+m && p.y >= r.yMin-m && p.y < r.yMax+m) return previous;
            }
            if (verticalFirst)
            {
                int column = p.x >= sections[0].xMax ? 1 : 0;
                return column + (p.y >= sections[column].yMax ? 2 : 0);
            }
            int row = p.y >= sections[0].yMax ? 2 : 0;
            return row + (p.x >= sections[row].xMax ? 1 : 0);
        }

        public GravitySection GetSection(int index)
        {
            return new GravitySection(sections[index], DirectionAt(Configuration, index));
        }
        public float Depth01(Vector2 position) => Mathf.Clamp01(Vector2.Distance(Entry, position) / depthRadius);
        public float Strength(Vector2 position)
        {
            float peak = Mathf.Max(Settings.minStrength,Settings.maxStrength);
            var curve = IsHorizon ? Settings.horizonStrengthByDepth : Settings.strengthByDepth;
            if (IsHorizon) peak *= Mathf.Max(1f,Settings.horizonPeakMultiplier);
            return Mathf.Lerp(Settings.minStrength,peak,curve.Evaluate(Depth01(position)));
        }
        public Vector2 GetGravity(Vector2 position, int previous = -1) =>
            (Vector2)Axis(DirectionAt(Configuration, SectionAt(position, previous))) * Strength(position);
        public void Rotate(int section, bool clockwise) => Rotate(section, clockwise ? GravityTurn.Left : GravityTurn.Right);
        public void Rotate(int section, GravityTurn move)
        {
            Configuration = Turn(Configuration, section, move);
            if (IsHorizon)
            {
                bool changed = DirectionAt(Configuration,section) != DirectionAt(ConvergingConfiguration,section);
                float delay = GravityRotator.Instance != null ? GravityRotator.Instance.SwitchDelay : 0f;
                revertAt[section] = changed ? Time.time + Settings.horizonTurnDuration + delay : 0;
                if (changed && reverting == null) reverting = StartCoroutine(RevertTurns());
            }
            OnSectionGravityChanged?.Invoke(section, DirectionAt(Configuration, section));
        }

        public float ReturnPreview(int section)
        {
            if (!IsHorizon || revertAt[section] == 0) return 0;
            float warning = Mathf.Max(.45f,GravityRotator.Instance != null ? GravityRotator.Instance.SwitchDelay : 0f);
            return Mathf.Clamp01(1-(revertAt[section]-Time.time)/warning);
        }

        private IEnumerator RevertTurns()
        {
            bool pending;
            do
            {
                yield return PhysicsTick;
                pending = false;
                for (int i=0;i<4;i++)
                {
                    if (revertAt[i]==0) continue;
                    var rotator = GravityRotator.Instance;
                    if (restoring || BossPendingSection == i || Time.time<revertAt[i] || (rotator != null && rotator.PendingField==this && rotator.PendingSection==i))
                    { pending = true; continue; }
                    int shift = 2*i;
                    int mask = 3 << shift;
                    Configuration = (Configuration & ~mask) | (ConvergingConfiguration & mask);
                    revertAt[i] = 0;
                    OnSectionGravityChanged?.Invoke(i,DirectionAt(Configuration,i));
                }
            } while (pending);
            reverting = null;
        }
        internal void Enter(GravityBody body, int from, int to) => OnSectionEntered?.Invoke(body, from, to);

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (Settings == null || !Settings.showGizmos) return;
            var rotator = GravityRotator.Instance;
            if (rotator != null && rotator.PendingField == this)
            {
                Vector2 center = GetSection(rotator.PendingSection).Bounds.center;
                Vector2 tip = center + (Vector2)rotator.PendingDirection * 2f;
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(center, tip);
                UnityEditor.Handles.Label(tip, $"{rotator.PendingDirection} in {rotator.RemainingDelay:F2} s");
            }
            UnityEditor.Handles.Label(Bounds.min, $"{(verticalFirst ? "Vertical" : "Horizontal")} first   {primary:P0} / {secondaryA:P0} / {secondaryB:P0}");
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
