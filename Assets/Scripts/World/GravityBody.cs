using System;
using UnityEngine;

namespace GravityRoguelike.World
{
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
        public float Acceleration => Field != null ? Strength * gravityInfluence : Physics2D.gravity.magnitude * rb.gravityScale;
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
            isPlayer = GetComponent<PlayerController2D>() != null;
        }
        private void OnDisable()
        {
            if (Field != null) rb.gravityScale = legacyScale;
            Field = null;
            Section = -1;
            lastDown = Vector2.zero;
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
                    if (previous >= 0 && Vector2.Dot(lastDown, Down) < -0.9f)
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
            if (Field != null && gravityInfluence > 0 && rb.bodyType == RigidbodyType2D.Dynamic && rb.simulated)
                rb.AddForce(Down * (Acceleration * rb.mass));
        }
    }
}
