using System;
using System.Collections;
using System.Collections.Generic;
using GravityRoguelike.Items;
using GravityRoguelike.World.Visuals;
using GravityRoguelike.Economy;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;

namespace GravityRoguelike.World
{
    public class ProceduralGameplayDemo : GravityPlacementSettings
    {
        [Tooltip("Repeat the entered seed on launch and on R. Leave off for a fresh seed each run.")]
        [SerializeField] private bool manualSeed;
        [SerializeField] private int seed = 123;
        [Min(0), SerializeField] private int maxWorldGenerationAttempts = 20;
        [Min(0), SerializeField] private int maxRoomPairEvaluations = 30;
        [SerializeField] private RoomTilemapRenderer roomRenderer;
        [SerializeField] private Tilemap map;
        [SerializeField] private PlayerController2D player;
        [SerializeField] private Portal portal;
        [SerializeField] private DemoGoal goal;
        [Tooltip("Optional. Spawns random items in each playable room.")]
        [SerializeField] private ItemSpawner itemSpawner;
        [Tooltip("Visual-only room template. Reads generated tiles without changing their collisions.")]
        [SerializeField] private CosmicTilemapVisuals roomVisuals;
        [SerializeField] private EnemySpawner enemySpawner;
        [SerializeField] private RoomGrid enemyGrid;
        [Tooltip("Optional boss in a seeded random room after the first. Its exit stays locked until defeat.")]
        [SerializeField] private VoidBatBoss bossPrefab;
        private VoidBatBoss boss;
        private Vector2 bossSpawn;
        public VoidBatBoss Boss => boss;

        private bool externalRunFlow;
        private BoxCollider2D spawnFootprint;
        private Vector2[] routeSpawns;
        private GravityEndpointPlacementResult[] routeLegs;
        private int acceptedSeed;

        public bool HasGeneratedMap => routeRooms != null;
        public Vector2 StartSpawnPosition => HasGeneratedMap ? routeSpawns[0]
            : throw new InvalidOperationException("Generate a map before requesting its start spawn.");
        public event Action MapGenerated;
        private BoxCollider2D PlayerFootprint => externalRunFlow ? spawnFootprint : player.GetComponent<BoxCollider2D>();

        /// <summary>Opt in before Start. The fixed prefab collider validates routes without creating a player.</summary>
        public void UseExternalRunFlow(BoxCollider2D footprint)
        {
            if (footprint == null) throw new ArgumentNullException(nameof(footprint));
            if (generating) throw new InvalidOperationException("Cannot change flow during generation.");
            externalRunFlow = true;
            spawnFootprint = footprint;
        }

        [SerializeField] private ShopPoolDefinition merchantPool;
        private bool[] merchantSlots;
        private readonly MerchantStall[] stalls = new MerchantStall[RoomCount];
        private MerchantShopUI shop;
        private RunEconomy economy;
        private GravityRoguelike.Combat.Health boundHealth;
        public bool IsMerchant(int index) => merchantSlots != null && merchantSlots[index];
        public MerchantStall CurrentStall => stalls[CurrentRoomIndex];
        public bool TryGetLootBounds(Vector2 position,out Rect bounds)
        {
            if (routeRooms != null)
                foreach (var room in routeRooms)
                {
                    if (!room.Bounds.Contains((Vector2Int)map.WorldToCell(position))) continue;
                    // Dropped coins belong on the playable side of the solid perimeter.
                    Vector2 min=map.CellToWorld((Vector3Int)(room.Bounds.min+Vector2Int.one));
                    Vector2 max=map.CellToWorld((Vector3Int)(room.Bounds.max-Vector2Int.one));
                    bounds=Rect.MinMaxRect(min.x,min.y,max.x,max.y);
                    return true;
                }
            bounds=default;
            return false;
        }

