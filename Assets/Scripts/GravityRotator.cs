using GravityRoguelike.Economy;
using UnityEngine;
using GravityRoguelike.World;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Rotates the global 2D gravity in 90-degree steps (default: Q left, E right).
/// The player aligns itself to the gravity, and CameraFollow2D rotates along,
/// so on screen it looks as if the room itself is rotating.
/// Created automatically in every scene that contains a PlayerController2D;
/// add one by hand only if you want to change its Inspector settings.
/// </summary>
public class GravityRotator : MonoBehaviour
{
    public static GravityRotator Instance { get; private set; }

    // Raised after every gravity rotation; passes the new gravity direction as a unit
    // vector (e.g. (0,-1)) after the direction has changed.
    public static event System.Action<Vector2Int> GravityChanged;

    // Raised when Q/E is pressed but the rotation is not allowed. Passes the remaining
    // cooldown in seconds (0 = blocked because the player is not on the ground). Used by GameVfx.
    public static event System.Action<float> RotationBlocked;

    // Static values can survive between Play sessions in the editor (when "Reload Domain"
    // is turned off), same as in Portal.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        SectionRotated = null;
        OnGravitySwitchRequested = null;
        GravityChanged = null;
        RotationBlocked = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    // Runs once after the first scene has loaded, then again for every scene change.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        EnsureExists();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureExists();

    private static void EnsureExists()
    {
        if (FindFirstObjectByType<GravityRotator>() != null) return;
        if (FindFirstObjectByType<PlayerController2D>() == null) return;   // only scenes with a player
        new GameObject("Gravity Rotator (auto)").AddComponent<GravityRotator>();
    }

    [Header("Rotation")]
    [Tooltip("Degrees per key press. With the camera rotating along, a positive step turns the room clockwise on screen.")]
    [SerializeField] private float stepAngle = 90f;
    public const float DefaultRotationCooldown = 0.5f;
    [Tooltip("Minimum scaled seconds between two successful Q/E rotations.")]
    [UnityEngine.Serialization.FormerlySerializedAs("cooldown")]
    [SerializeField, Min(0)] private float rotationCooldown = DefaultRotationCooldown;
    [SerializeField, Min(0)] private float inputBuffer = .15f;
    [SerializeField] private bool reduceMotion;
    public bool ReduceMotion { get => reduceMotion; set => reduceMotion = value; }
    public float LastRejectedAt { get; private set; } = float.NegativeInfinity;
    public const float DefaultSwitchDelay = 0f;
    [SerializeField, Range(0,3)] private float gravitySwitchDelay = DefaultSwitchDelay;
    [SerializeField] private Key leftKey = Key.Q, rightKey = Key.E, flipKey = Key.X;
    public Key Binding(GravityTurn turn) => turn == GravityTurn.Left ? leftKey : turn == GravityTurn.Right ? rightKey : flipKey;
    public float SwitchDelay => gravitySwitchDelay;
    public static event System.Action<RoomGravityField,int,Vector2Int> OnGravitySwitchRequested;
    private struct Request
    {
        public GravityTurn turn;
        public RoomGravityField field;
        public int section;
        public Vector2Int direction;
        public float degrees;
    }
    private Request? buffered, pending;
    private float remaining;
    private GravityRoguelike.Combat.Health health;
    private Rigidbody2D playerBody;
    private RoomGravityField ExternalField => followedBody != null ? followedBody.Field : null;
    public bool HasPending => pending.HasValue || PendingSection >= 0;
    public RoomGravityField PendingField => pending.HasValue ? pending.Value.field :
        ExternalField != null && ExternalField.BossPendingSection >= 0 ? ExternalField : null;
    public int PendingSection => pending?.section ?? (ExternalField != null ? ExternalField.BossPendingSection : -1);
    public Vector2Int PendingDirection => pending?.direction ?? (ExternalField != null ? ExternalField.BossPendingDirection : Vector2Int.zero);
    public float RemainingDelay => pending.HasValue ? remaining : ExternalField != null ? ExternalField.BossRemainingDelay : 0f;
    public float ChargeProgress => HasPending && SwitchDelay > 0 ? Mathf.Clamp01(1f - RemainingDelay / SwitchDelay) : 1f;

    internal void NotifySectionRequest(RoomGravityField field, int section, Vector2Int direction)
        => OnGravitySwitchRequested?.Invoke(field, section, direction);

