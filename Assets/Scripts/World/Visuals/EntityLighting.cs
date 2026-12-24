using GravityRoguelike.Economy;
using GravityRoguelike.Items;
using GravityRoguelike.VFX;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityRoguelike.World.Visuals
{
    /// <summary>
    /// Gives everything important its own glow in the dark run, without touching any prefab:
    /// enemies and gold get an emissive outline (cheap), portals, item pickups and the boss get a
    /// pulsing light, sleeping bats show as faint silhouettes. Looks for new objects a few times
    /// per second, so spawned enemies and drops are covered too. Adds itself to every scene; place
    /// one by hand to tune the colours in the Inspector.
    /// </summary>
    public sealed class EntityLighting : MonoBehaviour
    {
        [Header("Mood")]
        [Tooltip("Every outline and light colour is pulled toward this colour, so nothing glows plain white.")]
        [SerializeField] private Color moodColor = new Color(0.45f, 0.25f, 0.85f);
        [Tooltip("0 = original colours, 1 = everything in the mood colour.")]
        [SerializeField, Range(0f, 1f)] private float moodStrength = 0.5f;

        [Header("Enemy outlines")]
        [SerializeField] private Color batColor = new Color(1f, 0.25f, 0.3f);
        [SerializeField] private Color slimeColor = new Color(0.3f, 0.9f, 1f);
        [SerializeField] private Color walkerColor = new Color(1f, 0.6f, 0.2f);
        [SerializeField] private Color bossColor = new Color(1f, 0.3f, 0.9f);
        [SerializeField] private Color otherEnemyColor = new Color(0.7f, 0.6f, 1f);
        [SerializeField, Range(0f, 1f)] private float enemyOutlineAlpha = 0.35f;

        [Header("Boss light")]
        [SerializeField, Min(0f)] private float bossLightIntensity = 0.8f;
        [SerializeField, Min(0.1f)] private float bossLightRadius = 6f;

        [Header("Portals")]
        [SerializeField, Min(0f)] private float portalOpenIntensity = 1f;
        [SerializeField, Min(0f)] private float portalLockedIntensity = 0.4f;
        [Tooltip("Second light of the room: draws the eye to the exit.")]
        [SerializeField, Min(0.1f)] private float portalRadius = 8f;
        [Tooltip("Portals light the room like a real light source, with wall shadows.")]
        [SerializeField] private bool portalShadows = true;

        [Header("Pickups")]
        [SerializeField, Min(0f)] private float itemLightIntensity = 0.6f;
        [SerializeField, Min(0.1f)] private float itemLightRadius = 2f;
        [Tooltip("Gold gets an outline only: there can be many coins, and lights are expensive.")]
        [SerializeField] private Color goldColor = new Color(1f, 0.8f, 0.3f);
        [SerializeField, Range(0f, 1f)] private float goldOutlineAlpha = 0.3f;

        private const float ScanInterval = 0.3f;
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoading()
        {
            SceneManager.sceneLoaded -= AddToScene; // Safe when domain reload is off.
            SceneManager.sceneLoaded += AddToScene;
        }

        private static void AddToScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (FindAnyObjectByType<EntityLighting>(FindObjectsInactive.Include) != null) return;
            new GameObject("Entity Lighting").AddComponent<EntityLighting>();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + ScanInterval;
            foreach (var enemy in FindObjectsByType<Enemy>(FindObjectsSortMode.None)) Setup(enemy);
            foreach (var portal in FindObjectsByType<Portal>(FindObjectsSortMode.None)) Setup(portal);
            foreach (var item in FindObjectsByType<ItemPickup>(FindObjectsSortMode.None)) Setup(item);
            foreach (var gold in FindObjectsByType<GoldPickup>(FindObjectsSortMode.None)) Setup(gold);
        }

        private void Setup(Enemy enemy)
        {
            if (enemy.TryGetComponent<EmissiveOutline>(out _)) return;
            var outline = enemy.gameObject.AddComponent<EmissiveOutline>();
            outline.alpha = enemyOutlineAlpha;
            // Most specific type first: ShadowSlimeEnemy derives from WalkerEnemy.
            switch (enemy)
            {
                case VoidBatBoss _:
                    outline.color = Mood(bossColor);
                    AddLight(enemy.gameObject, Mood(bossColor), bossLightIntensity, bossLightRadius, Vector2.zero);
                    break;
                case BatEnemy bat:
                    outline.color = Mood(batColor);
                    outline.silhouetteWhen = () => bat != null && bat.IsHanging;
                    break;
                case BatBehaviour _: outline.color = Mood(batColor); break;
                case ShadowSlimeEnemy _: outline.color = Mood(slimeColor); break;
                case WalkerEnemy _: outline.color = Mood(walkerColor); break;
                default: outline.color = Mood(otherEnemyColor); break;
            }
        }

        private void Setup(Portal portal)
        {
            if (portal.TryGetComponent<ObjectLight>(out _)) return;
            var visual = portal.GetComponent<SpriteRenderer>();
            Vector2 centre = visual != null && visual.sprite != null ? (Vector2)visual.sprite.bounds.center : Vector2.zero;
            var light = AddLight(portal.gameObject, Color.white, portalOpenIntensity, portalRadius, centre);
            // Follows the portal: red and dim while locked, its destination colour and bright once open.
            light.colorSource = () => Mood(visual != null ? visual.color : Color.white);
            light.intensitySource = () => portal != null && portal.Locked ? portalLockedIntensity : portalOpenIntensity;
            light.shadows = portalShadows;
            light.pulseAmount = 0.08f; // A light source the room depends on should not flicker much.
        }

        private void Setup(ItemPickup item)
        {
            if (item.TryGetComponent<ObjectLight>(out _)) return;
            AddLight(item.gameObject, Mood(VfxAssets.RarityColor(item.Type)), itemLightIntensity, itemLightRadius, Vector2.zero);
        }

        private void Setup(GoldPickup gold)
        {
            if (gold.TryGetComponent<EmissiveOutline>(out _)) return;
            // The visible coin is a child made when the coin is launched; until then, try again next scan.
            Transform coin = gold.transform.Find("Spinning coin");
            if (coin == null || !coin.TryGetComponent(out SpriteRenderer view)) return;
            var outline = gold.gameObject.AddComponent<EmissiveOutline>();
            outline.target = view;
            outline.color = Mood(goldColor);
            outline.alpha = goldOutlineAlpha;
        }

        private Color Mood(Color original)
        {
            Color mixed = Color.Lerp(original, moodColor, moodStrength);
            mixed.a = original.a;
            return mixed;
        }

        private static ObjectLight AddLight(GameObject owner, Color color, float intensity, float radius, Vector2 offset)
        {
            var light = owner.AddComponent<ObjectLight>();
            light.color = color;
            light.intensity = intensity;
            light.outerRadius = radius;
            light.innerRadius = radius * 0.1f;
            light.offset = offset;
            return light;
        }
    }
}
