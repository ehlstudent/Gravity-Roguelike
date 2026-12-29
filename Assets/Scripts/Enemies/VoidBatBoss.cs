using System.Collections.Generic;
using GravityRoguelike.Combat;
using GravityRoguelike.UI;
using UnityEngine;

/// <summary>Room-bound flying boss. Reuses the enemy pathfinder and shared damage/projectile system.</summary>
[RequireComponent(typeof(BoxCollider2D))]
public class VoidBatBoss : Enemy, GravityRoguelike.World.IBossEncounter
{
    public enum Phase { Dormant, Approach, WarnShot, WarnDash, Dash, Takeoff, Dead }
    [SerializeField] private BatProjectile projectilePrefab;
    [SerializeField] private Sprite[] flightFrames;
    [SerializeField, Min(.1f)] private float flightSpeed = 6.5f;
    [SerializeField, Min(.1f)] private float dashSpeed = 13f;
    [SerializeField, Min(.1f)] private float warningDuration = .7f;
    [UnityEngine.Serialization.FormerlySerializedAs("recoveryDuration")]
    [SerializeField, Min(.1f)] private float repositionDuration = 1.2f;
    [SerializeField, Min(.1f)] private float attackRange = 7f;
    public string DisplayName => "VOID-FLEDERMAUS";
    public event System.Action<GravityRoguelike.World.BossId> BossDefeated;
    public Phase CurrentPhase { get; private set; }
    public Health BossHealth => health;
    public bool EncounterActive => CurrentPhase != Phase.Dormant && CurrentPhase != Phase.Dead;
    public RectInt RoomBounds { get; private set; }
    public Vector2 BodySize => Vector2.Scale(GetComponent<BoxCollider2D>().size,
        new Vector2(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y)));

    private BoxCollider2D body;
    [SerializeField] private SpriteRenderer visual;
    private LineRenderer warning;
    private float timer, repathAt;
    private Vector2 aim;
    private List<Vector2> path;
    private Vector2 flightTarget;
    private int orbitSide = 1;
    private int waypoint;
    private readonly List<BatProjectile> shots = new List<BatProjectile>();
    private int GroundMask => 1 << roomGrid.solid.gameObject.layer;

    protected override void Awake()
    {
        base.Awake();
        body = GetComponent<BoxCollider2D>();
        if (visual == null) visual = GetComponentInChildren<SpriteRenderer>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0;
        localGravity.gravityInfluence = 0;
        body.isTrigger = true; // No player pushing; dash contact is handled explicitly.
        warning = GetComponent<LineRenderer>();
        if (warning != null) warning.enabled = false;
    }

    private void OnEnable()
    {
        localGravity.DirectionChanged += AlignWithGravity;
        AlignWithGravity(Vector2Int.RoundToInt(localGravity.Down));
    }

    private void AlignWithGravity(Vector2Int down)
    {
        if (visual == null || down == Vector2Int.zero) return;
        // Rotate the artwork independently: the navigation body remains axis-aligned
        // and cannot expand into a nearby wall when gravity changes.
        visual.transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(down.y, down.x) * Mathf.Rad2Deg + 90f);
        path = null;
        repathAt = 0;
        if (CurrentPhase == Phase.Takeoff)
            flightTarget = rb.position - (Vector2)down * 6f + new Vector2(-down.y, down.x) * orbitSide * 4f;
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

    private void FixedUpdate()
    {
        if (!EncounterActive || player == null || !player.gameObject.activeInHierarchy || FrontEndMenu.BlocksGameplay) return;
        timer -= Time.fixedDeltaTime;
        var target = player.GetComponent<Collider2D>();
        Vector2 center = target != null ? (Vector2)target.bounds.center : (Vector2)player.position;
        float side = visual.transform.InverseTransformDirection(center - rb.position).x;
        if (Mathf.Abs(side) > .001f) visual.flipX = side < 0;
        switch (CurrentPhase)
        {
            case Phase.Approach:
                Follow(center - localGravity.Down * 3f + new Vector2(-localGravity.Down.y, localGravity.Down.x) * orbitSide * 3f);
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
                if (!Move(aim * dashSpeed * Time.fixedDeltaTime) || timer <= 0)
                {
                    orbitSide = -orbitSide;
                    Vector2 down = localGravity.Down;
                    flightTarget = rb.position - down * 6f + new Vector2(-down.y, down.x) * orbitSide * 4f;
                    path = null; repathAt = 0;
                    Enter(Phase.Takeoff, repositionDuration);
                    Follow(flightTarget);
                }
                break;
            case Phase.Takeoff:
                Follow(flightTarget);
                if (timer <= 0) { path = null; repathAt = 0; Enter(Phase.Approach, .5f); }
                break;
        }
    }

    private void Follow(Vector2 destination)
    {
        if (Time.time >= repathAt)
        {
            repathAt = Time.time + .4f;
            path = BossFlightNavigation.Plan(roomGrid, RoomBounds, BodySize, rb.position, destination);
            waypoint = 0;
        }
        if (path == null) return;
        while (waypoint < path.Count && Vector2.Distance(rb.position, path[waypoint]) < .02f) waypoint++;
        if (waypoint >= path.Count) return;
        while (waypoint + 1 < path.Count && BossFlightNavigation.ClearSegment(roomGrid, RoomBounds, BodySize, rb.position, path[waypoint + 1]))
            waypoint++;
        Vector2 delta = Vector2.ClampMagnitude(path[waypoint] - rb.position, flightSpeed * Time.fixedDeltaTime);
        if (!Move(delta)) { repathAt = 0; path = null; }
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
            : CurrentPhase == Phase.Takeoff ? new Color(.65f, 1, 1) : new Color(.85f, .55f, 1);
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
        BossDefeated?.Invoke(GravityRoguelike.World.BossId.Bat);
        body.enabled = false;
        rb.linearVelocity = Vector2.zero;
        ClearShots();
        if (warning != null) warning.enabled = false;
    }
    private void OnDisable()
    {
        localGravity.DirectionChanged -= AlignWithGravity;
        ClearShots();
        if (warning != null) warning.enabled = false;
    }
    private void ClearShots()
    {
        foreach (var shot in shots) if (shot != null) { shot.gameObject.SetActive(false); Destroy(shot.gameObject); }
        shots.Clear();
    }
}