    internal void ApplySection(RoomGravityField field, int section, GravityTurn turn, bool playerRequest = false)
    {
        field.Rotate(section, turn);
        Vector2Int direction = RoomGravityField.Axis(RoomGravityField.DirectionAt(field.Configuration, section));
        bool local = followedBody != null && playerBody != null && RoomGravityField.At(playerBody.position) == field;
        if (local) followedBody.Sample();
        SectionRotated?.Invoke(field, section, direction);
        if (playerRequest || (local && followedBody.GravitySection == section)) GravityChanged?.Invoke(direction);
    }
    [Tooltip("If enabled, the gravity can only be rotated while the player is standing on the ground.")]
    [SerializeField] private bool onlyWhenGrounded = false;
    [SerializeField] private PlayerController2D player;   // optional, found automatically
    [Tooltip("Writes a Console message on start and on every rotation, to check that it works.")]
    [SerializeField] private bool logRotations = true;

    /// <summary>0 = normal gravity (down). Positive values rotate the gravity counterclockwise in world space.</summary>
    public float GravityAngle { get; private set; }

    /// <summary>Rotation that turns "normal" up/down into the current up/down.</summary>
    public Quaternion GravityRotation => Quaternion.Euler(0f, 0f, GravityAngle);

    private InputAction rotateLeftAction;
    private InputAction rotateRightAction;
    private InputAction flipAction;
    private Vector2 defaultGravity;
    private float gravityStrength;
    private float cooldownTimer;
    private GravityBody followedBody;
    public static event System.Action<RoomGravityField, int, Vector2Int> SectionRotated;
    public void BindPlayer(PlayerController2D target)
    {
        player = target;
        health = target.GetComponent<GravityRoguelike.Combat.Health>();
        playerBody = target.GetComponent<Rigidbody2D>();
        followedBody = target.GetComponent<GravityBody>();
        cooldownTimer = 0f;
        buffered = pending = null;
        remaining = 0f;
    }

