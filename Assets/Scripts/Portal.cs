using UnityEngine;
using GravityRoguelike.World;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Collider2D))]
public class Portal : MonoBehaviour
{
    // Remembers which spawn point the next scene should use.
    // Static, so it survives the scene change.
    public static string NextSpawnId;

    // Static values can survive between Play sessions in the editor (when "Reload Domain"
    // is turned off). Clear it every time Play starts so a stale ID can't teleport the player.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        NextSpawnId = null;
    }

    [Header("Destination")]
    [SerializeField] private string targetSceneName;   // must be added to File > Build Profiles / Build Settings
    [SerializeField] private string targetSpawnId;     // ID of a SpawnPoint in the target scene

    private bool isLoading;
    private Vector2? sameSceneArrival;
    public bool Locked { get; private set; }
    public void SetLocked(bool locked)
    {
        Locked = locked;
        var visual = GetComponent<SpriteRenderer>();
        if (visual != null) visual.color = locked ? new Color(1f, .12f, .12f) : new Color(.7f, .25f, 1f);
    }

    // The demo supplies a physics-validated arrival after generating its static cave.
    public bool Used => isLoading;
    public void SetSameSceneArrival(Vector2 position)
    {
        sameSceneArrival = position;
        isLoading = false;
    }

    public EncounterType Destination { get; private set; }
    public Color Tint => Destination switch
    {
        EncounterType.Hard => new Color(1f, .22f, .35f),
        EncounterType.Merchant => new Color(1f, .85f, .15f),
        EncounterType.Boss => new Color(1f, .46f, .08f),
        _ => new Color(.74f, .39f, 1f)
    };
    public string Caption => Destination switch
    {
        EncounterType.Hard => "Schwer",
        EncounterType.Merchant => "Händler",
        EncounterType.Boss => "Boss",
        _ => "Normal"
    };

    private bool choice;
    public void PrepareChoice(EncounterType type, Vector2 arrival)
    {
        choice = true;
        Destination = type;
        SetSameSceneArrival(arrival);
        SetLocked(false);
        var visual = GetComponent<SpriteRenderer>();
        if (visual != null) visual.color = Tint;
    }

    public bool CanEnter(PlayerController2D player) =>
        choice && !Locked && !Used && isActiveAndEnabled && player != null &&
        GetComponent<Collider2D>().Distance(player.GetComponent<BoxCollider2D>()).isOverlapped;

    public void Travel(PlayerController2D player, float arrivalAngle = 0f)
    {
        isLoading = true;
        var body = player.GetComponent<Rigidbody2D>();
        var gravity = GravityRotator.Instance;
        gravity.Rotate(arrivalAngle - gravity.GravityAngle);
        body.rotation = arrivalAngle;
        body.position = sameSceneArrival.Value;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
    }

    private void Reset()
    {
        // Runs when the component is added: make the collider a trigger automatically
        GetComponent<Collider2D>().isTrigger = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        // Identify the player by its component instead of a tag string.
        // GetComponentInParent also works if the collider sits on a child object.
        var player = other.GetComponentInParent<PlayerController2D>();
        if (choice || Locked || isLoading || player == null) return;

        if (sameSceneArrival.HasValue)
        {
            Travel(player);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(targetSceneName))
        {
            Debug.LogError($"Portal: scene '{targetSceneName}' is not in the Build Settings (or the name is misspelled).", this);
            return;
        }

        isLoading = true;                 // prevents loading twice if several colliders trigger at once
        NextSpawnId = targetSpawnId;
        SceneManager.LoadScene(targetSceneName);
    }
}
