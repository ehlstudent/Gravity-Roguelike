using System;
using System.Collections.Generic;
using GravityRoguelike.VFX;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace GravityRoguelike.World.Visuals
{
    /// <summary>
    /// Gives the visible room its mood: tints the tiles with a RoomTheme, adds two parallax layers of rock
    /// silhouettes and floating debris, slow fog and dust that drifts along gravity. Everything is built from
    /// the room's bounds and seed when the player enters it, so it fits every generated room. Adds itself to
    /// every scene with a ProceduralGameplayDemo; place one by hand to assign themes or tune it.
    /// </summary>
    [DefaultExecutionOrder(1050)] // After the camera has moved.
    public sealed class AtmosphereDirector : MonoBehaviour
    {
        [Tooltip("Picked by room depth: the first for the first rooms, then the next; the last repeats. Empty: built-in themes.")]
        [SerializeField] private RoomTheme[] themes;
        [Tooltip("Rooms per theme before the next one starts.")]
        [SerializeField, Min(1)] private int roomsPerTheme = 2;

        [Header("Parallax")]
        [Tooltip("How much the far rock layer moves with the camera. 1 = fixed on screen (very far), 0 = fixed in the room.")]
        [SerializeField, Range(0f, 1f)] private float farRocksFollow = 0.85f;
        [SerializeField, Range(0f, 1f)] private float debrisFollow = 0.6f;

        [Header("Fog")]
        [SerializeField, Min(0)] private int fogBlobs = 7;
        [SerializeField, Min(0f)] private float fogDriftSpeed = 0.15f;

        [Header("Dust")]
        [Tooltip("Particles per square world unit of room area.")]
        [SerializeField, Min(0f)] private float dustDensity = 0.05f;
        [Tooltip("How fast dust drifts along the gravity (units per second).")]
        [SerializeField, Min(0f)] private float dustDrift = 0.25f;

        [Header("Black hole")]
        [Tooltip("The black hole swallows light: clouds, parallax, fog and dust are not drawn on and close around it.")]
        [SerializeField] private bool clearAroundBlackHole = true;
        [Tooltip("Size of the cleared circle, in black hole radii (1 = exactly the black hole).")]
        [SerializeField, Min(0.5f)] private float voidRadius = 1.4f;
        [Tooltip("Also cut the cave's background tiles there. Off: the cave back wall stays closed.")]
        [SerializeField] private bool clearBackgroundTiles;

        // Sorting orders in the Default layer: sky -400, black hole -300, clouds -250,
        // background tiles -200, walls 0. The atmosphere sits between the black hole and the walls.
        private const int FarRocksOrder = -240, DebrisOrder = -225, FogOrder = -195, DustOrder = -190;
        private const float CheckInterval = 0.25f;

        /// <summary>
        /// Gravity direction at a world position, used for the dust drift. Once fractured rooms (PR #103) are on
        /// main, set this to RoomGravityField.DownAt so dust follows each section's gravity.
        /// </summary>
        public static Func<Vector2, Vector2> DownAt = _ =>
            Physics2D.gravity.sqrMagnitude > 0f ? Physics2D.gravity.normalized : Vector2.down;

        private sealed class Layer
        {
            public SpriteRenderer Renderer;
            public float Follow;
            public Vector2 Offset;
        }

        private sealed class FogBlob
        {
            public Transform Transform;
            public Vector2 Home;
            public float Phase;
        }

        private ProceduralGameplayDemo demo;
        private CosmicTilemapVisuals tiles;
        private RoomData shownRoom;
        private Transform roomRoot;
        private Rect roomRect;
        private readonly List<Layer> layers = new List<Layer>();
        private readonly List<FogBlob> fog = new List<FogBlob>();
        private ParticleSystem dust;
        private Vector2 dustDirection;
        private float nextCheck;
        private RoomTheme[] defaults;
        private readonly Dictionary<Tilemap, Color> originalTints = new Dictionary<Tilemap, Color>();

        private SpriteMask voidMask;
        private float shownVoidRadius;
        private static Sprite farRocksSprite, debrisSprite, voidSprite;
        private static Material dustMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoading()
        {
            SceneManager.sceneLoaded -= AddToScene; // Safe when domain reload is off.
            SceneManager.sceneLoaded += AddToScene;
        }

        private static void AddToScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            if (FindAnyObjectByType<AtmosphereDirector>(FindObjectsInactive.Include) != null) return;
            if (FindAnyObjectByType<ProceduralGameplayDemo>(FindObjectsInactive.Include) == null) return;
            new GameObject("Atmosphere Director").AddComponent<AtmosphereDirector>();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckInterval;
            if (demo == null) demo = FindAnyObjectByType<ProceduralGameplayDemo>();
            if (tiles == null) tiles = FindAnyObjectByType<CosmicTilemapVisuals>();
            RoomData room = demo != null ? demo.CurrentRoom : null;
            if (room != shownRoom) Show(room);
            UpdateVoid();
            if (dust != null) UpdateDustDirection();
        }

        private void LateUpdate()
        {
            if (roomRoot == null) return;
            Camera view = Camera.main;
            Vector2 camera = view != null ? (Vector2)view.transform.position : roomRect.center;
            // World-upright: when the camera turns with gravity the layers turn on screen like the cave does.
            foreach (var layer in layers)
            {
                Vector2 position = roomRect.center + (camera - roomRect.center) * layer.Follow + layer.Offset;
                layer.Renderer.transform.SetPositionAndRotation(position, Quaternion.identity);
            }
            float time = Time.time * fogDriftSpeed;
            foreach (var blob in fog)
                blob.Transform.position = blob.Home + new Vector2(Mathf.Sin(time + blob.Phase), Mathf.Cos(time * 0.7f + blob.Phase)) * 1.5f;
        }

        private void OnDestroy()
        {
            Clear();
            RestoreTints();
        }

        private void Show(RoomData room)
        {
            Clear();
            shownRoom = room;
            if (room == null || demo == null || !demo.TryGetCurrentRoomWorldPosition(out Vector2 center)
                || !demo.TryGetLootBounds(center, out roomRect))
            {
                RestoreTints();
                return;
            }

            RoomTheme theme = ThemeFor(demo.CurrentRoomIndex);
            ApplyTints(theme);
            roomRoot = new GameObject("Room Atmosphere").transform;
            roomRoot.SetParent(transform, false);
            var random = new System.Random(room.Seed);
            CreateLayer("Far Rocks", FarRocksSprite(), theme.farRocks, FarRocksOrder, farRocksFollow, random);
            CreateLayer("Floating Debris", DebrisSprite(), theme.debris, DebrisOrder, debrisFollow, random);
            CreateFog(theme, random);
            CreateDust(theme);
            LateUpdate(); // Place everything before the first frame is drawn.
        }

        private void Clear()
        {
            layers.Clear();
            fog.Clear();
            dust = null;
            if (roomRoot != null) Destroy(roomRoot.gameObject);
            roomRoot = null;
        }

        private RoomTheme ThemeFor(int depth)
        {
            if (defaults == null) defaults = RoomTheme.Defaults();
            RoomTheme[] list = themes != null && themes.Length > 0 ? themes : defaults;
            RoomTheme theme = list[Mathf.Clamp(depth / roomsPerTheme, 0, list.Length - 1)];
            return theme != null ? theme : defaults[0];
        }

        // ---- Tiles ----

        private void ApplyTints(RoomTheme theme)
        {
            if (tiles == null) return;
            Tint(tiles.Walls, theme.wallTint);
            Tint(tiles.EmbeddedStones, theme.wallTint);
            Tint(tiles.Background, theme.backgroundTint);
        }

        private void Tint(Tilemap tilemap, Color tint)
        {
            if (tilemap == null) return;
            if (!originalTints.TryGetValue(tilemap, out Color original))
                originalTints[tilemap] = original = tilemap.color;
            tilemap.color = original * tint;
        }

        private void RestoreTints()
        {
            foreach (var pair in originalTints)
                if (pair.Key != null) pair.Key.color = pair.Value;
            originalTints.Clear();
        }

        // ---- Parallax ----

        private void CreateLayer(string layerName, Sprite sprite, Color color, int order, float follow, System.Random random)
        {
            var renderer = new GameObject(layerName).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(roomRoot, false);
            renderer.sprite = sprite;
            renderer.sharedMaterial = VfxAssets.GlowMaterial; // Unlit: faint silhouettes even in the dark.
            renderer.color = color;
            renderer.sortingOrder = order;
            renderer.maskInteraction = Swallowed;
            renderer.drawMode = SpriteDrawMode.Tiled;
            // Big enough that the turned camera never sees an edge, wherever it is in the room.
            Camera view = Camera.main;
            float halfHeight = view != null && view.orthographic ? view.orthographicSize : 8f;
            float halfWidth = halfHeight * (view != null ? view.aspect : 16f / 9f);
            float diagonal = Mathf.Sqrt(halfWidth * halfWidth + halfHeight * halfHeight) + 2f;
            Vector2 half = roomRect.size * 0.5f * (1f - follow) + Vector2.one * diagonal;
            renderer.size = half * 2f;
            // Random pattern start per room, so neighbouring rooms do not look identical.
            Vector2 tile = sprite.bounds.size;
            layers.Add(new Layer
            {
                Renderer = renderer,
                Follow = follow,
                Offset = new Vector2((float)random.NextDouble() * tile.x, (float)random.NextDouble() * tile.y)
            });
        }

        // ---- Fog ----

        private void CreateFog(RoomTheme theme, System.Random random)
        {
            for (int i = 0; i < fogBlobs; i++)
            {
                var renderer = new GameObject($"Fog {i + 1}").AddComponent<SpriteRenderer>();
                renderer.transform.SetParent(roomRoot, false);
                renderer.sprite = VfxAssets.SoftCircle;
                renderer.sharedMaterial = VfxAssets.GlowMaterial;
                renderer.color = theme.fog;
                renderer.sortingOrder = FogOrder;
                renderer.maskInteraction = Swallowed;
                float size = Mathf.Lerp(6f, 12f, (float)random.NextDouble());
                renderer.transform.localScale = new Vector3(size * 1.6f, size, 1f); // Wide, flat banks.
                fog.Add(new FogBlob
                {
                    Transform = renderer.transform,
                    Home = new Vector2(Mathf.Lerp(roomRect.xMin, roomRect.xMax, (float)random.NextDouble()),
                        Mathf.Lerp(roomRect.yMin, roomRect.yMax, (float)random.NextDouble())),
                    Phase = (float)random.NextDouble() * Mathf.PI * 2f
                });
            }
        }

        // ---- Dust ----

        private void CreateDust(RoomTheme theme)
        {
            var go = new GameObject("Dust");
            go.transform.SetParent(roomRoot, false);
            go.transform.SetPositionAndRotation(roomRect.center, Quaternion.identity);
            dust = go.AddComponent<ParticleSystem>();
            dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            int count = Mathf.Clamp(Mathf.RoundToInt(roomRect.width * roomRect.height * dustDensity), 30, 500);
            var main = dust.main;
            main.loop = true;
            main.playOnAwake = false;
            main.duration = 8f;
            main.prewarm = true; // The room is already dusty when you arrive.
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.startColor = theme.dust;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count;
            main.gravityModifier = 0f;

            var emission = dust.emission;
            emission.rateOverTime = count / 8f;

            var shape = dust.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(roomRect.width, roomRect.height, 0.01f);

            var velocity = dust.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;

            var noise = dust.noise; // Gentle swirl on top of the drift.
            noise.enabled = true;
            noise.strength = 0.15f;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.15f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var fade = dust.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = DustMaterial();
            renderer.sortingOrder = DustOrder;
            renderer.maskInteraction = Swallowed;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            dustDirection = Vector2.zero;
            UpdateDustDirection();
            dust.Play();
        }

        // Live particles follow a gravity turn at once: the velocity module is not stored per particle.
        private void UpdateDustDirection()
        {
            Vector2 down = DownAt(roomRect.center);
            if (down == dustDirection) return;
            dustDirection = down;
            var velocity = dust.velocityOverLifetime;
            velocity.x = new ParticleSystem.MinMaxCurve(down.x * dustDrift);
            velocity.y = new ParticleSystem.MinMaxCurve(down.y * dustDrift);
            velocity.z = new ParticleSystem.MinMaxCurve(0f); // All three axes must use the same curve mode.
        }

        // Lit, so dust only shows inside the player light: atmospheric instead of noisy.
        private static Material DustMaterial()
        {
            if (dustMaterial != null) return dustMaterial;
            Shader lit = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (lit == null) return dustMaterial = VfxAssets.ParticleMaterial;
            dustMaterial = new Material(lit) { name = "Atmosphere Dust", mainTexture = VfxAssets.SoftCircle.texture };
            return dustMaterial;
        }

        // ---- Black hole void ----

        private SpriteMaskInteraction Swallowed =>
            clearAroundBlackHole ? SpriteMaskInteraction.VisibleOutsideMask : SpriteMaskInteraction.None;

        // A sprite mask on the black hole: it moves and scales with it, so the cleared circle always fits.
        private void UpdateVoid()
        {
            if (!clearAroundBlackHole)
            {
                if (voidMask != null) Destroy(voidMask.gameObject);
                voidMask = null;
                return;
            }
            if (voidMask != null && Mathf.Approximately(shownVoidRadius, voidRadius)) return;
            if (voidMask != null) Destroy(voidMask.gameObject);
            voidMask = null;

            var backdrop = FindAnyObjectByType<BlackHoleBackdrop>();
            Transform hole = backdrop != null ? FindChild(backdrop.transform, "Black Hole") : null;
            if (hole == null) return; // Scenes without the backdrop: nothing to clear.

            // The artwork is 96 px at 16 PPU, i.e. a radius of three local units.
            var disc = FindChild(hole, "Event Horizon and Accretion Disc");
            float holeRadius = disc != null && disc.TryGetComponent(out SpriteRenderer discRenderer) && discRenderer.sprite != null
                ? Mathf.Min(discRenderer.sprite.bounds.extents.x, discRenderer.sprite.bounds.extents.y) : 3f;

            voidMask = new GameObject("Black Hole Void (mask)").AddComponent<SpriteMask>();
            voidMask.transform.SetParent(hole, false);
            voidMask.sprite = VoidSprite();
            voidMask.alphaCutoff = 0.5f;
            float diameter = holeRadius * voidRadius * 2f;
            voidMask.transform.localScale = Vector3.one * (diameter / voidMask.sprite.bounds.size.x);
            // Only what lies between the black hole (-300) and the walls (0) is swallowed.
            voidMask.isCustomRangeActive = true;
            voidMask.backSortingOrder = -299;
            voidMask.frontSortingOrder = -1;
            shownVoidRadius = voidRadius;

            // The backdrop's own clouds sit in front of the black hole too.
            foreach (var cloud in backdrop.GetComponentsInChildren<SpriteRenderer>(true))
                if (cloud.sortingOrder > -300 && !cloud.transform.IsChildOf(hole))
                    cloud.maskInteraction = SpriteMaskInteraction.VisibleOutsideMask;
            if (clearBackgroundTiles && tiles != null && tiles.Background != null
                && tiles.Background.TryGetComponent(out TilemapRenderer backgroundRenderer))
                backgroundRenderer.maskInteraction = SpriteMaskInteraction.VisibleOutsideMask;
        }

        private static Transform FindChild(Transform root, string childName)
        {
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == childName) return child;
            return null;
        }

        // Pixel circle to match the art style; the mask cuts at its edge.
        private static Sprite VoidSprite()
        {
            if (voidSprite != null) return voidSprite;
            const int size = 48;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Black Hole Void",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            float radius = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - radius, dy = y + 0.5f - radius;
                if (dx * dx + dy * dy <= radius * radius) pixels[y * size + x] = new Color32(255, 255, 255, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return voidSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        // ---- Generated pixel art (tileable in all directions, white, tinted by the theme) ----

        private static Sprite FarRocksSprite() =>
            farRocksSprite != null ? farRocksSprite : farRocksSprite = TileableRocks("Far Rocks", 128, 9, 5, 14, 9137);

        private static Sprite DebrisSprite() =>
            debrisSprite != null ? debrisSprite : debrisSprite = TileableRocks("Floating Debris", 128, 26, 1, 3, 4211);

        private static Sprite TileableRocks(string textureName, int size, int count, int minRadius, int maxRadius, int seed)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = textureName,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            var pixels = new Color32[size * size];
            var random = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                int cx = random.Next(size), cy = random.Next(size);
                int radius = random.Next(minRadius, maxRadius + 1);
                for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    // Ragged edge: each pixel's cutoff varies a little, so rocks are not perfect circles.
                    int x = ((cx + dx) % size + size) % size, y = ((cy + dy) % size + size) % size;
                    float rough = 0.7f + 0.3f * Hash(x, y, seed);
                    if (dx * dx + dy * dy > radius * radius * rough) continue;
                    // Slightly darker lower half gives the silhouettes a hint of volume.
                    byte shade = (byte)(dy < 0 ? 200 : 255);
                    pixels[y * size + x] = new Color32(shade, shade, shade, 255);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 8f, 0, SpriteMeshType.FullRect);
        }

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 144269504);
                h = (h ^ (h >> 13)) * 1274126177;
                return (h ^ (h >> 16)) / (float)uint.MaxValue;
            }
        }
    }
}