    /// <summary>Seconds until the next rotation is allowed (0 = ready). Useful for UI.</summary>
    public float TurnCooldown => Mathf.Max(rotationCooldown, gravitySwitchDelay);
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);

    /// <summary>0..1, 1 = ready. Useful for a cooldown bar.</summary>
    public float CooldownProgress => TurnCooldown > 0f ? 1f - CooldownRemaining / TurnCooldown : 1f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("GravityRotator: there is already one in this scene; this one is disabled.", this);
            enabled = false;
            return;
        }
        Instance = this;

        // Remember the project gravity so it can be restored when the scene ends.
        defaultGravity = Physics2D.gravity;
        gravityStrength = defaultGravity.magnitude;

        rotateLeftAction = MakeTurnAction("RotateLeft", leftKey);
        rotateLeftAction.AddBinding("<Gamepad>/leftShoulder");
        rotateRightAction = MakeTurnAction("RotateRight", rightKey);
        rotateRightAction.AddBinding("<Gamepad>/rightShoulder");
        flipAction = MakeTurnAction("FlipGravity", flipKey);
    }

    private static InputAction MakeTurnAction(string name, Key key)
    {
        var action = new InputAction(name, InputActionType.Button);
        if (key != Key.None)
        {
            string control = Keyboard.current != null ? Keyboard.current[key].name : key.ToString();
            action.AddBinding("<Keyboard>/" + control);
        }
        return action;
    }

    private void Start()
    {
        if (player == null) player = FindFirstObjectByType<PlayerController2D>();
        if (player != null) BindPlayer(player);
        if (logRotations)
            Debug.Log($"Gravity controls: {leftKey} / {rightKey}, {flipKey} to flip.", this);
    }

    private void OnEnable()
    {
        rotateLeftAction?.Enable();
        rotateRightAction?.Enable();
        flipAction?.Enable();
    }

    private void OnDisable()
    {
        buffered = pending = null;
        remaining = 0f;
        rotateLeftAction?.Disable();
        rotateRightAction?.Disable();
        flipAction?.Disable();
    }

    private void OnDestroy()
    {
        rotateLeftAction?.Dispose();
        rotateRightAction?.Dispose();
        flipAction?.Dispose();
        if (Instance != this) return;
        // Physics2D.gravity is global: reset it so the next scene starts with normal gravity.
        Physics2D.gravity = defaultGravity;
        Instance = null;
    }

    private void Update()
    {
        if (player == null || !player.isActiveAndEnabled || (health != null && health.IsDead))
        {
            buffered = pending = null;
            remaining = 0f;
            return;
        }
        if (Time.timeScale <= 0f || GravityRoguelike.UI.FrontEndMenu.BlocksGameplay) return;
        if (MerchantShopUI.BlocksInput || RunEconomy.Current?.InMerchant == true) return;
        cooldownTimer = Mathf.Max(0f, cooldownTimer - Time.deltaTime);
        if (pending.HasValue)
        {
            remaining = Mathf.Max(0f, remaining - Time.deltaTime);
            var request = pending.Value;
            if (!InRequestRoom(request)) { pending = null; remaining = 0f; }
            else if (remaining <= 0f) Apply(request);
            return;
        }
        GravityTurn? turn = rotateLeftAction.WasPressedThisFrame() ? GravityTurn.Left :
            rotateRightAction.WasPressedThisFrame() ? GravityTurn.Right :
            flipAction.WasPressedThisFrame() ? GravityTurn.Flip : (GravityTurn?)null;
        if (!turn.HasValue && (!buffered.HasValue || cooldownTimer > 0f)) return;
        Request next;
        if (turn.HasValue)
        {
            if (followedBody != null) followedBody.Sample();
            var field = followedBody != null ? followedBody.Field : null;
            if (field == null && RoomGravityField.HasFields) return;
            if (field == null && onlyWhenGrounded && !player.IsGrounded) { RotationBlocked?.Invoke(0f); return; }
            int section = field != null ? followedBody.Section : -1;
            float degrees = turn == GravityTurn.Flip ? 180f : turn == GravityTurn.Left ? -stepAngle : stepAngle;
            Vector2Int dir = field != null ? RoomGravityField.Axis(RoomGravityField.DirectionAt(
                RoomGravityField.Turn(field.Configuration,section,turn.Value),section)) :
                Vector2Int.RoundToInt((Vector2)(Quaternion.Euler(0,0,GravityAngle+degrees)*Vector2.down));
            next = new Request { field=field, section=section, turn=turn.Value, degrees=degrees, direction=dir };
        }
        else next = buffered.Value;
        if (cooldownTimer > 0f)
        {
            if (cooldownTimer <= inputBuffer) buffered = next;
            else if (Time.time - LastRejectedAt >= .5f) LastRejectedAt = Time.time;
            RotationBlocked?.Invoke(cooldownTimer);
            return;
        }
        buffered = null;
        if (!InRequestRoom(next) || (next.section < 0 && onlyWhenGrounded && !player.IsGrounded)) return;
        next.field?.YieldBossRequest(next.section);
        pending = next;
        remaining = SwitchDelay;
        cooldownTimer = TurnCooldown;
        NotifySectionRequest(next.field,next.section,next.direction);
        if (remaining <= 0f && pending.HasValue) Apply(next);
    }

    private bool InRequestRoom(Request request) => request.section < 0 ? !RoomGravityField.HasFields :
        request.field != null && request.field.isActiveAndEnabled &&
        RoomGravityField.At(playerBody.position) == request.field;

    private void Apply(Request request)
    {
        pending = null;
        remaining = 0f;
        if (request.field == null) { ApplyGlobal(request.degrees); return; }
        ApplySection(request.field, request.section, request.turn, true);
    }

    // Portal arrivals and run resets supersede any pending or buffered input.
    public void Rotate(float degrees)
    {
        buffered = pending = null;
        remaining = 0f;
        if (RoomGravityField.HasFields) return;
        cooldownTimer = TurnCooldown;
        ApplyGlobal(degrees);
    }

    private void ApplyGlobal(float degrees)
    {
        GravityAngle = Mathf.Repeat(GravityAngle + degrees, 360f);

        Vector2 down = GravityRotation * Vector2.down;
        // Remove tiny floating-point errors for the usual 90-degree steps.
        down = new Vector2(Mathf.Round(down.x * 1000f) / 1000f, Mathf.Round(down.y * 1000f) / 1000f);
        Physics2D.gravity = down * gravityStrength;

        GravityChanged?.Invoke(Vector2Int.RoundToInt(down));
        if (logRotations) Debug.Log($"Gravity rotated: angle {GravityAngle}, gravity {Physics2D.gravity}.", this);
    }
}
