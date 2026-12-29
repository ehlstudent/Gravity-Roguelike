using System.Collections.Generic;
using UnityEngine;
using GravityRoguelike.Combat;   // for DamageInfo

[RequireComponent(typeof(Rigidbody2D))]
public class WalkerEnemy : Enemy
{
    // The two behaviours of the walker.
    private enum State { Patrolling, Chasing }

    [SerializeField] private float walkSpeed = 2f;
    [SerializeField] private float maxFallSpeed = 12f;   // cap, prevents tunnelling through the ground
    [SerializeField] private float aggroRadius = 6f;     // start chasing inside this distance
    [SerializeField] private float loseRadius = 10f;     // give up outside this (larger, so it doesn't flicker)
    [SerializeField] private float bodyRadius = 0.4f;    // used for the line-of-sight check
    [SerializeField] private float repathInterval = 0.3f;
    [SerializeField] private float giveUpCooldown = 2f;  // pause before it may notice the player again
    [SerializeField] private float jumpHeightInCells = 1.5f;   // a little more than one cell, so it clears the edge
    private bool jumpRequested;                                // set by the chase logic, used once in ComputeVelocity

    private State state = State.Patrolling;
    private int patrolSign = 1;                // +1 or -1: patrol direction along the ground
    private List<Vector2Int> path;             // remaining waypoints while chasing
    private float nextRepathTime;
    private float noAggroUntil;                // time until which the walker ignores the player
    [SerializeField] private float chaseSpeed = 4f;   // speed while chasing (patrol keeps using walkSpeed)
    [SerializeField] private float chaseAcceleration = 4f;   // speed gained per second (2 -> 4 takes ~0.5 s)
    private bool useBossFootprint;
    internal float BossWalkSpeed => walkSpeed;
    internal void ConfigureBossMovement(float speedFactor, float sizeFactor)
    {
        useBossFootprint = true;
        walkSpeed *= speedFactor;
        chaseSpeed *= speedFactor;
        bodyRadius *= sizeFactor;
        stunDuration = 0f;
        ResumeBossChase();
    }
    internal void ResumeBossChase()
    {
        jumpRequested = false;
        StartChasing();
    }
    private float currentSpeed;                              // the speed we are really using right now
    [SerializeField] private float yieldCooldown = 0.1f;   // pause between yield decisions, stops tick-by-tick flipping
    private float noYieldUntil;                          // Time.time until which this walker won't flip again
    private Collider2D bodyCollider;
    private readonly List<RaycastHit2D> wallHits = new List<RaycastHit2D>(8);
    private const float WallSkin = 0.02f;

    // Extends the Enemy setup (Health subscription, rb), then stops the body from tumbling.
    protected override void Awake()
    {
        base.Awake();                 // must come first: caches rb and subscribes to Health
        rb.freezeRotation = true;     // rb now comes from Enemy
        bodyCollider = GetComponent<Collider2D>();
    }

    // Each physics tick: decide how fast to walk along the ground, then build the velocity.
    private void FixedUpdate()
    {
        if (IsStunned || roomGrid == null || roomGrid.solid == null || player == null) return;
        Vector2Int g = Vector2Int.RoundToInt(localGravity.Down);
        Vector2 gravityDir = new Vector2(g.x, g.y);
        Vector2 tangent = new Vector2(-g.y, g.x);   // along the ground, works for all four gravities
        // Slime pivots are at their feet. Use the body centre so contact rounding
        // cannot classify a grounded slime as being inside the floor tile.
        Vector2Int cell = roomGrid.WorldToCell(bodyCollider != null ? (Vector2)bodyCollider.bounds.center : rb.position);

        if (useBossFootprint)
        {
            Vector2 half = bodyCollider.bounds.extents;
            float depth = Mathf.Abs(gravityDir.x)*half.x + Mathf.Abs(gravityDir.y)*half.y;
            cell = roomGrid.WorldToCell((Vector2)bodyCollider.bounds.center + gravityDir*(depth-WallSkin));
        }

        float tangentSpeed = state == State.Patrolling
            ? PatrolSpeed(cell, g)
            : ChaseSpeed(cell, g, tangent);

        tangentSpeed = LimitSpeedAtWall(tangent, tangentSpeed);
        rb.linearVelocity = ComputeVelocity(gravityDir, tangent, tangentSpeed);
    }

    // Test the actual body, rather than only its grid cell. This stops wide slimes
    // from repeatedly being driven into a wall and pushed back by the solver.
    private float LimitSpeedAtWall(Vector2 tangent, float speed)
    {
        if (bodyCollider == null || Mathf.Approximately(speed, 0f)) return speed;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(1 << roomGrid.solid.gameObject.layer);
        Vector2 direction = tangent * Mathf.Sign(speed);
        float distance = Mathf.Abs(speed) * Time.fixedDeltaTime + WallSkin;
        wallHits.Clear();
        bodyCollider.Cast(direction, filter, wallHits, distance);
        foreach (RaycastHit2D hit in wallHits)
        {
            // Ignore floor contacts and other objects sharing the terrain layer.
            if (hit.collider.GetComponentInParent<UnityEngine.Tilemaps.Tilemap>() != roomGrid.solid
                || Vector2.Dot(hit.normal, -direction) < 0.7f) continue;
            speed = Mathf.Sign(speed) * Mathf.Min(Mathf.Abs(speed),
                Mathf.Max(0f, hit.distance - WallSkin) / Time.fixedDeltaTime);
        }
        return speed;
    }