        private void ResetEconomy()
        {
            if (boundHealth != null) boundHealth.Died -= ResetEconomy;
            boundHealth = null;
            if (economy != null && RunEconomy.Current == economy) RunEconomy.End();
            economy = null;
        }
        private bool generating;
        private string status;
        private ShowcaseRouteClearance clearance;
        public const int RoomCount = 5;
        public int BossRoomIndex { get; private set; } = -1;
        private bool bossDefeated;
        [SerializeField, Min(0)] private int requiredRoomKills = 5;
        private readonly int[] roomKills = new int[RoomCount];
        private readonly Dictionary<Enemy, int> enemyRooms = new Dictionary<Enemy, int>();
        private readonly Portal[] exits = new Portal[RoomCount - 1];
        private readonly SpriteRenderer[] arrivalMarkers = new SpriteRenderer[RoomCount - 1];
        private readonly string[] roomTurns = new string[RoomCount];
        private bool playing;
        private RoomData[] routeRooms;
        private int activeEncounter = -1;
        private CameraFollow2D roomCamera;

        private void EnterRoom(int index)
        {
            activeEncounter = index;
            foreach (var pair in enemyRooms)
                if (pair.Key != null) pair.Key.gameObject.SetActive(pair.Value == index);

            if (roomCamera == null) return;
            RoomData room = routeRooms[index];
            RectInt cells = room.Bounds;
            if (IsMerchant(index))
            {
                cells = MerchantRoomTemplate.Bounds(room);
                cells.position += room.Bounds.min;
            }
            Vector2 min = map.CellToWorld((Vector3Int)cells.min);
            Vector2 max = map.CellToWorld((Vector3Int)cells.max);
            roomCamera.FrameRoom(new Rect(min, max - min), index > 0);
        }

        public int CurrentRoomIndex
        {
            get
            {
                int index = 0;
                while (index < exits.Length && exits[index] != null && exits[index].Used) index++;
                return index;
            }
        }
        public static int SelectBossRoom(int worldSeed) => new System.Random(worldSeed).Next(1, RoomCount);
        public bool ShowPortalObjective => playing && player != null && player.isActiveAndEnabled;
        public bool IsCurrentBossRoom => CurrentRoomIndex == BossRoomIndex;
        public int RemainingRoomKills => Mathf.Max(0, requiredRoomKills - roomKills[CurrentRoomIndex]);
        public bool LevelComplete => goal != null && goal.Complete;
        public bool CurrentExitLocked => CurrentRoomIndex == RoomCount - 1 ? goal.Locked : exits[CurrentRoomIndex].Locked;
        public Vector3 CurrentExitPosition => CurrentRoomIndex == RoomCount - 1 ? goal.transform.position : exits[CurrentRoomIndex].transform.position;
        public Vector3 PlayerPosition => player.transform.position;

        /// <summary>The existing one-way portal route determines the current generated room.</summary>
        public RoomData CurrentRoom => routeRooms != null ? routeRooms[playing ? CurrentRoomIndex : 0] : null;

        /// <summary>Converts the room's grid bounds to a world-space centre, including Grid scale.</summary>
        public bool TryGetCurrentRoomWorldPosition(out Vector2 position)
        {
            RoomData room = CurrentRoom;
            position = Vector2.zero;
            if (room == null) return false;
            RectInt bounds = room.Bounds;
            position = (map.CellToWorld(new Vector3Int(bounds.xMin, bounds.yMin, 0))
                + map.CellToWorld(new Vector3Int(bounds.xMax, bounds.yMax, 0))) * 0.5f;
            return true;
        }

        private void Start()
        {
            if (GetComponent<GravityRoguelike.UI.PortalObjectiveHUD>() == null)
                gameObject.AddComponent<GravityRoguelike.UI.PortalObjectiveHUD>();
            if (roomVisuals != null) roomVisuals.BindTo(map);
            if (!externalRunFlow) StartCoroutine(GenerateMap());
        }

