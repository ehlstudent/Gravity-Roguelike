using UnityEngine;
using UnityEngine.SceneManagement;
using GravityRoguelike.VFX;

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
    private SpriteRenderer halo;
    public bool Locked { get; private set; }
    public void SetLocked(bool locked)
    {
        Locked = locked;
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

    // The demo supplies a physics-validated arrival after generating its static cave.
    public bool Used => isLoading;
    public void SetSameSceneArrival(Vector2 position)
    {
        sameSceneArrival = position;
        isLoading = false;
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
        if (Locked || isLoading || player == null) return;

        if (sameSceneArrival.HasValue)
        {
            isLoading = true; // One-way showcase portal.
            var body = player.GetComponent<Rigidbody2D>();
            var gravity = GravityRotator.Instance;
            gravity.Rotate(-gravity.GravityAngle);
            player.ResetPortalMotion();
            body.rotation = 0f;
            body.position = sameSceneArrival.Value;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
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
