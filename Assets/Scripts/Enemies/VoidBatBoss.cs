using System.Collections.Generic;
using GravityRoguelike.Combat;
using GravityRoguelike.UI;
using UnityEngine;

/// <summary>Room-bound flying boss. Reuses the enemy pathfinder and shared damage/projectile system.</summary>
[RequireComponent(typeof(BoxCollider2D), typeof(SpriteRenderer))]
public class VoidBatBoss : Enemy
{
    public enum Phase { Dormant, Approach, WarnShot, WarnDash, Dash, Recover, Dead }
    [SerializeField] private BatProjectile projectilePrefab;
    [SerializeField] private Sprite[] flightFrames;
    [SerializeField, Min(.1f)] private float flightSpeed = 3.5f;
    [SerializeField, Min(.1f)] private float dashSpeed = 10f;
    [SerializeField, Min(.1f)] private float warningDuration = 1.1f;
    [SerializeField, Min(.1f)] private float recoveryDuration = 3f;
    [SerializeField, Min(.1f)] private float attackRange = 7f;
    public Phase CurrentPhase { get; private set; }
    public Health BossHealth => health;
    public bool EncounterActive => CurrentPhase != Phase.Dormant && CurrentPhase != Phase.Dead;
    public RectInt RoomBounds { get; private set; }
    public Vector2 BodySize => Vector2.Scale(GetComponent<BoxCollider2D>().size,
        new Vector2(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y)));

    private BoxCollider2D body;
    private SpriteRenderer visual;
    private LineRenderer warning;
    private float timer, repathAt;
    private Vector2 aim;
    private List<Vector2Int> path;
    private int waypoint;
    private readonly List<BatProjectile> shots = new List<BatProjectile>();
    private int GroundMask => 1 << roomGrid.solid.gameObject.layer;

    protected override void Awake()
    {
        base.Awake();
        body = GetComponent<BoxCollider2D>();
        visual = GetComponent<SpriteRenderer>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0;
        body.isTrigger = true; // No player pushing; dash contact is handled explicitly.
        warning = GetComponent<LineRenderer>();
        if (warning != null) warning.enabled = false;
    }

    public void Configure(RoomGrid grid, Transform target, RectInt bounds)
    {
        RoomBounds = bounds;
        Init(grid, target);
        CurrentPhase = Phase.Dormant;
        body.enabled = false;
        health.enabled = false;
    }

    public void ActivateEncounter()
    {
        if (CurrentPhase != Phase.Dormant || player == null || roomGrid == null) return;
        health.enabled = true;
        body.enabled = true;
        Enter(Phase.Approach, 1.5f);
    }

    public static bool Fits(RoomGrid grid, RectInt bounds, Vector2 center, Vector2 size)
    {
        var half = size * .5f + Vector2.one * .03f;
        if (!bounds.Contains(grid.WorldToCell(center - half)) || !bounds.Contains(grid.WorldToCell(center + half))) return false;
        return Physics2D.OverlapBox(center, size + Vector2.one * .06f, 0, 1 << grid.solid.gameObject.layer) == null;
    }

    private IEnumerable<Vector2Int> Neighbors(Vector2Int cell)
    {
        foreach (var next in roomGrid.FlyingNeighbors8(cell))
            if (RoomBounds.Contains(next) && Fits(roomGrid, RoomBounds, roomGrid.CellToWorld(next), BodySize)
                && !Physics2D.BoxCast(roomGrid.CellToWorld(cell), BodySize, 0,
                    roomGrid.CellToWorld(next) - roomGrid.CellToWorld(cell),
                    Vector2.Distance(roomGrid.CellToWorld(cell), roomGrid.CellToWorld(next)), GroundMask))
                yield return next;
    }

    private void FixedUpdate()
    {
        if (!EncounterActive || player == null || !player.gameObject.activeInHierarchy || FrontEndMenu.BlocksGameplay) return;
        timer -= Time.fixedDeltaTime;
        var target = player.GetComponent<Collider2D>();
        Vector2 center = target != null ? (Vector2)target.bounds.center : (Vector2)player.position;
        visual.flipX = center.x < rb.position.x;
        switch (CurrentPhase)
        {
            case Phase.Approach:
                Follow(center);
                if (timer <= 0 && Vector2.Distance(rb.position, center) <= attackRange && !Physics2D.Linecast(rb.position, center, GroundMask))
                {
                    aim = (center - rb.position).normalized;
                    if (aim == Vector2.zero) aim = Vector2.right;
                    Enter(Phase.WarnShot, warningDuration);
                }
                break;
            case Phase.WarnShot:
                if (timer <= 0)
                {
                    FireFan();
                    aim = (center - rb.position).normalized;
                    if (aim == Vector2.zero) aim = Vector2.right;
                    Enter(Phase.WarnDash, warningDuration);
                }
                break;
            case Phase.WarnDash:
                if (timer <= 0) Enter(Phase.Dash, .65f);
                break;
            case Phase.Dash:
                if (!Move(aim * dashSpeed * Time.fixedDeltaTime) || timer <= 0) Enter(Phase.Recover, recoveryDuration);
                break;
            case Phase.Recover:
                // Settle toward the current floor, so melee characters get an attack window.
                Move(Physics2D.gravity.normalized * 4f * Time.fixedDeltaTime);
                if (timer <= 0) Enter(Phase.Approach, health.CurrentHealth <= health.MaxHealth / 2 ? .6f : 1.5f);
                break;
        }
    }

    private void Follow(Vector2 center)
    {
        if (Vector2.Distance(rb.position, center) < 2f) return;
        if (Time.time >= repathAt)
        {
            repathAt = Time.time + .6f;
            // Closest body-safe cell, even when the player's feet sit near a tile edge.
            Vector2Int desired = roomGrid.WorldToCell(center);
            Vector2Int best = roomGrid.WorldToCell(rb.position);
            float distance = float.PositiveInfinity;
            for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++)
            {
                var cell = desired + new Vector2Int(x, y);
                Vector2 world = roomGrid.CellToWorld(cell);
                if (!Fits(roomGrid, RoomBounds, world, BodySize)) continue;
                float d = (world - center).sqrMagnitude;
                if (d < distance) { best = cell; distance = d; }
            }
            path = Pathfinder.FindPath(roomGrid.WorldToCell(rb.position), best, Neighbors);
            waypoint = 0;
        }
        if (path == null || waypoint >= path.Count) return;
        Vector2 goal = roomGrid.CellToWorld(path[waypoint]);
        Vector2 delta = Vector2.ClampMagnitude(goal - rb.position, flightSpeed * Time.fixedDeltaTime);
        if (!Move(delta)) { repathAt = 0; path = null; }
        else if (Vector2.Distance(rb.position + delta, goal) < .1f) waypoint++;
    }

    private bool Move(Vector2 delta)
    {
        if (delta.sqrMagnitude < .000001f) return false;
        var hit = Physics2D.BoxCast(rb.position, BodySize, 0, delta.normalized, delta.magnitude + .04f, GroundMask);
        if (hit) delta = delta.normalized * Mathf.Max(0, hit.distance - .04f);
        if (!Fits(roomGrid, RoomBounds, rb.position + delta, BodySize)) return false;
        rb.MovePosition(rb.position + delta);
        return !hit;
    }

    private void FireFan()
    {
        if (projectilePrefab == null) return;
        shots.RemoveAll(s => s == null);
        for (int i = -1; i <= 1; i++)
        {
            var shot = Instantiate(projectilePrefab, rb.position, Quaternion.identity);
            shot.Launch(transform, Quaternion.Euler(0, 0, i * 18f) * aim);
            shots.Add(shot);
        }
    }

    private void Enter(Phase phase, float duration)
    {
        CurrentPhase = phase;
        timer = duration;
        rb.linearVelocity = Vector2.zero;
        if (warning != null) warning.enabled = phase == Phase.WarnShot || phase == Phase.WarnDash;
    }

    private void Update()
    {
        if (Time.timeScale <= 0 || FrontEndMenu.BlocksGameplay) return;
        if (flightFrames != null && flightFrames.Length > 0)
            visual.sprite = flightFrames[(int)(Time.time * 12) % flightFrames.Length];
        visual.color = CurrentPhase == Phase.WarnDash ? new Color(1, .35f, .35f)
            : CurrentPhase == Phase.WarnShot ? new Color(1, .8f, .3f)
            : CurrentPhase == Phase.Recover ? new Color(.65f, 1, 1) : new Color(.85f, .55f, 1);
        if (warning != null && warning.enabled)
        {
            warning.SetPosition(0, rb.position);
            var hit = Physics2D.Raycast(rb.position, aim, attackRange, GroundMask);
            warning.SetPosition(1, rb.position + aim * (hit ? hit.distance : attackRange));
        }
    }

    protected override void OnCollisionStay2D(Collision2D collision) { }
    private void OnTriggerStay2D(Collider2D other)
    {
        if (CurrentPhase != Phase.Dash || Time.timeScale <= 0 || FrontEndMenu.BlocksGameplay) return;
        var target = other.GetComponentInParent<PlayerController2D>();
        if (target == null) return;
        var hp = target.GetComponent<Health>();
        if (hp != null) hp.TakeDamage(new DamageInfo { amount = contactDamage, sourcePosition = rb.position, knockbackForce = contactKnockback });
    }

    protected override void OnDeath()
    {
        CurrentPhase = Phase.Dead;
        body.enabled = false;
        rb.linearVelocity = Vector2.zero;
        ClearShots();
        if (warning != null) warning.enabled = false;
    }
    private void OnDisable() { ClearShots(); if (warning != null) warning.enabled = false; }
    private void ClearShots()
    {
        foreach (var shot in shots) if (shot != null) { shot.gameObject.SetActive(false); Destroy(shot.gameObject); }
        shots.Clear();
    }
}
