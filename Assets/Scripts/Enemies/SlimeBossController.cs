using System;
using GravityRoguelike.Combat;
using GravityRoguelike.Economy;
using GravityRoguelike.UI;
using GravityRoguelike.World;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

[DefaultExecutionOrder(100)] // Add suction after the player has applied input for this physics tick.
[RequireComponent(typeof(ShadowSlimeCombat), typeof(SlimeBossVisuals))]
public sealed class SlimeBossController : MonoBehaviour, IBossEncounter
{
    public enum Phase { Chase, Telegraph, Flight, WallPause, Drop, Exhausted, Dead, Inhale, Pull }
    [SerializeField] private BossDefinition definition;
    [SerializeField] private bool showFlightHitbox = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [SerializeField] private Key chaosKey = Key.F8;
#endif
    public BossDefinition Definition => definition;
    public Phase CurrentPhase { get; private set; }
    public bool EncounterActive => target != null && isActiveAndEnabled && CurrentPhase != Phase.Dead;
    public string DisplayName => "SCHATTENSCHLEIM";
    public event Action<BossId> BossDefeated;

    private ShadowSlimeEnemy walker;
    private ShadowSlimeCombat spikes;
    private SlimeBossVisuals visuals;
    private Rigidbody2D rb;
    private BoxCollider2D box;
    private Animator animator;
    private GravityBody gravity;
    private Health health, target;
    private GoldDropper gold;
    private RoomGravityField field;
    private RoomGrid grid;
    private Rect arena;
    private ContactFilter2D walls, playerFilter;
    private readonly RaycastHit2D[] contacts = new RaycastHit2D[16];
    private readonly Collider2D[] overlaps = new Collider2D[16];
    private readonly System.Random random = new System.Random();
    private static readonly Vector2[] Directions = { Vector2.up, Vector2.right, Vector2.down, Vector2.left };
    private const float Skin = .025f;
    private float deadline, nextChoice, readyAt, nextGravity, influence, gravityScale, damageRemainder;
    private PlayerController2D movement;
    private Rigidbody2D playerBody;
    private Collider2D playerCollider;
    private Vector2 laneStart, laneEnd, laneSize;
    private float laneReady, gravityQuietUntil, flightStarted, suctionReady, pullSpeed;
    private bool summoned;
    private ShadowSlimeEnemy[] reinforcements;
    private bool lanePlanned, combo;
    private float Width => box.size.x * transform.lossyScale.x;
    private float Range => Width * definition.suctionRange;
    private float Tempo => Enraged ? definition.enragedCooldownMultiplier : 1;
    public float SpikeWindup => definition.Windup(Enraged);
    public float AfterSpikes()
    {
        bool chain = !combo && random.NextDouble() < (Enraged ? definition.enragedComboChance : definition.comboChance);
        combo = chain;
        nextChoice = Time.time + definition.decisionInterval;
        return chain ? 0 : definition.spikeCooldown * Tempo;
    }

    private int launches, plannedLaunches, changes;
    private Vector2 direction;
    private bool hit, ownsTurns, staggered, paid;
    private bool Enraged => health.CurrentHealth <= health.MaxHealth * definition.enrageHealth;

    private void Awake()
    {
        walker = GetComponent<ShadowSlimeEnemy>();
        spikes = GetComponent<ShadowSlimeCombat>();
        visuals = GetComponent<SlimeBossVisuals>();
        rb = GetComponent<Rigidbody2D>();
        box = GetComponent<BoxCollider2D>();
        health = GetComponent<Health>();
        gravity = GravityBody.Attach(rb);
        animator = GetComponent<Animator>();
        gold = GetComponent<GoldDropper>();
        gold.table = definition.reward;
        transform.localScale = Vector3.Scale(transform.localScale, new Vector3(definition.scale, definition.scale, 1));
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        walker.ConfigureBossMovement(definition.movementMultiplier, definition.scale);
        spikes.ConfigureBoss(definition);
        health.ConfigureEncounterHealth(health.MaxHealth * definition.healthMultiplier);
        health.ModifyIncomingHit = AdjustDamage;
        health.Died += Die;
        spikes.DeathAnimationFinished += PayReward;
    }

