using System.Collections.Generic;
using UnityEngine;

public class EnemyChase : MonoBehaviour
{
    private RoomGrid grid;       // injected by BatBehaviour via Init
    private Transform player;    // injected by BatBehaviour via Init
    public float speed = 2.5f;
    private float repathInterval = 0.4f;
    public float bodyRadius = 0.3f;   // should roughly match half the collider size

    Rigidbody2D rb;
    List<Vector2Int> path;
    int waypointIndex;
    float repathTimer;
    Enemy enemy;

    // Receives the scene references from BatBehaviour (which gets them from the spawner).
    public void Init(RoomGrid roomGrid, Transform playerTransform)
    {
        grid = roomGrid;
        player = playerTransform;
    }

    // Runs once on creation; caches the components so we don't look them up every tick.
    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        enemy = GetComponent<Enemy>();   // finds BatBehaviour (or any Enemy subclass)
        repathTimer = Random.Range(repathInterval - 0.1f, repathInterval + 0.1f);
    }

    // Runs every physics tick; re-plans on a timer and moves along the current path.
    void FixedUpdate()
    {
        // While stunned, don't steer: let the knockback play out
        if (enemy.IsStunned) return;

        // knockback is over: drop leftover velocity so MovePosition fully controls the bat again
        rb.linearVelocity = Vector2.zero;

        // TODO 2: count the timer down, re-plan when it reaches zero
        repathTimer -= Time.fixedDeltaTime;
        if (repathTimer <= 0f)
        {
            Repath();
            repathTimer = repathInterval;
        }

        // TODO 3: follow the path
        if (path == null || waypointIndex >= path.Count) return;

        Vector2 target = grid.CellToWorld(path[waypointIndex]);
        Vector2 next = Vector2.MoveTowards(rb.position, target, speed * Time.fixedDeltaTime);
        Vector2 step = next - rb.position;
        next = rb.position + step.normalized * enemy.MotionGuard.ClearTravel(step.normalized,step.magnitude);
        rb.MovePosition(next);

        if (Vector2.Distance(next, target) < 0.05f)
            waypointIndex++;
    }


    // Asks the pathfinder for a route, then smooths it into fewer, straighter segments.
    void Repath()
    {
        Vector2Int start = grid.WorldToCell(transform.position);
        path = Pathfinder.FindPath(start, grid.WorldToCell(player.position), grid.FlyingNeighbors8, grid.SearchBounds);

        if (path != null)
            path = Pathfinder.Smooth(path, start, (a, b) => grid.HasClearLine(a, b, bodyRadius));

        waypointIndex = 0;
    }

    // Draws the current path and the waypoint we're heading for, visible in the Scene view.
    void OnDrawGizmos()
    {
        if (path == null) return;
        for (int i = 0; i < path.Count; i++)
        {
            Gizmos.color = i == waypointIndex ? Color.yellow : Color.cyan;
            Gizmos.DrawWireCube(grid.CellToWorld(path[i]), Vector3.one * 0.3f);
        }
    }
}
