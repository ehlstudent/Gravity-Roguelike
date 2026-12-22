using System;
using UnityEngine;

namespace GravityRoguelike.World
{
    // Both live physics and the route replay advance this once per physics tick.
    internal struct PlayerGravityAdjustment
    {
        private Vector2 target;
        private float startAngle, elapsed;
        public float Angle { get; private set; }
        public float Pull { get; private set; }
        public float Steer(float current, float desired) => Mathf.Lerp(current, desired, Pull);

        public void Step(Vector2 down, float duration, float dt)
        {
            float goal = Vector2.SignedAngle(Vector2.down, down);
            if (down != target)
            {
                elapsed = target == Vector2.zero ? duration : 0f;
                startAngle = Angle;
                target = down;
            }
            elapsed += dt;
            float progress = duration > 0f ? Mathf.Clamp01(elapsed / duration) : 1f;
            // Turn during the first half, then introduce the new pull during the second.
            Angle = Mathf.LerpAngle(startAngle, goal, Mathf.SmoothStep(0f, 1f, 2f * progress));
            Pull = Mathf.SmoothStep(0f, 1f, 2f * progress - 1f);
        }
    }

    [DefaultExecutionOrder(-500), DisallowMultipleComponent, RequireComponent(typeof(Rigidbody2D))]
    public sealed class GravityBody : MonoBehaviour
    {
        [Min(0)] public float gravityInfluence = 1f;
        private Rigidbody2D rb;
        private float legacyScale;
        private Vector2 lastDown;
        public RoomGravityField Field { get; private set; }
        public int Section { get; private set; } = -1;
        public Vector2 Down { get; private set; } = Vector2.down;
        public float Strength { get; private set; }
        private float FullAcceleration => Field != null ? Strength * gravityInfluence : Physics2D.gravity.magnitude * rb.gravityScale;
        public float Acceleration => FullAcceleration * (isPlayer ? adjustment.Pull : 1f);
        private PlayerGravityAdjustment adjustment;
        internal PlayerGravityAdjustment Adjustment => adjustment;
        private PlayerController2D movement;
        public float StrengthRatio => Field == null ? 1 : Strength / Mathf.Max(0.01f, Field.Settings.minStrength);
        public float JumpFactor => Field != null && Field.Settings.compensateJump ? Mathf.Sqrt(StrengthRatio) : 1f;
        public float TerminalFactor => Field == null ? 1 : 1 + (StrengthRatio - 1) * Field.Settings.terminalSpeedFactor;
        public float KnockbackFactor => Field == null ? 1 : Field.Settings.knockbackMultiplier;
        public float RoomDepth01 { get; private set; }
        public event Action<float> DepthChanged;
        public event Action<Vector2Int> DirectionChanged;
        private float publishedDepth = -1, nextPublish;
        private bool isPlayer;

        public static GravityBody Attach(Rigidbody2D rb)
        {
            if (rb.TryGetComponent(out GravityBody existing)) return existing;
            var body = rb.gameObject.AddComponent<GravityBody>();
            body.gravityInfluence = rb.gravityScale;
            return body;
        }
        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            legacyScale = rb.gravityScale;
            isPlayer = TryGetComponent(out movement);
        }
        private void OnDisable()
        {
            if (Field != null) rb.gravityScale = legacyScale;
            Field = null;
            Section = -1;
            lastDown = Vector2.zero;
            adjustment = default;
        }
        public void Sample()
        {
            Vector2 p = rb.position;
            var field = RoomGravityField.At(p);
            bool newRoom = field != Field;
            int previous = newRoom ? -1 : Section;
            if (newRoom && Field == null) legacyScale = rb.gravityScale;
            if (newRoom && field == null) rb.gravityScale = legacyScale;
            Field = field;
            if (field != null)
            {
                if (newRoom && isPlayer) field.SetEntry(p);
                rb.gravityScale = 0;
                Section = field.SectionAt(p, previous);
                Down = RoomGravityField.Axis(RoomGravityField.DirectionAt(field.Configuration, Section));
                Strength = field.Strength(p);
                RoomDepth01 = field.Depth01(p);
                if (previous != Section)
                {
                    if (previous >= 0 && (!isPlayer || movement.GravityAdjustmentTime <= 0f) && Vector2.Dot(lastDown, Down) < -0.9f)
                        rb.linearVelocity -= lastDown * (Vector2.Dot(rb.linearVelocity, lastDown) * field.Settings.opposingBorderDamping);
                    field.Enter(this, previous, Section);
                }
            }
            else
            {
                Section = -1;
                Down = Physics2D.gravity.normalized;
                Strength = Physics2D.gravity.magnitude;
                RoomDepth01 = 0;
            }
            if (Down != lastDown)
            {
                lastDown = Down;
                DirectionChanged?.Invoke(Vector2Int.RoundToInt(Down));
            }
            if (isPlayer && (newRoom || (Time.time >= nextPublish && Mathf.Abs(RoomDepth01 - publishedDepth) >= 0.005f)))
            {
                publishedDepth = RoomDepth01;
                nextPublish = Time.time + 0.1f;
                DepthChanged?.Invoke(RoomDepth01);
            }
        }
        private void FixedUpdate()
        {
            Sample();
            if (isPlayer) adjustment.Step(Down, movement.GravityAdjustmentTime, Time.fixedDeltaTime);
            if (Field != null && gravityInfluence > 0 && rb.bodyType == RigidbodyType2D.Dynamic && rb.simulated)
                rb.AddForce(Down * (Acceleration * rb.mass));
            else if (isPlayer && Field == null && adjustment.Pull < 1f)
                // Box2D supplies full global gravity here. Cancel just the portion still ramping in.
                rb.AddForce(Physics2D.gravity * (rb.gravityScale * rb.mass * (adjustment.Pull - 1f)));
        }
    }
}