    // Keeps the physics-driven fall speed and adds walking speed along the ground.
    // A requested jump replaces the fall speed with an upward speed, once.
    private Vector2 ComputeVelocity(Vector2 gravityDir, Vector2 tangent, float tangentSpeed)
    {
        float fallSpeed = Vector2.Dot(rb.linearVelocity, gravityDir);

        if (jumpRequested)
        {
            fallSpeed = -JumpSpeed();   // negative along gravity = upwards
            jumpRequested = false;
        }

        fallSpeed = Mathf.Min(fallSpeed, maxFallSpeed * localGravity.TerminalFactor);
        return gravityDir * fallSpeed + tangent * tangentSpeed;
    }

    // Patrol logic: switch to chasing if the player is close, otherwise walk and turn at edges.
    private float PatrolSpeed(Vector2Int cell, Vector2Int g)
    {
        if (CanNoticePlayer(cell))
        {
            StartChasing();
            return 0f;
        }

        if (!roomGrid.IsStandable(cell)) return 0f;   // in the air: just fall

        if (!TurnIfAtEdge(cell, g)) return 0f;
        return patrolSign * walkSpeed;
    }

    // Reverses direction at walls and ledges, once the walker reached the middle of its cell.
    private bool TurnIfAtEdge(Vector2Int cell, Vector2Int g)
    {
        Vector2Int tangent = new Vector2Int(-g.y, g.x);
        Vector2Int next = cell + tangent * patrolSign;

        // On a one-cell island neither direction is safe. Stay still instead of
        // crossing the centre and reversing direction every physics tick.
        bool canContinue = roomGrid.IsStandable(next);
        bool canReverse = roomGrid.IsStandable(cell - tangent * patrolSign);
        if (!canContinue && !canReverse) return false;

        Vector2 offset = rb.position - roomGrid.CellToWorld(cell);
        float progress = Vector2.Dot(offset, new Vector2(tangent.x, tangent.y) * patrolSign);

        if (progress >= 0f && !canContinue)
            patrolSign = -patrolSign;
        return true;
    }

    // True if the player is close, visible, and the walker is not in its "gave up" pause.
    private bool CanNoticePlayer(Vector2Int cell)
    {
        if (Time.time < noAggroUntil) return false;

        float dist = Vector2.Distance(rb.position, player.position);
        if (dist > aggroRadius) return false;

        Vector2Int playerCell = roomGrid.WorldToCell(player.position);
        return roomGrid.HasClearLine(cell, playerCell, bodyRadius);
    }

    // Chase logic: ramp up speed, re-plan while on the ground, jump when the path says so,
    // and steer towards the next waypoint.
    private float ChaseSpeed(Vector2Int cell, Vector2Int g, Vector2 tangent)
    {
        if (!useBossFootprint && Vector2.Distance(rb.position, player.position) > loseRadius)
        {
            StopChasing("player out of range", false);
            return 0f;
        }

        // Ramp-up: accelerate from patrol speed to full chase speed.
        currentSpeed = Mathf.MoveTowards(currentSpeed, chaseSpeed, chaseAcceleration * Time.fixedDeltaTime);

        bool grounded = roomGrid.IsStandable(cell);

        // Re-plan only while standing (or when there is no path yet). Re-planning in mid-jump
        // would pull the walker back towards the cell below it.
        if (Time.time >= nextRepathTime && (grounded || path == null))
        {
            Repath(cell);
            nextRepathTime = Time.time + repathInterval;

            if (path == null)
            {
                if (!useBossFootprint) StopChasing("no path to player", true);
                return 0f;
            }
        }

        if (path == null) return 0f;

        // Drop waypoints we already reached.
        while (path.Count > 0 && path[0] == cell) path.RemoveAt(0);
        if (path.Count == 0) return 0f;

        // Jump: only from a standing position, otherwise it would fire again while rising.
        float verticalSpeed = Vector2.Dot(rb.linearVelocity, new Vector2(g.x, g.y));
        bool resting = Mathf.Abs(verticalSpeed) < 0.5f;
        if (grounded && resting && IsJumpStep(cell, path[0], g)) jumpRequested = true;

        Vector2 aim = roomGrid.CellToWorld(path[0]);

        // Stepping sideways off a ledge: aim a bit past the cell centre so the body clears the edge.
        if (!roomGrid.IsStandable(path[0]) && path[0] != cell + g)
        {
            float side = Mathf.Sign(Vector2.Dot(aim - rb.position, tangent));
            aim += tangent * side * 0.3f;
        }

        float offset = Vector2.Dot(aim - rb.position, tangent);
        if (Mathf.Abs(offset) < 0.05f) return 0f;

        // Proportional speed, capped at the current (ramping) speed.
        return Mathf.Clamp(offset / Time.fixedDeltaTime, -currentSpeed, currentSpeed);
    }

