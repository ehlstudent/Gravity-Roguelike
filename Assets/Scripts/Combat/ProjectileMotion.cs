using System.Collections.Generic;
using GravityRoguelike.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityRoguelike.Combat
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody2D))]
    public sealed class ProjectileMotion : MonoBehaviour
    {
        [SerializeField, Min(.01f)] private float decayDistance = 24f;
        [SerializeField, Range(0, 1)] private float minLaunchFactor = .1f;
        [SerializeField] private AnimationCurve decayCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [SerializeField, Min(0)] private float gravityInfluence = .35f;
        [SerializeField, Min(0)] private float terminalSpeed = 18f;
        [Tooltip("Maximum turn speed in degrees per second. Zero aligns instantly.")]
        [SerializeField, Min(0)] private float rotationSpeed = 720f;
        [SerializeField, Min(.01f)] private float maxLifetime = 6f;
        [SerializeField, Min(.01f)] private float maxDistance = 100f;
        [SerializeField, Min(0)] private float roomMargin = 10f;
        [SerializeField, Min(1)] private float maxDistanceFromPlayer = 100f;
        [SerializeField, Min(1)] private int maxPerOwner = 48;
#if UNITY_EDITOR
        [SerializeField] private bool showGizmos;
#endif
        private static readonly List<ProjectileMotion> live = new List<ProjectileMotion>();
        private Rigidbody2D body;
        private Transform owner, player;
        private Rect? launchRoom, room;
        private Vector2 launch, gravityVelocity, previous, launchVelocity;
        private float forwardAngle, distance, expires;
        private bool flying;
        private double lastPhysicsStep;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => live.Clear();

        internal void UseLegacySettings(float lifetime, float influence)
        {
            maxLifetime = lifetime;
            gravityInfluence = influence;
        }

        internal void Launch(Transform shooter, Transform playerTransform, Vector2 velocity, float spriteForwardAngle)
        {
            body = GetComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            owner = shooter;
            player = playerTransform;
            launch = launchVelocity = velocity;
            gravityVelocity = Vector2.zero;
            distance = 0f;
            previous = body.position;
            forwardAngle = spriteForwardAngle;
            expires = Time.time + maxLifetime;
            body.rotation = Heading(velocity);
            body.linearVelocity = velocity;

            var field = RoomGravityField.At(previous) ?? RoomGravityField.At(shooter.position);
            room = field != null ? field.Bounds : (Rect?)null;
            if (!room.HasValue)
            {
                var demo = FindAnyObjectByType<ProceduralGameplayDemo>();
                if (demo != null && demo.TryGetRoomBounds(shooter.position, out var bounds)) room = bounds;
            }
            launchRoom = room;
            if (room.HasValue)
            {
                Rect r = room.Value;
                room = Rect.MinMaxRect(r.xMin-roomMargin, r.yMin-roomMargin, r.xMax+roomMargin, r.yMax+roomMargin);
            }
            lastPhysicsStep = double.NegativeInfinity;
            if (Time.inFixedTimeStep) ApplyVelocity();
            if (flying) live.Remove(this);
            flying = true;
            live.Add(this);
            int count = 0;
            for (int i = live.Count-1; i >= 0; i--)
                if (live[i].owner == owner && ++count > maxPerOwner) live[i].Remove();
        }

        private float Heading(Vector2 velocity) => Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg - forwardAngle;

        private Vector2 Velocity(Vector2 position, float travelled, float dt, ref Vector2 gravity, out Vector2 aimed)
        {
            float t = Mathf.Clamp01(travelled / decayDistance);
            aimed = launch * Mathf.Lerp(1f, minLaunchFactor, decayCurve.Evaluate(t));
            var field = RoomGravityField.At(position);
            if (field == null) return aimed;
            Vector2 acceleration = field.GetGravity(position);
            float ratio = acceleration.magnitude / Mathf.Max(.01f, field.Settings.minStrength);
            float limit = terminalSpeed * (1f + (ratio - 1f) * field.Settings.terminalSpeedFactor);
            acceleration *= gravityInfluence;
            if (GravityRoguelike.World.Visuals.BlackHoleBackdrop.HasProjectilePull)
                acceleration += GravityRoguelike.World.Visuals.BlackHoleBackdrop.ProjectilePull(acceleration.magnitude);
            gravity = Vector2.ClampMagnitude(gravity + acceleration * dt, limit);
            return aimed + gravity;
        }

        // The hit script calls this first in FixedUpdate, then sweeps its collider along the resulting velocity.
        internal bool Step()
        {
            if (!flying) return false;
            Vector2 p = body.position;
            distance += Vector2.Distance(previous, p);
            previous = p;
            if (owner == null || Time.time >= expires || distance >= maxDistance ||
                (room.HasValue && !room.Value.Contains(p)) ||
                (player != null && ((Vector2)player.position-p).sqrMagnitude > maxDistanceFromPlayer * maxDistanceFromPlayer))
            {
                Remove();
                return false;
            }
            if (Time.fixedTimeAsDouble != lastPhysicsStep) ApplyVelocity();
            return true;
        }

        private void ApplyVelocity()
        {
            lastPhysicsStep = Time.fixedTimeAsDouble;
            Vector2 v = Velocity(body.position, distance, Time.fixedDeltaTime, ref gravityVelocity, out launchVelocity);
            body.linearVelocity = v;
            // The root also orients the swept collider, including while off-camera.
            if (v.sqrMagnitude > .000001f)
                body.rotation = rotationSpeed > 0 ? Mathf.MoveTowardsAngle(body.rotation, Heading(v), rotationSpeed * Time.fixedDeltaTime) : Heading(v);
        }

        internal void Bounce(Vector2 normal)
        {
            launch = Vector2.Reflect(launch, normal);
            launchVelocity = Vector2.Reflect(launchVelocity, normal);
            gravityVelocity = Vector2.Reflect(gravityVelocity, normal);
            body.linearVelocity = Vector2.Reflect(body.linearVelocity, normal);
            body.rotation = Heading(body.linearVelocity);
        }

        internal static void ClearRoom(Scene scene, Vector2? departingPosition = null)
        {
            for (int i = live.Count-1; i >= 0; i--)
            {
                var shot = live[i];
                if (shot.gameObject.scene == scene && (!departingPosition.HasValue || !shot.launchRoom.HasValue ||
                    shot.launchRoom.Value.Contains(departingPosition.Value))) shot.Remove();
            }
        }

        private void Remove()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDisable()
        {
            if (flying) live.Remove(this);
            flying = false;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (!showGizmos || !flying) return;
            Vector2 p = body.position, gravity = gravityVelocity;
            Gizmos.color = Color.cyan; Gizmos.DrawRay(p, launchVelocity * .2f);
            Gizmos.color = Color.yellow; Gizmos.DrawRay(p, gravity * .2f);
            Gizmos.color = Color.green; Gizmos.DrawRay(p, body.linearVelocity * .2f);
            UnityEditor.Handles.Label(p, $"{Mathf.Max(0,expires-Time.time):F1}s / {Mathf.Max(0,maxDistance-distance):F1} units left");
            float travelled = distance, dt = Time.fixedDeltaTime;
            Gizmos.color = Color.white;
            for (int i=0; i<20 && travelled<maxDistance && Time.time+i*dt<expires; i++)
            {
                Vector2 next = p + Velocity(p, travelled, dt, ref gravity, out _) * dt;
                if (room.HasValue && !room.Value.Contains(next)) break;
                Gizmos.DrawLine(p,next);
                travelled += Vector2.Distance(p,next);
                p = next;
            }
        }
#endif
    }
}
