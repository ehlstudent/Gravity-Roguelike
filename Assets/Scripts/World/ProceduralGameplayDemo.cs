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
        [Tooltip("Enable boss offers. Defeat the chosen boss to clear its room.")]
        [SerializeField] private VoidBatBoss bossPrefab;
        private VoidBatBoss boss;
        private Portal returnPortal;
        private CameraFollow2D roomCamera;
        public Portal ReturnPortal => returnPortal;
        public bool CanReturn => playing && CurrentRoomIndex > 0 && !LevelComplete && returnPortal.CanEnter(player);
        public VoidBatBoss Boss => boss;

        private bool externalRunFlow;
        private BoxCollider2D spawnFootprint;
        private int acceptedSeed;

        public bool HasGeneratedMap => current != null;
        public Vector2 StartSpawnPosition => HasGeneratedMap ? options[0][0].Spawn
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
        private MerchantShopUI shop;
        private RunEconomy economy;
        private GravityRoguelike.Combat.Health boundHealth;
        public MerchantStall CurrentStall => current?.Stall;
        public bool TryGetLootBounds(Vector2 position,out Rect bounds)
        {
            if (CurrentRoom != null && CurrentRoom.Bounds.Contains((Vector2Int)map.WorldToCell(position)))
            {
                var room = CurrentRoom;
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
            if (boundHealth != null) boundHealth.Died -= EndRun;
            boundHealth = null;
            if (economy != null && RunEconomy.Current == economy) RunEconomy.End();
            economy = null;
        }

        [Header("Fractured rooms")]
        [SerializeField] private bool fracturedGravity;
        [SerializeField] private bool eventHorizonFinalRoom;
        [SerializeField] private FractureSettings fracture = new FractureSettings();
        [SerializeField] private Material sectionFlowMaterial;
        private readonly Dictionary<int, RoomGravityField> fields = new Dictionary<int, RoomGravityField>();

        private void ClearFields()
        {
            foreach (var field in fields.Values)
            {
                field.gameObject.SetActive(false);
                Destroy(field.gameObject);
            }
            fields.Clear();
        }

        // Cave rooms only: merchant rooms keep normal gravity so the stall and its straight exits stay valid.
        private void CreateFields(IEnumerable<RoomData> rooms, int worldSeed)
        {
            ClearFields();
            foreach (var room in rooms)
            {
                RectInt grid = room.Bounds;
                Vector2 min = map.CellToWorld((Vector3Int)grid.min);
                Vector2 max = map.CellToWorld((Vector3Int)grid.max);
                if (Mathf.Min(max.x-min.x,max.y-min.y) < 2 * fracture.minimumSectionSize) continue;
                var field = new GameObject($"Room {room.Id} Gravity").AddComponent<RoomGravityField>();
                field.transform.SetParent(transform, false);
                field.Initialize(Rect.MinMaxRect(min.x, min.y, max.x, max.y), InitialField(room, RoomCount - 1),
                    (min + max) * 0.5f, fracture, unchecked(worldSeed * 397 ^ room.Id * 7919 ^ 0x37ad51));
                fields.Add(room.Id, field);
            }
        }

        // The depth replaces the old fixed room slot: deeper rooms are more likely to start non-South.
        private int InitialField(RoomData room, int depth) => RoomGravityField.SeedConfiguration(room.Seed, depth,
            fracture.nonSouthChance.Evaluate(depth / (float)(RoomCount - 1)));

        // Class reselection starts a new run on the same validated layout, so every room starts as certified.
        private void ResetFieldDirections()
        {
            for (int depth = 0; depth < options.Length; depth++)
            {
                if (options[depth] == null) continue;
                foreach (var option in options[depth])
                    if (option != null && fields.TryGetValue(option.Room.Id, out var field))
                        field.SetInitialDirections(InitialField(option.Room, depth));
            }
        }

        /// <summary>World bounds of any prepared room containing the position (used by projectiles).</summary>
        internal bool TryGetRoomBounds(Vector2 position, out Rect bounds)
        {
            foreach (var row in options)
            {
                if (row == null) continue;
                foreach (var option in row)
                {
                    if (option == null) continue;
                    Vector2 min = map.CellToWorld((Vector3Int)option.Room.Bounds.min);
                    Vector2 max = map.CellToWorld((Vector3Int)option.Room.Bounds.max);
                    bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                    if (bounds.Contains(position)) return true;
                }
            }
            bounds = default;
            return false;
        }
        private bool generating;
        private string status;
        private ShowcaseRouteClearance clearance;
        public const int RoomCount = PortalRun.RoomCount;
        [Tooltip("Relative weight when only one combat portal is offered.")]
        [SerializeField, Min(1)] private int normalWeight = 60;
        [Tooltip("Relative weight when only one combat portal is offered.")]
        [SerializeField, Min(1)] private int hardWeight = 40;
        [SerializeField, Min(0)] private int requiredRoomKills = 5;
        [SerializeField, Min(0)] private int hardRoomKills = 7;
        [Tooltip("Red coin offers per run. Use 8 for testing or 2 for normal play.")]
        [SerializeField, Range(0, RoomCount - 2)] private int challengeOffers = 8;
        private RedCoinDisplay coinDisplay;
        public RedCoinChallenge Challenge => current?.Challenge;

        private sealed class RoomOption
        {
            public RoomData Room;
            public EncounterType Type;
            public Vector2 Spawn, BossSpawn;
            public Vector2[] Exits;
            public GravityEndpointPlacementResult Leg;
            public MerchantStall Stall;
            public RedCoinChallenge Challenge;
            public Vector2 Departure;
            public float Gravity;
            public bool Visited, Defeated;
            public int Kills;
            public readonly HashSet<Enemy> Survivors = new HashSet<Enemy>();
            public VoidBatBoss Boss;
        }

        private readonly RoomOption[][] options = new RoomOption[RoomCount][];
        private readonly Portal[] exits = new Portal[PortalRun.MaxChoices];
        private HashSet<Enemy> tracked => current.Survivors;
        private PortalRun run;
        private RoomOption current;
        private int kills => current.Kills;
        private bool bossDefeated => current.Defeated;
        private bool playing;
        public int CurrentRoomIndex => run?.Depth ?? 0;
        public string CurrentRoomLabel => run?.RoomLabel;
        public int BossPortalsOffered => run?.BossOffers ?? 0;
        public int MerchantPortalsOffered => run?.MerchantOffers ?? 0;
        public int ChoiceCount => run != null && run.Open ? run.Options(run.Depth).Count : 0;
        public Portal Choice(int index) => exits[index];
        public bool CanChoose(int index) => index >= 0 && index < ChoiceCount && exits[index].CanEnter(player);
        public bool ShowPortalObjective => playing && player != null && player.isActiveAndEnabled;
        public bool IsCurrentBossRoom => current?.Type == EncounterType.Boss;
        public bool IsHardRoom => current?.Type == EncounterType.Hard;
        public bool IsMerchantRoom => current?.Type == EncounterType.Merchant;
        private int Quota(EncounterType type) => type == EncounterType.Hard ? Math.Max(requiredRoomKills, hardRoomKills) : requiredRoomKills;
        public int RemainingRoomKills => current == null || IsMerchantRoom || IsCurrentBossRoom || Challenge != null
            ? 0 : Mathf.Max(0, Quota(current.Type) - kills);
        public bool LevelComplete => goal != null && goal.Complete;
        public bool CurrentExitLocked => !IsMerchantRoom && (CurrentRoomIndex == RoomCount - 1 ? goal.Locked : ChoiceCount == 0);
        public Vector3 CurrentExitPosition => current.Exits[0];
        public Vector3 PlayerPosition => player.transform.position;
        public float PlayerRoomDepth01 => player != null && player.isActiveAndEnabled ? player.RoomDepth01 : 0f;
        public RoomData CurrentRoom => current?.Room;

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

        private UnityEngine.InputSystem.Controls.KeyControl portalKey;
        private string keyboardLayout;

        private bool PortalKeyPressed()
        {
            if (Gamepad.current?.buttonNorth.wasPressedThisFrame == true) return true;
            var keyboard = Keyboard.current;
            if (keyboard == null) return false;
            // Resolve the printed Y on both QWERTZ and QWERTY keyboards.
            if (portalKey == null || portalKey.device != keyboard || keyboardLayout != keyboard.keyboardLayout)
            {
                keyboardLayout = keyboard.keyboardLayout;
                portalKey = keyboard.FindKeyOnCurrentKeyboardLayout("y") ?? keyboard.yKey;
            }
            return portalKey.wasPressedThisFrame;
        }

        private void Update()
        {
            if (playing && Challenge != null && !Challenge.Finished && Time.timeScale > 0 &&
                !GravityRoguelike.UI.FrontEndMenu.BlocksGameplay) TickChallenge(Challenge);
            // Explicit confirmation lets players walk through a nearer portal to choose another.
            if (playing && (CurrentRoomIndex > 0 || ChoiceCount > 0) && PortalKeyPressed() && TryUsePortal()) return;
            if (!MerchantShopUI.BlocksInput && !externalRunFlow && !generating && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                StartCoroutine(GenerateMap());
        }

        private void TickChallenge(RedCoinChallenge challenge)
        {
            var box = player.GetComponent<BoxCollider2D>();
            float now = Time.time;
            if (!challenge.Running)
            {
                const float scale = RedCoinDisplay.Scale;
                if (!box.bounds.Intersects(new Bounds(challenge.Plate, new Vector3(1.4f * scale, .6f * scale, 4)))) return;
                challenge.Start(now);
                returnPortal.SetLocked(true);
                coinDisplay.ShowCoins(challenge.Coins);
                return;
            }
            if (!challenge.Expire(now))
            {
                for (int i = 0; i < challenge.Coins.Length; i++)
                {
                    Vector2 coin = challenge.Coins[i];
                    const float radius = .6f * RedCoinDisplay.Scale;
                    if ((box.ClosestPoint(coin) - coin).sqrMagnitude <= radius * radius && challenge.Collect(i, now))
                        coinDisplay.HideCoin(i);
                }
                if (!challenge.Won) return;
                economy.AddGold(RedCoinChallenge.Reward);
            }
            coinDisplay.Hide();
            returnPortal.SetLocked(false);
            returnPortal.GetComponent<SpriteRenderer>().color = Color.cyan;
            UpdateRoomExit();
        }

        public bool TryUsePortal()
        {
            if (!playing || LevelComplete || Time.timeScale <= 0f || MerchantShopUI.BlocksInput ||
                GravityRoguelike.UI.FrontEndMenu.BlocksGameplay) return false;
            if (CanReturn && run.Back())
            {
                var previous = options[run.Depth][run.CurrentOption];
                PauseRoom();
                returnPortal.Travel(player, previous.Gravity);
                EnterRoom(previous);
                return true;
            }
            for (int i = 0; i < ChoiceCount; i++)
            {
                if (!CanChoose(i) || !run.Choose(i)) continue;
                current.Departure = player.GetComponent<Rigidbody2D>().position;
                current.Gravity = GravityRotator.Instance.GravityAngle;
                PauseRoom();
                exits[i].Travel(player);
                EnterRoom(options[run.Depth][i]);
                return true;
            }
            return false;
        }

        /// <summary>Prepare all possible destinations before the character selection screen.</summary>
        public IEnumerator GenerateMap()
        {
            if (generating) throw new InvalidOperationException("Map generation is already running.");
            GravityRoguelike.Combat.ProjectileMotion.ClearRoom(gameObject.scene);
            if (roomVisuals != null) roomVisuals.BindTo(map);
            EndRun();
            ClearEncounter();
            foreach (var row in options)
                if (row != null)
                    foreach (var option in row)
                        if (option?.Stall != null) Destroy(option.Stall.gameObject);
            Array.Clear(options, 0, options.Length);
            generating = true;
            current = null;
            ClearFields();
            if (roomVisuals != null) roomVisuals.SetDecorationExclusions();
            if (player != null) player.gameObject.SetActive(false);
            portal.gameObject.SetActive(false);
            goal.gameObject.SetActive(false);
            exits[0] = portal;
            for (int i = 1; i < exits.Length; i++)
                if (exits[i] == null) exits[i] = Instantiate(portal, portal.transform.parent);
            foreach (var exit in exits) exit.gameObject.SetActive(false);
            if (returnPortal == null)
            {
                returnPortal = Instantiate(portal, portal.transform.parent);
                returnPortal.name = "Return Portal";
                returnPortal.transform.localScale *= .6f;
            }
            returnPortal.gameObject.SetActive(false);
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
                        status = $"Seed {candidate}  |  Portal routes checked";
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
            ClearFields();
            playing = false;
            status = $"LEVEL GENERATION FAILED — input seed {initial}\n{reason}";
            Debug.LogWarning(status, this);
            generating = false;
        }

        private bool TryWorld(int candidate, out string reason)
        {
            run = new PortalRun(candidate, normalWeight, hardWeight, merchantPool != null, bossPrefab != null,
                merchantPool != null ? challengeOffers : 0);
            var placement = RoomPlacementGenerator.Generate(new RectInt(0, 0, 240, 180), candidate,
                42, 18, 32, 14, 24, 3, 1400).World;
            var world = new WorldData(placement.Bounds, placement.Seed);
            var shops = new Queue<RoomData>();
            var caves = new Queue<RoomData>();
            foreach (var room in placement.Rooms)
            {
                if (merchantPool != null && shops.Count < 3)
                {
                    MerchantRoomTemplate.Build(room);
                    world.AddRoom(room);
                    shops.Enqueue(room);
                    continue;
                }
                RoomNoiseGenerator.Generate(room, .45f);
                RoomCellularAutomata.ApplyIterations(room, 5, 2);
                if (!RoomRegionCleanup.Clean(room).Succeeded) continue;
                caves.Enqueue(room);
                world.AddRoom(room);
                // Later candidates cannot be dequeued within the evaluation budget.
                if (caves.Count >= maxRoomPairEvaluations) break;
            }
            if (fracturedGravity) CreateFields(new List<RoomData>(caves), world.Seed);
            if (roomVisuals != null) roomVisuals.SetDecorationSeed(world.Seed);
            roomRenderer.RenderWorld(world);
            map.GetComponent<TilemapCollider2D>().ProcessTilemapChanges();
            Physics2D.SyncTransforms();
            using var replay = fracturedGravity ? new SectionRouteReplay(map, PlayerFootprint) : null;

            reason = "Not enough rooms with safe entries, reachable exits and encounter space.";
            int evaluations = 0;
            var exclusions = new List<Bounds>();
            for (int depth = 0; depth < RoomCount; depth++)
            {
                var incoming = depth == 0 ? null : run.Options(depth - 1);
                var choices = new RoomOption[incoming?.Count ?? 1];
                options[depth] = choices;
                for (int i = 0; i < choices.Length; i++)
                {
                    var type = incoming == null ? EncounterType.Normal : incoming[i];
                    bool merchant = type == EncounterType.Merchant;
                    var pool = merchant ? shops : caves;
                    int count = pool.Count;
                    while (count-- > 0)
                    {
                        if (!merchant && ++evaluations > maxRoomPairEvaluations)
                        {
                            reason = $"Room evaluation budget reached at depth {depth}, option {i} ({type}).";
                            return false;
                        }
                        var room = pool.Dequeue();
                        var option = PrepareRoom(room, type, depth, candidate, replay);
                        if (option == null)
                        {
                            if (!merchant) pool.Enqueue(room);
                            continue;
                        }
                        choices[i] = option;
                        var landing = SpawnBounds(PlayerFootprint, option.Spawn);
                        if (!merchant) landing.Expand(new Vector3(2f, 1f, 0f));
                        exclusions.Add(landing);
                        foreach (var pos in option.Exits)
                            exclusions.Add(SpawnBounds(ExitBox(depth), pos));
                        break;
                    }
                    if (choices[i] == null) return false;
                }
            }

            foreach (var row in options)
            foreach (var option in row)
            {
                var room = option.Room;
                if (fields.TryGetValue(room.Id, out var field)) field.SetEntry(option.Spawn);
                if (option.Type == EncounterType.Merchant)
                {
                    Vector2 floor = map.CellToWorld((Vector3Int)room.LocalToWorld(
                        new Vector2Int(room.Width / 2, option.Leg.Start.Value.y)));
                    option.Stall = MerchantStall.Create(transform, floor, merchantPool);
                    var shopBounds = MerchantRoomTemplate.Bounds(room);
                    Vector3 min = map.CellToWorld((Vector3Int)room.LocalToWorld(shopBounds.min + Vector2Int.one));
                    Vector3 max = map.CellToWorld((Vector3Int)room.LocalToWorld(shopBounds.max - Vector2Int.one));
                    exclusions.Add(new Bounds((min + max) * .5f, max - min));
                }
                else if (option.Challenge != null)
                {
                    exclusions.Add(new Bounds(option.Challenge.Plate, new Vector3(2, 2, 1)));
                    foreach (var coin in option.Challenge.Coins)
                        exclusions.Add(new Bounds(coin, Vector3.one * 1.5f));
                }
                else if (itemSpawner != null)
                {
                    var loot = itemSpawner.SpawnInRoom(room, option.Leg.Start.Value, option.Leg.Goal.Value,
                        unchecked(candidate * 31 + room.Seed), cell => clearance.Center(room, cell), option.Leg.RestingCosts);
                    foreach (var item in loot)
                        exclusions.Add(new Bounds(clearance.Center(room, item.Cell), Vector3.one));
                }
            }
            if (roomVisuals != null) roomVisuals.SetDecorationExclusions(exclusions.ToArray());
            if (fracturedGravity) KeepUsedFields();
            current = options[0][0];
            acceptedSeed = candidate;
            if (merchantPool != null)
            {
                RunEconomy.Begin(merchantPool, candidate);
                economy = RunEconomy.Current;
                if (shop == null) shop = gameObject.AddComponent<MerchantShopUI>();
                shop.Bind(this, economy);
            }
            if (!externalRunFlow) BeginPlay(player);
            return true;
        }

        private bool TryPlate(RoomData room, Vector2Int start, BoxCollider2D box, out Vector2 plate)
        {
            // A neighbouring floor in the entry section lets players walk back to the route start.
            for (int dx = 1; dx >= -1; dx -= 2)
            {
                var cell = start + new Vector2Int(dx, 0);
                if (!room.ContainsLocal(cell) || room.GetCell(cell) != CellType.Empty ||
                    !clearance.TryGroundedSpawn(room, cell, box, out var standing)) continue;
                if (fracturedGravity && fields[room.Id].SectionAt(standing) != fields[room.Id].SectionAt(clearance.Center(room, start))) continue;
                plate = new Vector2(standing.x, SpawnBounds(box, standing).min.y + .3f * RedCoinDisplay.Scale - .02f);
                return true;
            }
            plate = default;
            return false;
        }

        private RedCoinChallenge PlanChallenge(RoomOption option, BoxCollider2D box, List<Vector2> trace)
        {
            var room = option.Room;
            var leg = option.Leg;
            if (!fracturedGravity)
            {
                // Sample the same straight segments swept by ShowcaseRouteClearance.
                Vector2 from = clearance.Center(room, leg.Start.Value);
                foreach (var state in leg.Path)
                {
                    Vector2 to = clearance.Center(room, state.Position);
                    int steps = Mathf.CeilToInt(Vector2.Distance(from, to) / .25f);
                    for (int i = 1; i <= steps; i++) trace.Add(Vector2.Lerp(from, to, (float)i / steps));
                    from = to;
                }
            }
            return TryPlate(room, leg.Start.Value, box, out var plate)
                ? RedCoinChallenge.Plan(option.Spawn, plate, trace) : null;
        }

        private BoxCollider2D ExitBox(int depth) => depth == RoomCount - 1
            ? goal.GetComponent<BoxCollider2D>() : portal.GetComponent<BoxCollider2D>();

        private RoomOption PrepareRoom(RoomData room, EncounterType type, int depth, int candidate, SectionRouteReplay replay)
        {
            var box = PlayerFootprint;
            var marker = ExitBox(depth);
            int count = Math.Max(1, run.Options(depth).Count);
            var option = new RoomOption { Room = room, Type = type, Exits = new Vector2[count] };
            if (type == EncounterType.Merchant)
            {
                // Side room: the arrival portal is the only portal. Leaving returns to the previous
                // room, whose portals stay open, so the merchant never replaces a combat choice.
                var bounds = MerchantRoomTemplate.Bounds(room);
                var start = bounds.min + new Vector2Int(2, 1);
                if (!clearance.TryGroundedSpawn(room, start, box, out option.Spawn)) return null;
                var stay = new[] { new PlayerState(start, GravityDirection.Down) };
                option.Exits = new[] { option.Spawn };
                option.Leg = new GravityEndpointPlacementResult { Start = start, Goal = start, Path = stay };
                return option;
            }

            GravityEndpointPlacementResult leg;
            var trace = type == EncounterType.Challenge ? new List<Vector2>() : null;
            if (fracturedGravity)
            {
                if (!fields.TryGetValue(room.Id, out var field)) return null;
                field.ConfigureHorizon(eventHorizonFinalRoom && depth == RoomCount-1);
                field.SetInitialDirections(InitialField(room, depth));
                // Finds the start and all `count` exits at once; every exit route is replayed physically.
                leg = SectionRouteSearch.Find(room, field, box, marker, clearance, replay, MinRequiredGravityRotations,
                    MaxRequiredGravityRotations, MinStartGoalDistance, MaxPlacementEvaluations, count, trace,
                    trace == null ? null : cell => TryPlate(room, cell, box, out _));
            }
            else
                leg = GravityEndpointPlacement.Find(room, GravityDirection.Down, MinRequiredGravityRotations,
                    MaxRequiredGravityRotations, MinStartGoalDistance, MaxPlacementEvaluations,
                    route => clearance.Accept(room, route.Path, box, marker), new System.Random(room.Seed),
                    cell => clearance.TryGroundedSpawn(room, cell, box, out _) &&
                        (trace == null || TryPlate(room, cell, box, out _)));
            if (!leg.Succeeded || !clearance.TryGroundedSpawn(room, leg.Start.Value, box, out option.Spawn)) return null;
            option.Leg = leg;
            option.Exits[0] = clearance.Center(room, leg.Goal.Value);
            if (type == EncounterType.Challenge)
            {
                option.Challenge = PlanChallenge(option, box, trace);
                if (option.Challenge == null) return null;
            }
            else if (type == EncounterType.Boss)
            {
                if (!TryBossSpawn(room, leg, option.Spawn, out option.BossSpawn)) return null;
            }
            else if (Quota(type) > 0 && (enemySpawner == null || enemyGrid == null ||
                enemySpawner.PlannedCount(enemyGrid, room.Bounds, option.Spawn, option.Exits[0],
                    unchecked(candidate * 31 + room.Seed)) < Quota(type))) return null;

            if (count == 1) return option;
            if (fracturedGravity)
            {
                var alternatives = leg.AlternativeGoals;
                if (alternatives == null || alternatives.Count < count - 1) return null;
                for (int i = 1; i < count; i++) option.Exits[i] = clearance.Center(room, alternatives[i - 1]);
                return option;
            }
            // Each alternative needs its own gravity path and physical clearance.
            var routes = leg.Routes;
            leg.Routes = null;
            var cells = new List<Vector2Int>(routes.RestingCosts.Keys);
            cells.Sort((a, b) => a.y == b.y ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            int placed = 1;
            foreach (var cell in cells)
            {
                if ((cell - leg.Start.Value).sqrMagnitude < 9 || routes.RestingCosts[cell] > MaxRequiredGravityRotations) continue;
                Vector2 pos = clearance.Center(room, cell);
                bool spaced = true;
                for (int j = 0; j < placed; j++)
                    if ((pos - option.Exits[j]).sqrMagnitude < 16f) spaced = false;
                if (!spaced) continue;
                var path = GravityReachabilitySearch.BuildPath(routes.FirstArrival[cell].state, routes.Parents);
                if (!clearance.Accept(room, path, box, marker)) continue;
                option.Exits[placed++] = pos;
                if (placed == count) return option;
            }
            return null;
        }

        // Only rooms on the run keep their field (and flow display); unused candidates are removed.
        private void KeepUsedFields()
        {
            var used = new HashSet<int>();
            foreach (var row in options)
                foreach (var option in row)
                    if (option.Type != EncounterType.Merchant) used.Add(option.Room.Id);
            foreach (int id in new List<int>(fields.Keys))
            {
                var field = fields[id];
                if (used.Contains(id))
                {
                    field.gameObject.AddComponent<SectionGravityDisplay>().Initialize(field, sectionFlowMaterial);
                    continue;
                }
                field.gameObject.SetActive(false);
                Destroy(field.gameObject);
                fields.Remove(id);
            }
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
            player.transform.SetPositionAndRotation(options[0][0].Spawn, Quaternion.identity);
            player.gameObject.SetActive(true);
            body.position = options[0][0].Spawn;
            body.rotation = 0;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0;
            var gravity = GravityRotator.Instance;
            if (gravity == null) gravity = new GameObject("Gravity Rotator (auto)").AddComponent<GravityRotator>();
            gravity.BindPlayer(player);
            gravity.enabled = true;
            if (economy != null)
            {
                var choice = GravityRoguelike.Run.SelectedClass.Current;
                economy.Bind(player,choice != null ? choice : merchantPool.ClassFor(player));
            }
            boundHealth = player.GetComponent<GravityRoguelike.Combat.Health>();
            if (boundHealth != null) boundHealth.Died += EndRun;
            run.Reset();
            var mainCamera = Camera.main;
            roomCamera = mainCamera != null ? mainCamera.GetComponent<CameraFollow2D>() : null;
            playing = true;
            EnterRoom(options[0][0]);
        }

        private void EnterRoom(RoomOption room)
        {
            foreach (var exit in exits) exit.gameObject.SetActive(false);
            current = room;
            if (enemyGrid != null) enemyGrid.ActiveRoom = room.Room.Bounds;
            if (roomVisuals != null) roomVisuals.SetVisibleRoom(room.Room.Bounds);
            routeHint = IsMerchantRoom ? "" : "\nRoute to first exit: " + (room.Leg.SectionTurnKeys ?? TurnKeys(room.Leg));
            boss = room.Boss;
            int depth = CurrentRoomIndex;
            bool final = depth == RoomCount - 1;
            goal.gameObject.SetActive(final);
            if (final)
            {
                if (fields.TryGetValue(room.Room.Id,out var horizon) && horizon.IsHorizon)
                    horizon.SetInitialDirections(horizon.ConvergingConfiguration);
                goal.transform.position = room.Exits[0];
                goal.ResetGoal();
            }
            if (depth > 0)
            {
                returnPortal.transform.position = room.Spawn;
                returnPortal.PrepareChoice(EncounterType.Normal, options[depth - 1][run.PreviousOption].Departure);
                returnPortal.GetComponent<SpriteRenderer>().color = Color.cyan;
            }
            returnPortal.gameObject.SetActive(depth > 0);
            economy?.Enter(depth, IsMerchantRoom);
            if (IsMerchantRoom) shop.Arrive();
            else if (Challenge != null)
            {
                coinDisplay ??= new RedCoinDisplay(transform);
                if (!Challenge.Finished) coinDisplay.ShowPlate(Challenge.Plate);
            }
            else if (room.Visited)
            {
                foreach (var enemy in tracked)
                    if (enemy != null) enemy.gameObject.SetActive(true);
                if (boss != null && !bossDefeated) boss.gameObject.SetActive(true);
            }
            else if (IsCurrentBossRoom)
            {
                room.Boss = boss = Instantiate(bossPrefab, room.BossSpawn, Quaternion.identity);
                boss.Configure(enemyGrid, player.transform, room.Room.Bounds);
                boss.Died += OnBossDied;
                boss.ActivateEncounter();
            }
            else if (enemySpawner != null && enemyGrid != null)
            {
                enemySpawner.SpawnInRoom(enemyGrid, player.transform, room.Room.Bounds, room.Spawn, room.Exits[0],
                    unchecked(acceptedSeed * 31 + room.Room.Seed), enemy =>
                    {
                        tracked.Add(enemy);
                        enemy.Died += OnRoomEnemyDied;
                    });
            }
            room.Visited = true;
            UpdateRoomExit();

            if (roomCamera == null) return;
            RectInt cells = room.Room.Bounds;
            if (IsMerchantRoom)
            {
                cells = MerchantRoomTemplate.Bounds(room.Room);
                cells.position += room.Room.Bounds.min;
            }
            Vector2 min = map.CellToWorld((Vector3Int)cells.min);
            Vector2 max = map.CellToWorld((Vector3Int)cells.max);
            roomCamera.FrameRoom(new Rect(min, max - min), depth > 0);
        }

        private void UpdateRoomExit()
        {
            if (!playing) return;
            bool locked = Challenge != null ? !Challenge.Finished :
                IsCurrentBossRoom ? !bossDefeated : !IsMerchantRoom && RemainingRoomKills > 0;
            if (IsMerchantRoom) return; // only the return portal; no onward choices here
            if (CurrentRoomIndex == RoomCount - 1)
            {
                goal.SetLocked(locked);
                return;
            }
            if (locked || !run.Reveal()) return;
            for (int i = 0; i < ChoiceCount; i++)
            {
                var next = options[CurrentRoomIndex + 1][i];
                exits[i].transform.position = current.Exits[i];
                exits[i].PrepareChoice(next.Type, next.Spawn);
                exits[i].gameObject.SetActive(true);
            }
        }

        private static void PauseEnemy(Enemy enemy)
        {
            if (enemy == null) return;
            enemy.GetComponent<GravityRoguelike.Combat.Health>().PauseEncounter();
            enemy.gameObject.SetActive(false);
        }

        private void PauseRoom()
        {
            coinDisplay?.Hide();
            foreach (var enemy in tracked) PauseEnemy(enemy);
            if (!bossDefeated) PauseEnemy(boss);
        }

        private void ClearEncounter()
        {
            coinDisplay?.Hide();
            if (enemyGrid != null) enemyGrid.ActiveRoom = null;
            if (roomVisuals != null) roomVisuals.SetVisibleRoom(null);
            if (roomCamera != null) roomCamera.ClearRoom();
            foreach (var row in options)
            {
                if (row == null) continue;
                foreach (var room in row)
                {
                    if (room == null) continue;
                    foreach (var enemy in room.Survivors)
                        if (enemy != null) enemy.Died -= OnRoomEnemyDied;
                    room.Survivors.Clear();
                    room.Kills = 0;
                    room.Challenge?.Reset();
                    room.Visited = room.Defeated = false;
                    if (room.Boss == null) continue;
                    room.Boss.Died -= OnBossDied;
                    room.Boss.gameObject.SetActive(false);
                    Destroy(room.Boss.gameObject);
                    room.Boss = null;
                }
            }
            boss = null;
            if (enemySpawner != null) enemySpawner.Clear();
            if (returnPortal != null) returnPortal.gameObject.SetActive(false);
            foreach (var exit in exits) if (exit != null) exit.gameObject.SetActive(false);
        }

        private void EndRun()
        {
            coinDisplay?.Hide();
            playing = false;
            if (returnPortal != null) returnPortal.gameObject.SetActive(false);
            run?.Reset();
            foreach (var exit in exits) if (exit != null) exit.gameObject.SetActive(false);
            ResetEconomy();
        }

        /// <summary>Defer player-dependent objects while keeping the accepted map and its start spawn intact.</summary>
        public void SuspendPlay()
        {
            GravityRoguelike.Combat.ProjectileMotion.ClearRoom(gameObject.scene);
            if (playing && externalRunFlow && fracturedGravity) ResetFieldDirections();
            if (boundHealth != null) boundHealth.Died -= EndRun;
            boundHealth = null;
            ClearEncounter();
            run?.Reset();
            current = options[0]?[0];
            playing = false;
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
            current.Defeated = true;
            UpdateRoomExit();
        }

        private void OnRoomEnemyDied(Enemy defeated)
        {
            if (!tracked.Remove(defeated)) return;
            defeated.Died -= OnRoomEnemyDied;
            current.Kills++;
            UpdateRoomExit();
        }

        private void OnDestroy()
        {
            coinDisplay?.Dispose();
            if (roomCamera != null) roomCamera.ClearRoom();
            foreach (var row in options)
            {
                if (row == null) continue;
                foreach (var room in row)
                {
                    if (room == null) continue;
                    foreach (var enemy in room.Survivors)
                        if (enemy != null) enemy.Died -= OnRoomEnemyDied;
                    if (room.Boss != null) room.Boss.Died -= OnBossDied;
                }
            }
            ResetEconomy();
        }

        private string routeHint;

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (GravityRoguelike.UI.FrontEndMenu.BlocksGameplay) return;
            if (externalRunFlow && !playing) return;
            string stage = "";
            if (playing)
            {
                int index = CurrentRoomIndex;
                string objective = Challenge != null && !Challenge.Finished
                    ? (Challenge.Running ? "Collect the red coins" : "Step on the yellow plate")
                    : IsMerchantRoom ? "Trade, then leave through the portal (Y)" : IsCurrentBossRoom && !bossDefeated ? "Defeat the Void Bat"
                    : CurrentExitLocked ? $"Enemies defeated: {kills}/{Quota(current.Type)}"
                    : index == RoomCount - 1 ? "Reach the green goal" : "Choose a portal with Y";
                stage = goal.Complete ? "LEVEL COMPLETE" : $"Room {CurrentRoomLabel} — {current.Type}: {objective}";
                if (!goal.Complete) stage += routeHint;
            }
            var rotator = GravityRotator.Instance;
            string turns = rotator != null ? $"{rotator.Binding(GravityTurn.Left)}/{rotator.Binding(GravityTurn.Right)}: Turn    {rotator.Binding(GravityTurn.Flip)}: Flip" : "Q/E: Turn    X: Flip";
            GUI.Box(new Rect(12, 100, 480, 86), $"{status}\n{stage}\nA/D: Move    Space: Jump    {turns}    R: New run");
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