        private void Update()
        {
            if (playing && activeEncounter != CurrentRoomIndex) EnterRoom(CurrentRoomIndex);
            if (playing && economy != null && economy.Room != CurrentRoomIndex)
            {
                economy.Enter(CurrentRoomIndex,IsMerchant(CurrentRoomIndex));
                if (economy.InMerchant)
                {
                    var rotation = GravityRotator.Instance;
                    if (rotation != null && rotation.GravityAngle != 0) rotation.Rotate(-rotation.GravityAngle);
                    shop.Arrive();
                }
            }
            if (playing && boss != null && CurrentRoomIndex == BossRoomIndex) boss.ActivateEncounter();
            if (!MerchantShopUI.BlocksInput && !externalRunFlow && !generating && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                StartCoroutine(GenerateMap());
        }

        /// <summary>Runs the unchanged seeded placement/HDPCG pipeline; completes before MapGenerated fires.</summary>
        public IEnumerator GenerateMap()
        {
            if (generating) throw new InvalidOperationException("Map generation is already running.");
            if (roomVisuals != null) roomVisuals.BindTo(map);
            ResetEconomy();
            foreach (var stall in stalls) if (stall != null) Destroy(stall.gameObject);
            Array.Clear(stalls,0,stalls.Length);
            generating = true;
            ClearRoomKills();
            ClearBoss();
            playing = false;
            routeRooms = null;
            if (enemySpawner != null) enemySpawner.Clear();
            if (roomVisuals != null) roomVisuals.SetDecorationExclusions();
            if (player != null) player.gameObject.SetActive(false);
            portal.gameObject.SetActive(false);
            goal.gameObject.SetActive(false);
            exits[0] = portal;
            for (int i = 1; i < exits.Length; i++)
                if (exits[i] == null) exits[i] = Instantiate(portal, portal.transform.parent);
            foreach (var exit in exits) exit.gameObject.SetActive(false);
            foreach (var marker in arrivalMarkers)
                if (marker != null) marker.enabled = false;
            goal.ResetGoal();
            var gravity = GravityRotator.Instance;
            if (gravity != null)
            {
                gravity.Rotate(-gravity.GravityAngle);
                gravity.enabled = false;
            }
            if (player != null)
            {
                var body = player.GetComponent<Rigidbody2D>();
                body.rotation = 0;
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0;
            }
            roomRenderer.Clear();
            if (itemSpawner != null) itemSpawner.Clear();
            if (player != null) ItemEffects.ResetUpgrades(player);
            clearance = new ShowcaseRouteClearance(map);

            int initial = manualSeed ? seed : BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0);
            string reason = "No world attempts available.";
            for (int attempt = 0; attempt < maxWorldGenerationAttempts; attempt++)
            {
                int candidate = unchecked(initial + attempt * 1000000007);
                status = $"Generating seed {candidate} (attempt {attempt + 1}/{maxWorldGenerationAttempts})";
                yield return null;
                try
                {
                    if (MaxRequiredGravityRotations < MinRequiredGravityRotations || MinRequiredGravityRotations < 0
                        || MinStartGoalDistance < 0 || MaxPlacementEvaluations <= 0 || maxRoomPairEvaluations <= 0
                        || map.gameObject.layer != LayerMask.NameToLayer("Ground"))
                        throw new InvalidOperationException("Check the placement budgets, rotation range, distance and Ground layer.");
                    if (TryWorld(candidate, out reason))
                    {
                        status = $"Seed {candidate}  |  Five gravity routes checked";
                        Debug.Log($"Showcase accepted: input {initial}, seed {candidate}, attempt {attempt + 1}. "
                            + $"Limits: rotations {MinRequiredGravityRotations}-{MaxRequiredGravityRotations}, "
                            + $"distance {MinStartGoalDistance}, evaluations {MaxPlacementEvaluations}.", this);
                        generating = false;
                        MapGenerated?.Invoke();
                        yield break;
                    }
                }
                catch (Exception e)
                {
                    reason = e.Message;
                    Debug.LogError(status + ": " + reason, this);
                    break;
                }
                Debug.Log(status + ": " + reason, this);
            }
            roomRenderer.Clear();
            if (itemSpawner != null) itemSpawner.Clear();
            playing = false;
            status = $"LEVEL GENERATION FAILED — input seed {initial}\n{reason}";
            Debug.LogWarning(status, this);
            generating = false;
        }

