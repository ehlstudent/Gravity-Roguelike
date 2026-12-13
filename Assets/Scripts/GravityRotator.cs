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
    // vector (e.g. (0,-1)). Used by enemies (bat)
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
        GravityChanged = null; // reset event used by enemies (bat)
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
    [Tooltip("Minimum time between two rotations, in seconds.")]
    [SerializeField] private float cooldown = 1f;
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
    private Vector2 defaultGravity;
    private float gravityStrength;
    private float cooldownTimer;
    private GravityBody followedBody;
    public static event System.Action<RoomGravityField, int, Vector2Int> SectionRotated;
    public void BindPlayer(PlayerController2D target)
    {
        player = target;
        followedBody = target.GetComponent<GravityBody>();
        cooldownTimer = 0f;
    }

    /// <summary>Seconds until the next rotation is allowed (0 = ready). Useful for UI.</summary>
    public float TurnCooldown => cooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);

    /// <summary>0..1, 1 = ready. Useful for a cooldown bar.</summary>
    public float CooldownProgress => cooldown > 0f ? 1f - CooldownRemaining / cooldown : 1f;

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

        // Q: room turns counterclockwise, E: room turns clockwise. Gamepad: shoulder buttons.
        rotateLeftAction = new InputAction("RotateLeft", InputActionType.Button);
        rotateLeftAction.AddBinding("<Keyboard>/q");
        rotateLeftAction.AddBinding("<Gamepad>/leftShoulder");

        rotateRightAction = new InputAction("RotateRight", InputActionType.Button);
        rotateRightAction.AddBinding("<Keyboard>/e");
        rotateRightAction.AddBinding("<Gamepad>/rightShoulder");
    }

    private void Start()
    {
        if (player == null) player = FindFirstObjectByType<PlayerController2D>();
        if (logRotations)
            Debug.Log($"GravityRotator active (Q = left, E = right). Player found: {(player != null ? player.name : "none")}.", this);
    }

    private void OnEnable()
    {
        rotateLeftAction?.Enable();
        rotateRightAction?.Enable();
    }

    private void OnDisable()
    {
        rotateLeftAction?.Disable();
        rotateRightAction?.Disable();
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        // Physics2D.gravity is global: reset it so the next scene starts with normal gravity.
        Physics2D.gravity = defaultGravity;
        Instance = null;
    }

    private void Update()
    {
        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;

        bool leftPressed = rotateLeftAction.WasPressedThisFrame();
        bool rightPressed = rotateRightAction.WasPressedThisFrame();
        if (!leftPressed && !rightPressed) return;

        // Presses during the cooldown (or in the air, if required) are ignored, but reported for feedback.
        if (cooldownTimer > 0f)
        {
            RotationBlocked?.Invoke(cooldownTimer);
            return;
        }
        if (Time.timeScale <= 0f || GravityRoguelike.UI.FrontEndMenu.BlocksGameplay) return;
        if (followedBody != null && followedBody.isActiveAndEnabled)
        {
            followedBody.Sample();
            var field = followedBody.Field;
            if (field != null)
            {
                field.Rotate(followedBody.Section, leftPressed);
                followedBody.Sample();
                Vector2Int down = Vector2Int.RoundToInt(followedBody.Down);
                cooldownTimer = cooldown;
                SectionRotated?.Invoke(field, followedBody.Section, down);
                GravityChanged?.Invoke(down);
                return;
            }
        }
        if (onlyWhenGrounded && player != null && !player.IsGrounded)
        {
            RotationBlocked?.Invoke(0f);
            return;
        }

        if (leftPressed) Rotate(-stepAngle);
        else Rotate(stepAngle);
    }

    /// <summary>Rotates the gravity by the given angle in degrees.</summary>
    public void Rotate(float degrees)
    {
        // Portal arrivals and run resets request a legacy global reset. Fields keep their own state.
        if (RoomGravityField.HasFields) return;
        GravityAngle = Mathf.Repeat(GravityAngle + degrees, 360f);

        Vector2 down = GravityRotation * Vector2.down;
        // Remove tiny floating-point errors for the usual 90-degree steps.
        down = new Vector2(Mathf.Round(down.x * 1000f) / 1000f, Mathf.Round(down.y * 1000f) / 1000f);
        Physics2D.gravity = down * gravityStrength;

        cooldownTimer = cooldown;
        GravityChanged?.Invoke(Vector2Int.RoundToInt(down));   // tell listeners (bats, etc.)
        if (logRotations) Debug.Log($"Gravity rotated: angle {GravityAngle}, gravity {Physics2D.gravity}.", this);
    }
}