using UnityEngine;
using GravityRoguelike.Combat;

// Runs independently of the AI, which can be disabled during a hit or attack.
[DisallowMultipleComponent, DefaultExecutionOrder(200)]
public sealed class EmbeddedRescue : MonoBehaviour
{
    [SerializeField, Min(.01f)] private float maxKnockbackSpeed = 24f;
    [SerializeField, Min(.01f)] private float maxKnockbackDistance = 3f;
    [SerializeField, Min(.02f)] private float rescueDelay = .3f;
    [SerializeField, Min(1)] private int probeEverySteps = 3;
    private readonly Collider2D[] overlaps = new Collider2D[8];
    private readonly RaycastHit2D[] hits = new RaycastHit2D[8];
    private Rigidbody2D rb;
    private Collider2D shape;
    private Enemy owner;
    private Health health;
    private RoomGrid grid;
    private RectInt? bounds;
    private ContactFilter2D walls;
    private Vector2 lastValid, spawn, pushAxis, pushStart;
    private float embeddedSince = -1, lastRescue = float.NegativeInfinity;
    private int steps, retries;
    private bool hasValid, limiting;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        spawn = rb.position;
        shape = GetComponent<Collider2D>();
        health = GetComponent<Health>();
        owner = GetComponent<Enemy>();
        walls.SetLayerMask(LayerMask.GetMask("Ground"));
        walls.useTriggers = false;
        if (rb.bodyType == RigidbodyType2D.Dynamic)
        {
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        }
    }

    internal void Bind(RoomGrid room)
    {
        if (rb == null) Awake();
        grid = room;
        bounds = room != null ? room.ActiveRoom : null;
        if (room != null && room.solid != null) walls.SetLayerMask(1 << room.solid.gameObject.layer);
        spawn = rb.position;
        hasValid = Valid();
        lastValid = spawn;
    }

    internal void Impulse(Vector2 impulse, bool replace)
    {
        if (rb.bodyType != RigidbodyType2D.Dynamic || !rb.simulated) return;
        pushStart = rb.position;
        pushAxis = impulse.normalized;
        Vector2 velocity = (replace ? Vector2.zero : rb.linearVelocity) + impulse / rb.mass;
        rb.linearVelocity = Vector2.ClampMagnitude(velocity,maxKnockbackSpeed);
        limiting = true;
        LimitPush();
    }

    internal float ClearTravel(Vector2 axis,float distance)
    {
        if (!shape || !shape.enabled || distance <= 0) return distance;
        float skin = Physics2D.defaultContactOffset;
        int count = shape.Cast(axis,walls,hits,distance+skin);
        for (int i=0;i<count;i++)
            if (Vector2.Dot(hits[i].normal,axis)<-.01f)
                distance = Mathf.Min(distance,Mathf.Max(0,hits[i].distance-skin));
        return distance;
    }

    private void LimitPush()
    {
        float forward = Vector2.Dot(rb.linearVelocity,pushAxis);
        if (forward <= 0) { limiting = false; return; }
        float remaining = Mathf.Max(0,maxKnockbackDistance-Vector2.Dot(rb.position-pushStart,pushAxis));
        float allowed = ClearTravel(pushAxis,Mathf.Min(remaining,forward*Time.fixedDeltaTime))/Time.fixedDeltaTime;
        if (allowed < forward) rb.linearVelocity -= pushAxis*(forward-allowed);
        if (allowed <= 0) limiting = false;
    }

    private bool Inside => !bounds.HasValue || bounds.Value.Contains(grid.WorldToCell(shape.bounds.center));

    private bool Embedded(out Vector2 separation)
    {
        separation = Vector2.zero;
        int count = shape.Overlap(walls,overlaps);
        for (int i=0;i<count;i++)
        {
            var gap = shape.Distance(overlaps[i]);
            if (!gap.isValid || gap.distance >= -Physics2D.defaultContactOffset) continue;
            Vector2 correction = gap.normal * gap.distance;
            if (correction.sqrMagnitude > separation.sqrMagnitude) separation = correction;
        }
        return separation != Vector2.zero;
    }

    // A composite made from outlines may report no overlap deep inside a solid tile.
    private bool Valid() => shape && shape.enabled && Inside &&
        (grid == null || grid.solid == null || !grid.IsSolid(grid.WorldToCell(shape.bounds.center))) &&
        !Embedded(out _);
    private void Place(Vector2 at)
    {
        rb.position = at;
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0;
        Physics2D.SyncTransforms();
    }

    private void FixedUpdate()
    {
        if (!shape || !shape.enabled || !rb.simulated || health.IsDead) return;
        // A boss launch sweeps its own kinematic trigger. Resume probing on landing.
        if (shape.isTrigger && rb.bodyType == RigidbodyType2D.Kinematic)
        {
            embeddedSince = -1;
            limiting = false;
            return;
        }
        if (limiting)
        {
            LimitPush();
            if (!owner.IsStunned && owner.enabled) limiting = false;
        }
        if (++steps < probeEverySteps) return;
        steps = 0;
        if (Valid())
        {
            lastValid = rb.position;
            hasValid = true;
            embeddedSince = -1;
            return;
        }
        if (embeddedSince < 0) embeddedSince = Time.fixedTime;
        if (Time.fixedTime-embeddedSince < rescueDelay) return;
        embeddedSince = -1;
        limiting = false;
        retries = Time.fixedTime-lastRescue < 2f ? retries+1 : 1;
        lastRescue = Time.fixedTime;
        for (int i=0;i<4 && Inside && Embedded(out var correction);i++)
            Place(rb.position+correction+correction.normalized*Physics2D.defaultContactOffset);
        if (!Valid() && hasValid) Place(lastValid);
        if (!Valid() || retries >= 3)
        {
            Place(spawn);
            if ((!Valid() || retries >= 3) && owner.RetireFromRoom())
            {
#if UNITY_EDITOR
                Debug.LogWarning($"Removed {name} from the room quota after repeated or unsuccessful wall recovery.", this);
#endif
                return;
            }
            if (!Valid() && bounds.HasValue)
                foreach (var cell in bounds.Value.allPositionsWithin)
                {
                    if (grid.IsSolid(cell)) continue;
                    Place(grid.CellToWorld(cell));
                    if (Valid()) break;
                }
        }
#if UNITY_EDITOR
        Debug.LogWarning($"Recovered {name} after sustained terrain overlap or leaving its room.",this);
#endif
    }

    private void OnDisable() { embeddedSince = -1; limiting = false; }
}