    public void Configure(RoomGrid roomGrid, Transform player, RectInt bounds)
    {
        grid = roomGrid;
        walker.Init(grid, player);
        target = player.GetComponent<Health>();
        movement = player.GetComponent<PlayerController2D>();
        playerBody = player.GetComponent<Rigidbody2D>();
        playerCollider = player.GetComponent<Collider2D>();
        field = RoomGravityField.At(rb.position);
        Vector2 min = grid.solid.CellToWorld((Vector3Int)bounds.min);
        Vector2 max = grid.solid.CellToWorld((Vector3Int)bounds.max);
        arena = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        walls = new ContactFilter2D { useTriggers = false };
        walls.SetLayerMask(1 << grid.solid.gameObject.layer);
        playerFilter = new ContactFilter2D { useTriggers = true };
        playerFilter.SetLayerMask(1 << player.gameObject.layer);
        var bar = GetComponent<EnemyHealthBar>();
        if (bar != null) bar.enabled = false;
        readyAt = Time.time + definition.chaosCooldown;
        gravity.Sample();
        spikes.ResumeGravity();
        target.Died += PlayerDied;
    }

    // Choose a supported footprint at room entry. Prefer room to walk on both sides.
    public bool TryFindSpawn(RoomGrid room, RectInt bounds, Vector2 entry, Vector2 preferred,
        out Vector2 foot, out Quaternion orientation)
    {
        var collider = GetComponent<BoxCollider2D>();
        Vector2 scale = (Vector2)transform.localScale * definition.scale;
        Vector2 size = Vector2.Scale(collider.size, scale);
        Vector2 offset = Vector2.Scale(collider.offset, scale);
        float best = float.NegativeInfinity;
        foot = default;
        orientation = Quaternion.identity;
        foreach (var cell in bounds.allPositionsWithin)
        {
            if (!room.IsStandable(cell)) continue;
            Vector2 down = room.GravityAt(cell);
            Vector2 tangent = new Vector2(-down.y, down.x);
            var rotation = Quaternion.Euler(0,0,Mathf.Atan2(down.y,down.x)*Mathf.Rad2Deg+90);
            Vector2 anchor = room.CellToWorld(cell) + down * (.5f - .05f);
            Vector2 center = anchor + (Vector2)(rotation * offset);
            Vector2 occupied = down.x == 0 ? size : new Vector2(size.y,size.x);
            if (Vector2.Distance(entry,center) < 5 || !VoidBatBoss.Fits(room,bounds,center,occupied)) continue;
            int sides = 0;
            for (int sign = -1; sign <= 1; sign += 2)
                if (room.IsStandable(cell + Vector2Int.RoundToInt(tangent) * sign) &&
                    VoidBatBoss.Fits(room,bounds,center+tangent*sign,occupied)) sides++;
            float score = sides * 100 - Vector2.Distance(center,preferred);
            if (score <= best) continue;
            best = score;
            foot = anchor;
            orientation = rotation;
        }
        return !float.IsNegativeInfinity(best);
    }

    private DamageInfo AdjustDamage(DamageInfo info)
    {
        float amount = info.amount * (1-definition.resistance);
        if (CurrentPhase == Phase.Exhausted) amount *= definition.exhaustedDamageMultiplier;
        damageRemainder += amount;
        info.amount = Mathf.FloorToInt(damageRemainder + .00001f);
        damageRemainder = Mathf.Max(0,damageRemainder-info.amount);
        info.knockbackForce *= 1-definition.knockbackResistance;
        if (definition.thresholdStagger && !staggered && IsSuction &&
            health.CurrentHealth-info.amount <= health.MaxHealth*definition.enrageHealth)
            EndSuction();
        if (definition.thresholdStagger && !staggered && CurrentPhase == Phase.Chase && spikes.CanStartSpecial &&
            health.CurrentHealth - info.amount <= health.MaxHealth * definition.enrageHealth)
        {
            staggered = true;
            spikes.StaggerWhileChasing();
        }
        return info;
    }