        private bool TryWorld(int candidate, out string reason)
        {
            var world = RoomPlacementGenerator.Generate(new RectInt(0, 0, 120, 80), candidate,
                10, 18, 32, 14, 24, 3, 500).World;
            BossRoomIndex = bossPrefab == null ? -1 : SelectBossRoom(candidate);
            merchantSlots = merchantPool != null ? merchantPool.MerchantSlots(candidate,RoomCount,BossRoomIndex) : null;
            // Reserve bounds using a separate stream. Only these rooms bypass noise, cleanup and route search.
            var templates = new Dictionary<int,RoomData>();
            var reserved = new HashSet<int>();
            var candidates = new List<RoomData>(world.Rooms);
            var shopRandom = new System.Random(unchecked(candidate ^ 0x53484F50));
            for (int slot = 1; slot < RoomCount-1; slot++)
            {
                if (!IsMerchant(slot) || candidates.Count == 0) continue;
                int pick = shopRandom.Next(candidates.Count);
                var room = candidates[pick];
                candidates.RemoveAt(pick);
                templates[slot] = room;
                reserved.Add(room.Id);
            }
            var rooms = new List<RoomData>();
            foreach (var room in world.Rooms)
            {
                if (reserved.Contains(room.Id)) { MerchantRoomTemplate.Build(room); continue; }
                RoomNoiseGenerator.Generate(room, 0.45f);
                RoomCellularAutomata.ApplyIterations(room, 5, 2);
                if (RoomRegionCleanup.Clean(room).Succeeded) rooms.Add(room);
            }
            if (roomVisuals != null) roomVisuals.SetDecorationSeed(world.Seed);
            roomRenderer.RenderWorld(world);
            map.GetComponent<TilemapCollider2D>().ProcessTilemapChanges();
            Physics2D.SyncTransforms();

            var order = new System.Random(candidate);
            for (int i = rooms.Count - 1; i > 0; i--)
            {
                int j = order.Next(i + 1);
                (rooms[i], rooms[j]) = (rooms[j], rooms[i]);
            }
            var portalLegs = new Dictionary<int, GravityEndpointPlacementResult>();
            var goalLegs = new Dictionary<int, GravityEndpointPlacementResult>();
            int evaluations = 0;
            reason = "Not enough valid rooms with routes, opponents and boss space within the generation budget.";
            var selected = new RoomData[RoomCount];
            var legs = new GravityEndpointPlacementResult[RoomCount];
            var spawns = new Vector2[RoomCount];
            var used = new HashSet<int>();
            var playerBox = PlayerFootprint;
            for (int slot = 0; slot < RoomCount; slot++)
            {
                if (templates.TryGetValue(slot,out var merchant))
                {
                    var shopBounds = MerchantRoomTemplate.Bounds(merchant);
                    var start = shopBounds.min + new Vector2Int(2,1);
                    var exit = new Vector2Int(shopBounds.xMax-3,start.y);
                    selected[slot] = merchant;
                    legs[slot] = new GravityEndpointPlacementResult { Start=start, Goal=exit, InitialGravity=GravityDirection.Down,
                        Distance=exit.x-start.x, MinimumRotations=0, Path=new[] { new PlayerState(start,GravityDirection.Down),new PlayerState(exit,GravityDirection.Down) } };
                    if (!clearance.TryGroundedSpawn(merchant, start, playerBox, out spawns[slot]) ||
                        !clearance.Accept(merchant, legs[slot].Path, playerBox, portal.GetComponent<BoxCollider2D>()))
                    {
                        reason = "Merchant entrance, walkway or exit is obstructed.";
                        return false;
                    }
                    continue;
                }
                foreach (var room in rooms)
                {
                    if (used.Contains(room.Id)) continue;
                    if (evaluations++ >= maxRoomPairEvaluations) return false;
                    bool final = slot == RoomCount - 1;
                    var leg = FindLeg(room, final ? goal.GetComponent<BoxCollider2D>() : portal.GetComponent<BoxCollider2D>(),
                        final ? goalLegs : portalLegs);
                    if (!leg.Succeeded || !clearance.TryGroundedSpawn(room, leg.Start.Value, playerBox, out spawns[slot])) continue;
                    if (slot == BossRoomIndex)
                    {
                        if (!TryBossSpawn(room, leg, spawns[slot], out bossSpawn)) continue;
                    }
                    else if (requiredRoomKills > 0 && (enemySpawner == null || enemyGrid == null ||
                        enemySpawner.PlannedCount(enemyGrid, room.Bounds, spawns[slot], clearance.Center(room, leg.Goal.Value),
                            unchecked(candidate * 31 + room.Seed)) < requiredRoomKills)) continue;
                    selected[slot] = room;
                    legs[slot] = leg;
                    used.Add(room.Id);
                    break;
                }
                if (selected[slot] == null) return false;
            }
            var exclusions = new List<Bounds>();
            for (int i = 0; i < exits.Length; i++)
            {
                exits[i].transform.position = clearance.Center(selected[i], legs[i].Goal.Value);
                exits[i].SetSameSceneArrival(spawns[i + 1]);
                ShowArrivalMarker(i, spawns[i + 1]);
                exclusions.Add(SpawnBounds(exits[i].GetComponent<BoxCollider2D>(), exits[i].transform.position));
            }
            goal.transform.position = clearance.Center(selected[RoomCount - 1], legs[RoomCount - 1].Goal.Value);
            exclusions.Add(SpawnBounds(goal.GetComponent<BoxCollider2D>(), goal.transform.position));
            for (int i = 0; i < RoomCount; i++)
            {
                var room = selected[i];
                var leg = legs[i];
                roomTurns[i] = IsMerchant(i) ? "Walk across the shop" : TurnKeys(leg);
                if (IsMerchant(i))
                {
                    Vector2 floor = map.CellToWorld((Vector3Int)room.LocalToWorld(new Vector2Int(room.Width/2,leg.Start.Value.y)));
                    stalls[i] = MerchantStall.Create(transform,floor,merchantPool);
                    var shop = MerchantRoomTemplate.Bounds(room);
                    Vector3 min = map.CellToWorld((Vector3Int)room.LocalToWorld(shop.min + Vector2Int.one));
                    Vector3 max = map.CellToWorld((Vector3Int)room.LocalToWorld(shop.max - Vector2Int.one));
                    exclusions.Add(new Bounds((min + max) * .5f, max - min));
                    continue;
                }
                var landing = SpawnBounds(playerBox, spawns[i]);
                landing.Expand(new Vector3(2f, 1f, 0f));
                exclusions.Add(landing);
                if (itemSpawner != null)
                {
                    var loot = itemSpawner.SpawnInRoom(room, leg.Start.Value, leg.Goal.Value,
                        unchecked(candidate * 31 + room.Seed), cell => clearance.Center(room, cell), leg.RestingCosts);
                    foreach (var item in loot)
                        exclusions.Add(new Bounds(clearance.Center(room, item.Cell), Vector3.one));
                }
            }
            if (roomVisuals != null) roomVisuals.SetDecorationExclusions(exclusions.ToArray());
            routeRooms = selected;
            routeSpawns = spawns;
            routeLegs = legs;
            acceptedSeed = candidate;
            if (merchantPool != null)
            {
                RunEconomy.Begin(merchantPool,candidate);
                economy = RunEconomy.Current;
                if (shop == null) shop = gameObject.AddComponent<MerchantShopUI>();
                shop.Bind(this,economy);
            }
            if (!externalRunFlow) BeginPlay(player);
            return true;
        }
        // A prefab collider has no live physics bounds; use its authored geometry for visual exclusions.
        private static Bounds SpawnBounds(BoxCollider2D box, Vector2 position)
        {
            Vector2 scale = box.transform.lossyScale;
            return new Bounds(position + Vector2.Scale(box.offset, scale),
                Vector2.Scale(box.size, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y))));
        }

        /// <summary>Bind the selected instance to the already accepted map; never generates or consumes layout RNG.</summary>
        public void BeginPlay(PlayerController2D instance)
        {
            if (!HasGeneratedMap) throw new InvalidOperationException("Generate a map before starting play.");
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            if (playing) throw new InvalidOperationException("A run is already playing.");
            player = instance;
            var body = player.GetComponent<Rigidbody2D>();
            player.transform.SetPositionAndRotation(routeSpawns[0], Quaternion.identity);
            player.gameObject.SetActive(true);
            body.position = routeSpawns[0];
            body.rotation = 0;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0;
            var gravity = GravityRotator.Instance;
            if (gravity == null) gravity = new GameObject("Gravity Rotator (auto)").AddComponent<GravityRotator>();
            gravity.enabled = true;
            if (economy != null)
            {
                var choice = GravityRoguelike.Run.SelectedClass.Current;
                economy.Bind(player,choice != null ? choice : merchantPool.ClassFor(player));
                economy.Enter(0,false);
                if (boundHealth != null) boundHealth.Died -= ResetEconomy;
                boundHealth = economy.PlayerHealth;
                boundHealth.Died += ResetEconomy;
            }
            ClearRoomKills();
            bossDefeated = false;
            for (int i = 0; i < exits.Length; i++) exits[i].SetSameSceneArrival(routeSpawns[i + 1]);
            goal.ResetGoal();
            ClearBoss();
            if (bossPrefab != null)
            {
                boss = Instantiate(bossPrefab, bossSpawn, Quaternion.identity);
                boss.Configure(enemyGrid, player.transform, routeRooms[BossRoomIndex].Bounds);
                boss.Died += OnBossDied;
            }
            foreach (var exit in exits) exit.gameObject.SetActive(true);
            for (int i = 0; i < RoomCount; i++) UpdateRoomExit(i);
            goal.gameObject.SetActive(true);
            Physics2D.SyncTransforms();
            int spawnedEnemies = 0;
            for (int i = 0; i < routeRooms.Length; i++)
            {
                int roomIndex = i;
                if (enemySpawner != null && enemyGrid != null && i != BossRoomIndex && !IsMerchant(i))
                    spawnedEnemies += enemySpawner.SpawnInRoom(enemyGrid, player.transform, routeRooms[i].Bounds,
                        routeSpawns[i], clearance.Center(routeRooms[i], routeLegs[i].Goal.Value),
                        unchecked(acceptedSeed * 31 + routeRooms[i].Seed), enemy =>
                        {
                            enemyRooms.Add(enemy, roomIndex);
                            enemy.Died += OnRoomEnemyDied;
                        });
            }
            roomCamera = Camera.main != null ? Camera.main.GetComponent<CameraFollow2D>() : null;
            EnterRoom(0);
            playing = true;
            if (enemySpawner != null) Debug.Log($"Spawned {spawnedEnemies} enemies across five rooms. Boss room: {BossRoomIndex + 1}.", this);
        }

        /// <summary>Defer player-dependent objects while keeping the accepted map and its start spawn intact.</summary>
        public void SuspendPlay()
        {
            ClearRoomKills();
            ClearBoss();
            playing = false;
            if (enemySpawner != null) enemySpawner.Clear();
            portal.gameObject.SetActive(false);
            foreach (var exit in exits) if (exit != null) exit.gameObject.SetActive(false);
            goal.gameObject.SetActive(false);
            if (player != null) player.gameObject.SetActive(false);
            player = null;
            var gravity = GravityRotator.Instance;
            if (gravity != null)
            {
                gravity.enabled = false;
                gravity.Rotate(-gravity.GravityAngle);
            }
        }

        private bool TryBossSpawn(RoomData room, GravityEndpointPlacementResult route, Vector2 entry, out Vector2 position)
        {
            position = Vector2.zero;
            if (enemyGrid == null || route.Path == null) return false;
            for (int i = route.Path.Count - 1; i >= 0; i--)
            {
                Vector2 candidate = clearance.Center(room, route.Path[i].Position);
                if (Vector2.Distance(entry, candidate) < 5f) continue;
                if (!VoidBatBoss.Fits(enemyGrid, room.Bounds, candidate, bossPrefab.BodySize)) continue;
                position = candidate;
                return true;
            }
            return false;
        }

        private void OnBossDied(Enemy defeated)
        {
            if (defeated != boss) return;
            bossDefeated = true;
            UpdateRoomExit(BossRoomIndex);
        }

        private void OnRoomEnemyDied(Enemy defeated)
        {
            if (!enemyRooms.TryGetValue(defeated, out int index)) return;
            defeated.Died -= OnRoomEnemyDied;
            enemyRooms.Remove(defeated);
            roomKills[index]++;
            UpdateRoomExit(index);
        }

        private void UpdateRoomExit(int index)
        {
            bool locked = !IsMerchant(index) && (index == BossRoomIndex ? !bossDefeated : roomKills[index] < requiredRoomKills);
            if (index == RoomCount - 1) goal.SetLocked(locked);
            else exits[index].SetLocked(locked);
        }

        private void ClearRoomKills()
        {
            if (roomCamera != null) roomCamera.ClearRoom();
            activeEncounter = -1;
            foreach (var entry in enemyRooms)
                if (entry.Key != null) entry.Key.Died -= OnRoomEnemyDied;
            enemyRooms.Clear();
            Array.Clear(roomKills, 0, roomKills.Length);
        }

        private void OnDestroy() { ClearRoomKills(); ResetEconomy(); }

        private void ClearBoss()
        {
            if (boss == null) return;
            boss.Died -= OnBossDied;
            boss.gameObject.SetActive(false);
            Destroy(boss.gameObject);
            boss = null;
        }

        private GravityEndpointPlacementResult FindLeg(RoomData room, BoxCollider2D marker,
            Dictionary<int, GravityEndpointPlacementResult> cache)
        {
            if (cache.TryGetValue(room.Id, out var result)) return result;
            var box = PlayerFootprint;
            result = GravityEndpointPlacement.Find(room, GravityDirection.Down, MinRequiredGravityRotations,
                MaxRequiredGravityRotations, MinStartGoalDistance, MaxPlacementEvaluations,
                route => clearance.Accept(room, route.Path, box, marker), new System.Random(room.Seed),
                cell => clearance.TryGroundedSpawn(room, cell, box, out _));
            cache.Add(room.Id, result);
            return result;
        }

        private void ShowArrivalMarker(int index, Vector2 arrival)
        {
            var arrivalMarker = arrivalMarkers[index];
            if (arrivalMarker == null)
            {
                var entrance = portal.GetComponent<SpriteRenderer>();
                arrivalMarker = new GameObject("Portal Exit").AddComponent<SpriteRenderer>();
                arrivalMarkers[index] = arrivalMarker;
                arrivalMarker.transform.SetParent(transform, true);
                arrivalMarker.sprite = entrance.sprite;
                arrivalMarker.sharedMaterial = entrance.sharedMaterial;
                arrivalMarker.drawMode = entrance.drawMode;
                arrivalMarker.size = entrance.size;
                arrivalMarker.sortingLayerID = entrance.sortingLayerID;
                arrivalMarker.sortingOrder = entrance.sortingOrder;
                // Arrival markers are decorative, never locked by the previous room's gate.
                arrivalMarker.color = new Color(.7f, .25f, 1f, .6f);
                arrivalMarker.transform.localScale = portal.transform.lossyScale * 0.6f;
            }
            arrivalMarker.transform.SetPositionAndRotation(arrival, portal.transform.rotation);
            arrivalMarker.enabled = true;
        }

        private void OnGUI()
        {
            if (GravityRoguelike.UI.FrontEndMenu.BlocksGameplay) return;
            if (externalRunFlow && !playing) return;
            string stage = "";
            if (playing)
            {
                int index = CurrentRoomIndex;
                bool isBossRoom = index == BossRoomIndex;
                string objective = IsMerchant(index) ? "Trade or follow the exit portal" : isBossRoom && !bossDefeated ? "Defeat the Void Bat"
                    : !isBossRoom && roomKills[index] < requiredRoomKills ? $"Enemies defeated: {roomKills[index]}/{requiredRoomKills}"
                    : index == RoomCount - 1 ? "Reach the green goal" : "Reach the purple portal";
                stage = goal.Complete ? "LEVEL COMPLETE" : $"Room {index + 1}/{RoomCount}{(isBossRoom ? " — BOSS ROOM" : "")}: {objective}";
                if (!goal.Complete) stage += "\nRoute from entry: " + roomTurns[index];
            }
            GUI.Box(new Rect(12, 100, 430, 86), $"{status}\n{stage}\nA/D: Move    Space: Jump    Q/E: Rotate gravity    R: New run");
        }

        private static string TurnKeys(GravityEndpointPlacementResult leg)
        {
            var keys = new List<string>();
            for (int i = 1; i < leg.Path.Count; i++)
            {
                float turn = Mathf.DeltaAngle(ShowcaseRouteClearance.Angle(leg.Path[i - 1].Gravity),
                    ShowcaseRouteClearance.Angle(leg.Path[i].Gravity));
                if (turn != 0) keys.Add(turn > 0 ? "E" : "Q");
            }
            return keys.Count == 0 ? "fall" : string.Join(" → ", keys);
        }
    }
}
