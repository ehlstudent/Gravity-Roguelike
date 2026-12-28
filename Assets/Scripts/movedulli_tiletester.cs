using GravityRoguelike.Economy;
using UnityEngine;
using GravityRoguelike.World;
using UnityEngine.InputSystem;
using GravityRoguelike.Combat;   // for DamageInfo

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController2D : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 7f;
    [SerializeField] private float jumpForce = 14f;
    [SerializeField] private float knockbackLockDuration = 0.2f;   // seconds the input is ignored
    private bool heavyKnockback;
    private Vector2 heavyDirection;
    private float knockbackLockedUntil;                            // Time.time until which input is ignored

    [Header("Air movement")]
    [Tooltip("Extra acceleration while falling, relative to the current gravity direction.")]
    [SerializeField, Min(1f)] private float fallMultiplier = 1.4f;
    [SerializeField, Min(1f)] private float maxFallSpeed = 24f;
    [Header("Dash")]
    [Tooltip("Seconds between dash starts. Pausing also pauses this cooldown.")]
    [SerializeField, Min(0f)] private float dashCooldown = 3f;
    [SerializeField, Min(0.01f)] private float dashDuration = 0.18f;
    [SerializeField, Min(0f)] private float dashSpeed = 20f;
    private InputAction dashAction;
    private float dashRemaining;
    private float nextDashTime;
    private float dashSign;
    private bool airJumpAvailable = true;
    private bool awaitingGroundSeparation;
    public bool IsDashing => dashRemaining > 0f;
    public float DashCooldownRemaining => Mathf.Max(0f, nextDashTime - Time.time);
    public float DashRechargeProgress => dashCooldown <= 0f ? 1f : Mathf.Clamp01(1f - DashCooldownRemaining / dashCooldown);


    [Header("Ground Check")]
    [SerializeField] private Transform groundCheck;      // empty child object at the character's feet
    [SerializeField] private float groundCheckRadius = 0.15f;
    [SerializeField] private LayerMask groundLayer;

    [Header("Jump Feel")]
    [SerializeField] private float coyoteTime = 0.1f;     // grace period after leaving a ledge
    [SerializeField] private float jumpBufferTime = 0.1f; // jump press remembered shortly before landing

    [Header("Gravity turns")]
    [Tooltip("Seconds to turn toward a new down direction and build up its pull. Zero applies gravity immediately.")]
    [SerializeField, Min(0f)] private float gravityAdjustmentTime = .35f;
    internal float GravityAdjustmentTime => gravityAdjustmentTime;

    [Header("Wall Handling")]
    [Tooltip("Distance in front of the player in which a wall stops sideways movement (avoids pressing into walls).")]
    [SerializeField] private float wallCheckDistance = 0.05f;
    [Tooltip("Rounds the corners of the BoxCollider2D so it does not snag on the seams between wall tiles.")]
    [SerializeField] private float colliderEdgeRadius = 0.05f;
    [Tooltip("Pushes the player out of walls after a gravity rotation (the collider is not exactly square).")]
    [SerializeField] private bool resolveOverlapAfterRotation = true;

    private GravityBody localGravity;
    public float RoomDepth01 => localGravity.RoomDepth01;
    public event System.Action<float> RoomDepthChanged
    {
        add => GravitySource.DepthChanged += value;
        remove => GravitySource.DepthChanged -= value;
    }
    private GravityBody GravitySource => localGravity != null ? localGravity : (localGravity = GravityBody.Attach(GetComponent<Rigidbody2D>()));
    private Rigidbody2D rb;
    private Collider2D bodyCollider;
    private readonly RaycastHit2D[] castHits = new RaycastHit2D[4];
    private readonly Collider2D[] overlapHits = new Collider2D[8];
    private ContactFilter2D wallFilter;
    private Health health;
    private InputAction moveAction;
    private InputAction jumpAction;

    private float horizontalInput;
    private float coyoteTimer;
    private float jumpBufferTimer;
    private bool isGrounded;

    private float baseMoveSpeed;

    /// <summary>True while the ground check touches the ground layer.</summary>
    public bool IsGrounded => isGrounded;

    /// <summary>Visual landing anticipation; reuses the feet, ground mask and gravity direction.</summary>
    public bool HasGroundBelow(float distance)
    {
        if (groundCheck == null || distance <= 0f) return false;
        Vector2 up = transform.up;
        int count = Physics2D.CircleCast(groundCheck.position, groundCheckRadius, -up,
            wallFilter, castHits, distance);
        for (int i = 0; i < count; i++)
            if (castHits[i].collider != bodyCollider && Vector2.Dot(castHits[i].normal, up) > 0.5f)
                return true;
        return false;
    }

    private float ShopJumpSpeed => jumpForce * Mathf.Sqrt(1 + RunEconomy.Bonus(ShopEffect.Jump));
    public float MoveSpeed => moveSpeed;
    public float BaseMoveSpeed => baseMoveSpeed;

    /// <summary>Item bonus (Schnelle Stiefel).</summary>
    public void SetMoveSpeed(float speed) => moveSpeed = Mathf.Max(0f, speed);

    /// <summary>Removes item bonuses, e.g. for a new run.</summary>
    public void ResetMoveSpeed()
    {
        if (baseMoveSpeed > 0f) moveSpeed = baseMoveSpeed; // 0 means Awake has not run yet.
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        localGravity = GravitySource;
        bodyCollider = GetComponent<Collider2D>();
        baseMoveSpeed = moveSpeed;

        // Fast falls (gravity can point anywhere) must not tunnel into walls,
        // and interpolation removes the visible jitter along walls.
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        // Rounded corners slide over the seams between tiles instead of catching on them.
        // The box is shrunk by the radius so the outer size stays the same.
        if (bodyCollider is BoxCollider2D box) ConfigureCorners(box);

        // Walls = the same layers as the ground; ignore triggers (items, portals, ...).
        wallFilter = new ContactFilter2D { useTriggers = false };
        wallFilter.SetLayerMask(groundLayer);
        health = GetComponent<Health>();
        health.Damaged += OnHit;

        // Move: A/D, arrow keys, gamepad left stick
        moveAction = new InputAction("Move", InputActionType.Value);
        moveAction.AddCompositeBinding("1DAxis")
            .With("Negative", "<Keyboard>/a")
            .With("Positive", "<Keyboard>/d");
        moveAction.AddCompositeBinding("1DAxis")
            .With("Negative", "<Keyboard>/leftArrow")
            .With("Positive", "<Keyboard>/rightArrow");
        moveAction.AddBinding("<Gamepad>/leftStick/x");

        // Jump: Space, gamepad south button (A / Cross)
        jumpAction = new InputAction("Jump", InputActionType.Button);
        jumpAction.AddBinding("<Keyboard>/space");
        jumpAction.AddBinding("<Gamepad>/buttonSouth");
        dashAction = new InputAction("Dash", InputActionType.Button);
        dashAction.AddBinding("<Keyboard>/leftShift");
        dashAction.AddBinding("<Gamepad>/buttonEast");
    }

    private void OnEnable()
    {
        moveAction.Enable();
        jumpAction.Enable();
        dashAction.Enable();
    }

    private void OnDisable()
    {
        moveAction.Disable();
        jumpAction.Disable();
        dashAction.Disable();
        dashRemaining = 0f;
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || health.IsDead || GravityRoguelike.UI.FrontEndMenu.BlocksGameplay) return;
        // Stand "upright" relative to the current gravity (see GravityRotator)
        AlignToGravity();

        // Read input every frame
        horizontalInput = moveAction.ReadValue<float>();

        if (jumpAction.WasPressedThisFrame())
            jumpBufferTimer = jumpBufferTime;
        else
            jumpBufferTimer -= Time.deltaTime;

        // Ground check
        isGrounded = Physics2D.OverlapCircle(groundCheck.position, groundCheckRadius, groundLayer);
        // The feet can still overlap the floor for a frame after jumping.
        if (!isGrounded || Vector2.Dot(rb.linearVelocity, transform.up) <= 0f)
            awaitingGroundSeparation = false;
        bool landed = isGrounded && !awaitingGroundSeparation && Vector2.Dot(rb.linearVelocity, transform.up) <= 0.1f;
        if (landed) airJumpAvailable = true;
        coyoteTimer = landed ? coyoteTime : coyoteTimer - Time.deltaTime;
        bool knockbackLocked = Time.time < knockbackLockedUntil;
        if (!knockbackLocked && dashAction.WasPressedThisFrame()) TryStartDash();

        // "Up" and "right" follow the player's rotation, so they are relative to the gravity
        Vector2 up = transform.up;
        Vector2 right = transform.right;
        float rightSpeed = Vector2.Dot(rb.linearVelocity, right);
        float upSpeed = Vector2.Dot(rb.linearVelocity, up);

        // Jump
        if (!knockbackLocked && !IsDashing && jumpBufferTimer > 0f && TryJump())
        {
            upSpeed = ShopJumpSpeed * localGravity.JumpFactor;
            jumpBufferTimer = 0f;
        }

        // Variable jump height: releasing early cuts the jump short
        if (!knockbackLocked && !IsDashing && jumpAction.WasReleasedThisFrame() && upSpeed > 0f)
            rb.linearVelocity = right * rightSpeed + up * (upSpeed * 0.5f);

        // Flip sprite to face movement direction
        if (Mathf.Abs(horizontalInput) > 0.01f)
        {
            Vector3 scale = transform.localScale;
            scale.x = Mathf.Abs(scale.x) * Mathf.Sign(horizontalInput);
            transform.localScale = scale;
        }
    }

    private void FixedUpdate()
    {
        AlignToGravity();
        if (heavyKnockback && Time.time >= knockbackLockedUntil) StopHeavyKnockback();
        if (Time.time < knockbackLockedUntil) return;

        // Apply sideways movement in the physics step, keeping the speed along gravity
        Vector2 up = transform.up;
        Vector2 right = transform.right;
        float upSpeed = Vector2.Dot(rb.linearVelocity, up);
        float sideSpeed = horizontalInput * moveSpeed * (1 + RunEconomy.Bonus(ShopEffect.Movement));
        if (!IsDashing)
            sideSpeed = localGravity.Adjustment.Steer(Vector2.Dot(rb.linearVelocity, right), sideSpeed);

        if (IsDashing)
        {
            sideSpeed = dashSign * dashSpeed;
            Vector2 direction = right * dashSign;
            float distance = dashSpeed * Time.fixedDeltaTime + wallCheckDistance;
            int count = bodyCollider.Cast(direction, wallFilter, castHits, distance);
            for (int i = 0; i < count; i++)
                if (Vector2.Dot(castHits[i].normal, -direction) > 0.7f)
                {
                    sideSpeed = dashSign * Mathf.Min(Mathf.Abs(sideSpeed),
                        Mathf.Max(0f, castHits[i].distance - wallCheckDistance) / Time.fixedDeltaTime);
                    dashRemaining = 0f;
                }
            dashRemaining = Mathf.Max(0f, dashRemaining - Time.fixedDeltaTime);
        }
        // Extra gravity affects only this player and follows all four gravity directions.
        if (upSpeed < 0f)
            upSpeed = FallingVelocity(upSpeed, localGravity.Acceleration, localGravity.TerminalFactor, Time.fixedDeltaTime);

        // Don't keep pushing into a wall: that makes the player jitter, stick to the
        // wall while falling, or get caught on tile edges.
        if ((IsDashing || horizontalInput != 0f || localGravity.Adjustment.Pull >= 1f) &&
            Mathf.Abs(sideSpeed) > 0.01f && IsWallAhead(right * Mathf.Sign(sideSpeed)))
            sideSpeed = 0f;

        rb.linearVelocity = right * sideSpeed + up * upSpeed;
    }

    internal void ConfigureCorners(BoxCollider2D box)
    {
        if (colliderEdgeRadius <= 0f || box.edgeRadius > 0f) return;
        box.size -= Vector2.one * (2f * colliderEdgeRadius);
        box.edgeRadius = colliderEdgeRadius;
    }

    // Shared with the isolated route replay; input-free falls use the exact controller cap and multiplier.
    internal float FallingVelocity(float upSpeed, float acceleration, float terminalFactor, float dt) =>
        Mathf.Max(-maxFallSpeed * terminalFactor, upSpeed - acceleration * (fallMultiplier - 1f) * dt);

    internal bool ResolvesTurns => resolveOverlapAfterRotation;

    public void ResetPortalMotion()
    {
        dashRemaining = 0f;
        heavyKnockback = false;
        jumpBufferTimer = coyoteTimer = knockbackLockedUntil = 0f;
        awaitingGroundSeparation = false;
        airJumpAvailable = true;
    }

    private bool TryStartDash()
    {
        if (IsDashing || Time.time < nextDashTime) return false;
        dashSign = Mathf.Abs(horizontalInput) > 0.01f ? Mathf.Sign(horizontalInput) : Mathf.Sign(transform.localScale.x);
        dashRemaining = dashDuration;
        nextDashTime = Time.time + dashCooldown;
        return true;
    }

    private bool TryJump()
    {
        bool groundJump = coyoteTimer > 0f;
        if (!groundJump && !airJumpAvailable) return false;
        if (!groundJump) airJumpAvailable = false;
        coyoteTimer = 0f;
        awaitingGroundSeparation = true;
        Vector2 right = transform.right;
        rb.linearVelocity = right * Vector2.Dot(rb.linearVelocity, right) + (Vector2)transform.up * (ShopJumpSpeed * localGravity.JumpFactor);
        return true;
    }

    /// <summary>True if a solid collider is directly in front of the player in the given direction.</summary>
    private bool IsWallAhead(Vector2 direction)
    {
        if (bodyCollider == null) return false;
        int count = bodyCollider.Cast(direction, wallFilter, castHits, wallCheckDistance);
        for (int i = 0; i < count; i++)
        {
            // Only count surfaces that actually face us (walls), not floor/ceiling we graze.
            if (Vector2.Dot(castHits[i].normal, -direction) > 0.7f) return true;
        }
        return false;
    }

    private void AlignToGravity()
    {
        float targetAngle = localGravity.Adjustment.Angle;
        if (Mathf.Approximately(Mathf.DeltaAngle(rb.rotation, targetAngle), 0f)) return;

        // The fixed-step gravity adjustment also drives the feet, controls and collider orientation.
        rb.rotation = targetAngle;
        transform.rotation = Quaternion.Euler(0f, 0f, targetAngle);

        if (resolveOverlapAfterRotation) ResolveWallOverlap(rb, bodyCollider, wallFilter, overlapHits);
    }

    /// <summary>
    /// After the snap rotation the collider can stick a little into a wall (it is not square),
    /// which makes the physics shove the player out sideways. Push it out cleanly instead.
    /// </summary>
    internal static void ResolveWallOverlap(Rigidbody2D rb, Collider2D bodyCollider, ContactFilter2D wallFilter, Collider2D[] overlapHits)
    {
        if (bodyCollider == null) return;
        Physics2D.SyncTransforms();   // the collider must use the new rotation for the queries below

        Vector2 totalPush = Vector2.zero;
        for (int iteration = 0; iteration < 3; iteration++)
        {
            int count = bodyCollider.Overlap(wallFilter, overlapHits);
            bool moved = false;
            for (int i = 0; i < count; i++)
            {
                ColliderDistance2D distance = bodyCollider.Distance(overlapHits[i]);
                if (!distance.isValid || !distance.isOverlapped) continue;
                // Moving our closest point (A) onto the wall's point (B) separates the two.
                Vector2 push = distance.pointB - distance.pointA;
                rb.position += push;
                totalPush += push;
                Physics2D.SyncTransforms();
                moved = true;
            }
            if (!moved) break;
        }

        // Remove only the velocity that points back into the wall we were pushed out of.
        if (totalPush.sqrMagnitude > 0.0001f)
        {
            Vector2 outward = totalPush.normalized;
            float into = Vector2.Dot(rb.linearVelocity, outward);
            if (into < 0f) rb.linearVelocity -= outward * into;
        }
    }

    // Unsubscribes so the event doesn't point at a destroyed object.
    private void OnDestroy()
    {
        if (health != null) health.Damaged -= OnHit;
        moveAction?.Dispose();
        jumpAction?.Dispose();
        dashAction?.Dispose();
    }

    // Pushes away from the hit source and locks movement input briefly.
    private void OnHit(DamageInfo info)
    {
        if (info.knockbackForce <= 0f) return;
        dashRemaining = 0f;

        Vector2 direction = ((Vector2)transform.position - info.sourcePosition).normalized;
        rb.linearVelocity = Vector2.zero;   // cancel current motion so the push is consistent
        rb.AddForce(direction * (info.knockbackForce * localGravity.KnockbackFactor), ForceMode2D.Impulse);
        heavyKnockback = info.heavyKnockbackSeconds > 0;
        heavyDirection = direction;
        knockbackLockedUntil = Time.time + (heavyKnockback ? info.heavyKnockbackSeconds : knockbackLockDuration);
    }

    private void OnCollisionEnter2D(Collision2D hit) => CheckHeavyContact(hit);
    private void OnCollisionStay2D(Collision2D hit) => CheckHeavyContact(hit);

    private void CheckHeavyContact(Collision2D hit)
    {
        if (!heavyKnockback || (groundLayer.value & (1 << hit.gameObject.layer)) == 0) return;
        for (int i = 0; i < hit.contactCount; i++)
        {
            Vector2 normal = hit.GetContact(i).normal;
            // Do not cancel an outgoing impulse against the surface it launches from.
            if (Vector2.Dot(heavyDirection, normal) > .05f) continue;
            if (Vector2.Dot(normal, -localGravity.Down) > .5f || Vector2.Dot(heavyDirection, normal) < -.05f)
            {
                StopHeavyKnockback();
                break;
            }
        }
    }

    private void StopHeavyKnockback()
    {
        heavyKnockback = false;
        knockbackLockedUntil = 0;
        rb.linearVelocity = Vector2.zero;
    }

    private void OnDrawGizmosSelected()
    {
        if (groundCheck == null) return;
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(groundCheck.position, groundCheckRadius);
    }
}
