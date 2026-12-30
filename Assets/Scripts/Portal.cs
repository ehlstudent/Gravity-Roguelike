using UnityEngine;
using GravityRoguelike.World;
using GravityRoguelike.World.Visuals;
using UnityEngine.SceneManagement;
using GravityRoguelike.VFX;

[RequireComponent(typeof(Collider2D))]
public class Portal : MonoBehaviour
{
    // Remembers which spawn point the next scene should use.
    // Static, so it survives the scene change.
    public static string NextSpawnId;

    // Clear stale spawn IDs when Play starts with domain reload disabled.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        NextSpawnId = null;
    }

    [Header("Destination")]
    [SerializeField] private string targetSceneName;
    [SerializeField] private string targetSpawnId;

    private bool isLoading;
    private Vector2? sameSceneArrival;
    private SpriteRenderer halo;
    private bool choice;

    public bool Locked { get; private set; }

    public void SetLocked(bool locked)
    {
        Locked = locked;
        if (TryGetComponent<PortalGravityVisuals>(out var gate))
        {
            gate.SetAppearance(Destination, locked);
            return;
        }
        var visual = GetComponent<SpriteRenderer>();
        if (visual == null) return;

        visual.color = locked ? new Color(1f, .12f, .12f) : new Color(.7f, .25f, 1f);
        if (visual.sprite == null || !Application.isPlaying) return;

        if (halo == null)
        {
            halo = new GameObject("Portal glow").AddComponent<SpriteRenderer>();
            halo.transform.SetParent(transform, false);
            halo.transform.localPosition = visual.sprite.bounds.center;
            Vector2 size = visual.sprite.bounds.size * 2.2f;
            halo.transform.localScale = new Vector3(size.x, size.y, 1f);
            halo.sprite = VfxAssets.SoftCircle;
            halo.sharedMaterial = VfxAssets.GlowMaterial;
            halo.sortingLayerID = visual.sortingLayerID;
            halo.sortingOrder = visual.sortingOrder - 1;
        }

        halo.color = visual.color * new Color(1f, 1f, 1f, locked ? .24f : .52f);
    }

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
        EncounterType.Treasure => new Color(.35f, 1f, .5f),
        EncounterType.Start => new Color(.35f, .85f, 1f),
        EncounterType.Exit => new Color(.9f, .95f, 1f),
        _ => new Color(.74f, .39f, 1f)
    };

    public string Caption => Destination switch
    {
        EncounterType.Hard => "Schwer",
        EncounterType.Merchant => "Händler",
        EncounterType.Boss => "Boss",
        EncounterType.Treasure => "Schatz",
        EncounterType.Start => "Start",
        EncounterType.Exit => "Ausgang",
        _ => "Normal"
    };

    public void PrepareChoice(EncounterType type, Vector2 arrival)
    {
        choice = true;
        Destination = type;
        SetSameSceneArrival(arrival);
        SetLocked(false);

        var visual = GetComponent<SpriteRenderer>();
        if (visual != null && !TryGetComponent<PortalGravityVisuals>(out _)) visual.color = Tint;
    }

    public bool CanEnter(PlayerController2D player) =>
        choice && !Locked && !Used && isActiveAndEnabled && player != null &&
        GetComponent<Collider2D>().Distance(player.GetComponent<BoxCollider2D>()).isOverlapped;

    public void Travel(PlayerController2D player, float arrivalAngle = 0f)
    {
        isLoading = true;
        // Projectiles left in the old room would otherwise keep flying there.
        GravityRoguelike.Combat.ProjectileMotion.ClearRoom(gameObject.scene, player.transform.position);
        var body = player.GetComponent<Rigidbody2D>();
        var gravity = GravityRotator.Instance;

        gravity.Rotate(arrivalAngle - gravity.GravityAngle);
        player.ResetPortalMotion();
        body.rotation = arrivalAngle;
        body.position = sameSceneArrival.Value;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
    }

    private void Reset()
    {
        GetComponent<Collider2D>().isTrigger = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        // Also finds the player when the collider is on a child object.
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

        isLoading = true;
        NextSpawnId = targetSpawnId;
        SceneManager.LoadScene(targetSceneName);
    }
}