    private void Update()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Keyboard.current != null && chaosKey != Key.None && Keyboard.current[chaosKey].wasPressedThisFrame)
            BeginChaos();
#endif
        float warning = CurrentPhase == Phase.Telegraph ? 1-Mathf.Clamp01((deadline-Time.time)/definition.telegraphSeconds) : 0;
        float enrage = Mathf.Clamp01(1-(float)health.CurrentHealth/(health.MaxHealth*definition.enrageHealth));
        float dissolve = CurrentPhase == Phase.Dead ? Mathf.Clamp01(animator.GetCurrentAnimatorStateInfo(0).normalizedTime) : 0;
        float weak = 0;
        if (CurrentPhase == Phase.Exhausted)
        {
            weak = Mathf.Clamp01((deadline-Time.time)/definition.recoveryWarning);
            visuals.RestPose(definition.exhaustedSeconds-deadline+Time.time,1-weak);
        }
        if (IsSuction)
        {
            warning = CurrentPhase == Phase.Pull ? 1 : 1-Mathf.Clamp01((deadline-Time.time)/InhaleTime);
            visuals.InhalePose(warning);
            visuals.Warning(2,box.bounds.center,Vector2.right,Vector2.one*2*Range);
        }
        visuals.Shade(warning,enrage,weak,dissolve,CurrentPhase == Phase.Dead,IsSuction);
    }

    private void FixedUpdate()
    {
        if (!EncounterActive || target.IsDead || FrontEndMenu.BlocksGameplay) return;
        switch (CurrentPhase)
        {
            case Phase.Inhale:
            case Phase.Pull:
                TickSuction();
                break;
            case Phase.Chase:
                if (!PlayerInRoom) break;
                if (Enraged && !summoned) SummonSlimes();
                if (Time.time < nextChoice || !spikes.CanStartSpecial || spikes.InSpikeRange) break;
                nextChoice = Time.time + definition.decisionInterval;
                if (TryStartSuction()) break;
                if (Time.time >= readyAt && ChooseLane(Vector2.zero, out _, out _) > Skin)
                    BeginChaos();
                break;
            case Phase.Telegraph:
                if (!lanePlanned && Time.time >= deadline-LaneTime) PlanLaunch();
                if (lanePlanned && Time.time >= deadline) StartPlannedLaunch();
                break;
            case Phase.Flight:
                TryGravityChange();
                Fly();
                break;
            case Phase.WallPause:
                if (launches < plannedLaunches && !lanePlanned) PlanLaunch();
                if (CurrentPhase != Phase.WallPause) break;
                TryGravityChange();
                if (Time.time < deadline) break;
                if (ownsTurns && GravityRotator.Instance != null && changes < launches * definition.gravityChanges / plannedLaunches) break;
                if (launches < plannedLaunches) StartPlannedLaunch();
                else if (!ownsTurns || field.BossPendingSection < 0) Drop();
                break;
            case Phase.Drop:
                if (FreeDistance(gravity.Down, Skin*4) < Skin*4)
                {
                    CurrentPhase = Phase.Exhausted;
                    deadline = Time.time + definition.exhaustedSeconds;
                }
                break;
            case Phase.Exhausted:
                Vector2 down = gravity.Down;
                Vector2 side = new Vector2(-down.y, down.x);
                float toward = Vector2.Dot((Vector2)target.transform.position-rb.position,side);
                rb.linearVelocity = down*Vector2.Dot(rb.linearVelocity,down) + side*Mathf.Sign(toward)*
                    Mathf.Min(Mathf.Abs(toward),walker.BossWalkSpeed*definition.exhaustedMoveMultiplier);
                if (Time.time >= deadline) ResumeChase();
                break;
        }
    }

    public bool BeginChaos()
    {
        if (!EncounterActive || target.IsDead || CurrentPhase != Phase.Chase || !spikes.CanStartSpecial ||
            FrontEndMenu.BlocksGameplay || (field != null && !field.BeginBossTurns())) return false;
        ownsTurns = field != null;
        lanePlanned = false;
        CurrentPhase = Phase.Telegraph;
        deadline = Time.time + definition.telegraphSeconds;
        walker.enabled = false;
        spikes.Suspended = true;
        direction = Vector2.zero;
        launches = changes = 0;
        plannedLaunches = random.Next(definition.minLaunches,Mathf.Max(definition.minLaunches, definition.maxLaunches)+1);
        influence = gravity.gravityInfluence;
        gravityScale = rb.gravityScale;
        gravity.gravityInfluence = rb.gravityScale = 0;
        rb.linearVelocity = Vector2.zero;
        rb.bodyType = RigidbodyType2D.Kinematic;
        box.isTrigger = true; // Sweeps own contact; a kinematic body must never push a player through the terrain.
        animator.SetFloat("Speed", 0);
        Vector2 up = -gravity.Down;
        visuals.ShowFlight(box.bounds.center,up,FlightSize(up),.88f);
        return true;
    }

    private float LaneTime => Mathf.Max(definition.laneFloor, definition.laneTelegraphTime*Tempo);

    // Score the closest point on each unobstructed sweep to the player's current body.
    // Sample again for each telegraph, then lock that lane so a dodge remains possible.
    private float ChooseLane(Vector2 previous, out Vector2 chosen, out float travel)
    {
        Vector2 delta = -ToBoss;
        float initial = delta.magnitude;
        float best = float.NegativeInfinity;
        chosen = Vector2.zero;
        travel = 0;
        for (int i = 0; i < Directions.Length; i++)
        {
            Vector2 candidate = Directions[i];
            if (candidate == previous) continue;
            float range = FreeDistance(candidate, arena.size.magnitude);
            Vector2 size = FlightSize(candidate) * definition.hitboxShrink;
            int count = Physics2D.BoxCast(box.bounds.center, size, candidate.x == 0 ? 90 : 0,
                candidate, walls, contacts, range);
            for (int j = 0; j < count; j++)
                if (Vector2.Dot(contacts[j].normal, candidate) < -.5f)
                    range = Mathf.Min(range, Mathf.Max(0, contacts[j].distance - Skin));
            if (range < .15f) continue;
            float closest = Mathf.Clamp(Vector2.Dot(delta, candidate), 0, range);
            float gain = initial - (delta - candidate * closest).magnitude;
            if (gain < best || (Mathf.Approximately(gain, best) && range <= travel)) continue;
            best = gain;
            chosen = candidate;
            travel = range;
        }
        return best;
    }

    private void PlanLaunch()
    {
        ChooseLane(direction, out var chosen, out float range);
        if (chosen == Vector2.zero) { Drop(); return; }
        direction = chosen;
        laneStart = box.bounds.center;
        laneSize = FlightSize(direction)*definition.hitboxShrink;
        laneEnd = laneStart+direction*range;
        laneReady = Time.time+LaneTime;
        lanePlanned = true;
        visuals.Warning(1,(laneStart+laneEnd)*.5f,direction,new Vector2(range+laneSize.x,laneSize.y));
    }

    private void StartPlannedLaunch()
    {
        if (!lanePlanned || Time.time < laneReady || Time.time < gravityQuietUntil ||
            (field != null && field.BossPendingSection >= 0)) return;
        visuals.ClearWarning();
        lanePlanned = false;
        flightStarted = Time.time;
        nextGravity = Mathf.Max(nextGravity,Time.time+definition.gravitySeparation);
        launches++;
        hit = false;
        CurrentPhase = Phase.Flight;
        visuals.ShowFlight(box.bounds.center,direction,FlightSize(direction),1);
    }

    private float FreeDistance(Vector2 dir, float distance)
    {
        Bounds b = box.bounds;
        float edge = dir.x > .5f ? arena.xMax-b.max.x : dir.x < -.5f ? b.min.x-arena.xMin :
            dir.y > 0 ? arena.yMax-b.max.y : b.min.y-arena.yMin;
        float allowed = Mathf.Min(distance, Mathf.Max(0, edge-Skin));
        // Ignore tangential contact with a floor along which the boss is sliding.
        int count = Physics2D.BoxCast(b.center,(Vector2)b.size-Vector2.one*Skin,0,dir,walls,contacts,allowed+Skin);
        for (int i=0; i<count; i++)
            if (Vector2.Dot(contacts[i].normal,dir)<-.5f)
                allowed = Mathf.Min(allowed,Mathf.Max(0,contacts[i].distance-Skin));
        return allowed;
    }

    private Vector2 FlightSize(Vector2 dir)
    {
        Vector2 size = box.bounds.size;
        float length = Mathf.Abs(dir.x)>.5f ? size.x : size.y;
        float across = Mathf.Abs(dir.x)>.5f ? size.y : size.x;
        return new Vector2(length,Mathf.Min(across,length*15f/22f));
    }

    private void Fly()
    {
        float speed = Time.time-flightStarted < definition.burstSeconds ? definition.launchSpeed : definition.cruiseSpeed;
        float step = speed * Time.fixedDeltaTime;
        float remaining = Mathf.Max(0,Vector2.Dot(laneEnd-(Vector2)box.bounds.center,direction));
        float travel = Mathf.Min(step,remaining);
        Vector2 center = box.bounds.center;
        Vector2 size = laneSize;
        float angle = direction.x == 0 ? 90 : 0;
        if (!hit)
        {
            int n = Physics2D.OverlapBox(center,size,angle,playerFilter,overlaps);
            for (int i=0; i<n && !hit; i++) HitPlayer(overlaps[i],center);
            n = Physics2D.BoxCast(center,size,angle,direction,playerFilter,contacts,travel);
            for (int i=0; i<n && !hit; i++) HitPlayer(contacts[i].collider,center);
        }
        if (CurrentPhase != Phase.Flight) return; // A fatal player hit may have cancelled the encounter.
        rb.MovePosition(rb.position+direction*travel);
        if (remaining > step) return;
        CurrentPhase = Phase.WallPause;
        deadline = Time.time + definition.wallPause;
        visuals.ShowFlight(center,direction,size,.82f);
    }

    private void HitPlayer(Collider2D collider, Vector2 center)
    {
        if (collider.GetComponentInParent<Health>() != target) return;
        hit = true;
        int damage = Mathf.Max(1,Mathf.Min(Mathf.CeilToInt(target.MaxHealth*definition.contactHealthFraction),
            definition.contactHealthFraction < 1 ? target.MaxHealth-1 : target.MaxHealth));
        target.TakeDamage(new DamageInfo { amount = damage, attacker = transform,
            sourcePosition = center-direction*Skin, knockbackForce = definition.heavyKnockback,
            heavyKnockbackSeconds = definition.heavyKnockbackSeconds });
    }

    private void TryGravityChange()
    {
        if (!ownsTurns || changes >= definition.gravityChanges || Time.time < nextGravity) return;
        if (!field.RequestBossTurn(random.Next(4),(GravityTurn)random.Next(3))) return;
        changes++;
        gravityQuietUntil = Time.time+GravityRotator.Instance.SwitchDelay+definition.gravitySeparation;
        nextGravity = Time.time + Mathf.Max(definition.gravityInterval,GravityRotator.Instance.TurnCooldown);
    }

    private bool IsSuction => CurrentPhase == Phase.Inhale || CurrentPhase == Phase.Pull;
    private float InhaleTime => Mathf.Max(definition.inhaleFloor,definition.inhaleTime*Tempo);
    private Vector2 ToBoss => (Vector2)(box.bounds.center-playerCollider.bounds.center);
    private bool PlayerInRoom => target.isActiveAndEnabled && arena.Contains(playerBody.position);

    private void OnEnable()
    {
        suctionReady = Time.time + definition.suctionGrace;
    }

    private bool TryStartSuction()
    {
        if (Time.time < suctionReady || !CanReachWithSuction()) return false;
        pullSpeed = 0;
        CurrentPhase = Phase.Inhale;
        deadline = Time.time+InhaleTime;
        spikes.Suspended = true;
        walker.enabled = false;
        Vector2 down = gravity.Down;
        rb.linearVelocity = down*Vector2.Dot(rb.linearVelocity,down);
        animator.SetFloat("Speed",0);
        return true;
    }

    private bool CanReachWithSuction() => ToBoss.sqrMagnitude <= Range * Range &&
        Physics2D.Linecast(box.bounds.center, playerCollider.bounds.center, walls, contacts) == 0;

    private void TickSuction()
    {
        if (!PlayerInRoom || !CanReachWithSuction()) { EndSuction(); return; }
        Vector2 toward = ToBoss;
        if (CurrentPhase == Phase.Inhale)
        {
            if (Time.time < deadline) return;
            CurrentPhase = Phase.Pull;
            deadline = Time.time+definition.pullDuration;
        }
        if (Time.time >= deadline || spikes.InSpikeRange)
        {
            EndSuction();
            return;
        }
        if (movement.IsDashing) return;
        float dt = Time.fixedDeltaTime;
        float ramp = Mathf.Clamp01((definition.pullDuration-deadline+Time.time)/definition.pullRamp);
        float acceleration = definition.pullForce*ramp;
        pullSpeed = Mathf.MoveTowards(pullSpeed,definition.maxPullSpeed,acceleration*dt);
        Vector2 axis = toward.normalized;
        Vector2 up = movement.transform.up;
        // Player steering rebuilds tangential velocity each tick; gravity-axis velocity persists.
        Vector2 vertical = up * Vector2.Dot(axis,up);
        Vector2 increment = (axis-vertical)*pullSpeed + vertical*(acceleration*dt);
        float available = Mathf.Max(0,definition.maxPullSpeed-Vector2.Dot(playerBody.linearVelocity,axis));
        float inward = Vector2.Dot(increment,axis);
        if (inward > 0) playerBody.linearVelocity += increment*Mathf.Min(1,available/inward);
    }

    private void EndSuction()
    {
        pullSpeed = 0;
        visuals.ShowBody();
        visuals.ClearWarning();
        CurrentPhase = Phase.Chase;
        walker.enabled = true;
        spikes.Suspended = false;
        spikes.ResumeGravity();
        suctionReady = Time.time+definition.suctionCooldown*Tempo;
        nextChoice = Time.time+definition.decisionInterval;
    }

    // One wave per encounter. Use room-reachable floor and leave space to react.
    private void SummonSlimes()
    {
        summoned = true;
        if (definition.minionPrefab == null || definition.minionCount <= 0) return;
        var candidates = grid.GetReachableCells(grid.WorldToCell(playerCollider.bounds.center));
        Vector2 playerCenter = playerCollider.bounds.center;
        candidates.RemoveAll(cell =>
        {
            Vector2 point = grid.CellToWorld(cell);
            return Vector2.Distance(point, playerCenter) < definition.minionSpawnDistance ||
                box.bounds.SqrDistance(new Vector3(point.x, point.y, box.bounds.center.z)) < 4f ||
                !definition.minionPrefab.CanSpawnAt(grid, cell) ||
                !EnemySpawner.BodyFits(grid, definition.minionPrefab, cell);
        });
        candidates.Sort((a, b) => (grid.CellToWorld(a) - playerCenter).sqrMagnitude.CompareTo(
            (grid.CellToWorld(b) - playerCenter).sqrMagnitude));
        reinforcements = new ShadowSlimeEnemy[Mathf.Min(candidates.Count, definition.minionCount)];
        for (int i = 0; i < reinforcements.Length && candidates.Count > 0; i++)
        {
            Vector2Int cell = candidates[0];
            var rotation = Quaternion.FromToRotation(Vector3.down, (Vector2)grid.GravityAt(cell));
            var slime = Instantiate(definition.minionPrefab, grid.CellToWorld(cell), rotation);
            slime.Init(grid, target.transform);
            reinforcements[i] = slime;
            candidates.RemoveAll(other => (cell - other).sqrMagnitude <= 4);
        }
    }

    private void ClearMinions()
    {
        if (reinforcements == null) return;
        foreach (var slime in reinforcements)
        {
            if (slime == null) continue;
            slime.gameObject.SetActive(false);
            Destroy(slime.gameObject);
        }
        reinforcements = null;
    }

    private void EndTurns()
    {
        if (ownsTurns && field != null) field.RestoreBossTurns();
        ownsTurns = false;
    }

    private void Drop()
    {
        EndTurns();
        lanePlanned = false;
        visuals.ClearWarning();
        visuals.ShowBody();
        box.isTrigger = false;
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.linearVelocity = Vector2.zero;
        gravity.gravityInfluence = influence;
        rb.gravityScale = gravity.Field == null ? gravityScale : 0;
        spikes.Suspended = false;
        spikes.ResumeGravity();
        spikes.Suspended = true;
        CurrentPhase = Phase.Drop;
    }

    private void ResumeChase()
    {
        visuals.ClearWarning();
        visuals.ShowBody();
        CurrentPhase = Phase.Chase;
        spikes.Suspended = false;
        spikes.ResumeGravity();
        walker.enabled = true;
        walker.ResumeBossChase();
        readyAt = Time.time + definition.chaosCooldown * (Enraged ? definition.enragedCooldownMultiplier : 1);
    }

    private void Cancel()
    {
        if (CurrentPhase == Phase.Dead || CurrentPhase == Phase.Chase) return;
        if (IsSuction) { EndSuction(); return; }
        if (CurrentPhase == Phase.Flight || CurrentPhase == Phase.Telegraph || CurrentPhase == Phase.WallPause) Drop();
        ResumeChase();
    }

    private void PlayerDied()
    {
        ClearMinions();
        Cancel();
        spikes.Suspended = true;
        walker.enabled = false;
    }

    private void Die()
    {
        ClearMinions();
        // The shared death animation may already have disabled the colliders.
        EndTurns();
        lanePlanned = false;
        visuals.ClearWarning();
        CurrentPhase = Phase.Dead;
        walker.enabled = false;
        rb.linearVelocity = Vector2.zero;
        visuals.ShowBody();
    }

    private void PayReward()
    {
        if (paid || CurrentPhase != Phase.Dead) return;
        paid = true;
        gold.Scatter(definition.goldPiles);
        BossDefeated?.Invoke(BossId.Slime);
    }

    private void OnDisable()
    {
        ClearMinions();
        Cancel();
        if (CurrentPhase == Phase.Dead) PayReward();
    }

    private void OnDestroy()
    {
        if (target != null) target.Died -= PlayerDied;
        if (health != null) { health.Died -= Die; health.ModifyIncomingHit = null; }
        if (spikes != null) spikes.DeathAnimationFinished -= PayReward;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!showFlightHitbox || definition == null) return;
        var body = GetComponent<BoxCollider2D>();
        var hurt = GetComponentInChildren<BoxCollider2D>(true);
        foreach (var b in GetComponentsInChildren<BoxCollider2D>(true))
            if (b != body && b.isTrigger) { hurt = b; break; }
        var previous = Gizmos.matrix;
        Gizmos.color = Color.green;
        Gizmos.matrix = hurt.transform.localToWorldMatrix;
        Gizmos.DrawWireCube(hurt.offset,hurt.size);
        Gizmos.matrix = previous;
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(body.bounds.center,body.size.x*transform.lossyScale.x*definition.suctionRange);
        if (playerCollider != null)
        {
            if (IsSuction) Gizmos.DrawLine(playerCollider.bounds.center,body.bounds.center);
        }
        if (direction == Vector2.zero || (!lanePlanned && CurrentPhase != Phase.Flight)) return;
        Gizmos.color = Color.red;
        Gizmos.matrix = Matrix4x4.TRS(body.bounds.center,Quaternion.FromToRotation(Vector3.right,direction),Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero,laneSize);
        Gizmos.matrix = Matrix4x4.TRS((laneStart+laneEnd)*.5f,Quaternion.FromToRotation(Vector3.right,direction),Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero,new Vector2(Vector2.Distance(laneStart,laneEnd)+laneSize.x,laneSize.y));
        Gizmos.matrix = previous;
    }
#endif
}