    // Plans a walking path to the ground cell below the player (null if there is none).
    private void Repath(Vector2Int cell)
    {
        Vector2Int playerCell = roomGrid.WorldToCell(player.position);
        if (!roomGrid.TryFindGround(playerCell, out Vector2Int goal))
        {
            if (!useBossFootprint) { path = null; return; }
            goal = playerCell;
        }
        path = useBossFootprint ? Pathfinder.FindPath(cell, goal, BossNeighbors, roomGrid.SearchBounds, allowPartial: true) :
            Pathfinder.FindPath(cell, goal, roomGrid.WalkingNeighbors, roomGrid.SearchBounds);
    }

    private IEnumerable<Vector2Int> BossNeighbors(Vector2Int cell)
    {
        foreach (var next in roomGrid.WalkingNeighbors(cell))
        {
            Vector2 down = roomGrid.GravityAt(next);
            var box = (BoxCollider2D)bodyCollider;
            Vector2 size = Vector2.Scale(box.size,transform.lossyScale);
            Vector2 worldSize = down.x == 0 ? size : new Vector2(size.y,size.x);
            Vector2 center = roomGrid.CellToWorld(next) - down*(size.y*.5f-.5f+.05f);
            if (VoidBatBoss.Fits(roomGrid,roomGrid.SearchBounds,center,worldSize)) yield return next;
        }
    }

    // Switches from patrolling to chasing and resets the chase bookkeeping.
    private void StartChasing()
    {
        state = State.Chasing;
        currentSpeed = walkSpeed;   // the ramp-up starts from the patrol speed
        path = null;
        nextRepathTime = 0f;        // plan immediately
    }

    // Keeps loseRadius larger than aggroRadius, whatever is typed in the Inspector.
    private void OnValidate()
    {
        loseRadius = Mathf.Max(loseRadius, aggroRadius + 1f);
    }

    // Shows both ranges in the Scene view when the walker is selected.
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, aggroRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, loseRadius);
    }

    // Returns to patrolling. The cooldown is only used when there is no path, so that
    // going out of range doesn't block the walker from noticing the player again.
    private void StopChasing(string reason, bool useCooldown)
    {
        state = State.Patrolling;
        path = null;
        if (useCooldown) noAggroUntil = Time.time + giveUpCooldown;
    }

    // Launch speed needed to reach the wanted jump height: v = sqrt(2 * a * h).
    private float JumpSpeed()
    {
        float cellSize = roomGrid.solid.cellSize.y;
        float accel = localGravity.Acceleration;   // same gravity the player feels
        return Mathf.Sqrt(2f * accel / localGravity.StrengthRatio * jumpHeightInCells * cellSize) * localGravity.JumpFactor;
    }

    // True if 'target' is the cell diagonally up and over from 'cell' (one step up, one to the side).
    private bool IsJumpStep(Vector2Int cell, Vector2Int target, Vector2Int g)
    {
        Vector2Int d = target - cell;
        Vector2Int tangent = new Vector2Int(-g.y, g.x);
        return d == tangent - g || d == -tangent - g;
    }

    // Called by Enemy when Health reports a hit: start chasing and drop momentum.
    protected override void OnDamaged(DamageInfo info)
    {
        jumpRequested = false;   // a jump queued before the hit must not fire after the stun

        if (state == State.Patrolling)
            StartChasing();
        else
        {
            currentSpeed = walkSpeed;   // already chasing: lose the built-up speed
            nextRepathTime = 0f;        // re-plan from the new position once we can
        }
    }

    // Walker: needs solid ground under its feet.
    public override bool CanSpawnAt(RoomGrid grid, Vector2Int cell) => 
        grid.IsStandable(cell);

    // Keeps the contact damage from Enemy, then lets this walker yield to another walker.
    protected override void OnCollisionStay2D(Collision2D col)
    {
        base.OnCollisionStay2D(col);   // Enemy's logic: hurt the player on contact
        YieldToOtherWalker(col);
    }

    // If we bump into a patrolling walker coming the other way, we flip a coin to turn around.
    // Whoever flips first resolves it; if both flip in the same tick, they retry after the cooldown.
    private void YieldToOtherWalker(Collision2D col)
    {
        WalkerEnemy other = col.collider.GetComponentInParent<WalkerEnemy>();
        if (other == null || other == this) return;

        // Only patrolling walkers resolve this; a chasing walker keeps steering to the player.
        if (state != State.Patrolling || other.state != State.Patrolling) return;

        // Same direction: they are already walking together, nothing to fix.
        if (patrolSign == other.patrolSign) return;

        // Still in the pause after our last decision: wait before deciding again.
        if (Time.time < noYieldUntil) return;
        noYieldUntil = Time.time + yieldCooldown;

        // 50 % chance to be the one who turns around.
        if (Random.value < 0.5f)
            patrolSign = -patrolSign;
    }
}
