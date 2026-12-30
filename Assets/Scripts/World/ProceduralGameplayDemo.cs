using System;
using System.Collections;
using System.Collections.Generic;
using GravityRoguelike.Items;
using GravityRoguelike.World.Stages;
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
        private CameraFollow2D roomCamera;
        public VoidBatBoss Boss => boss;

        private bool externalRunFlow;
        private BoxCollider2D spawnFootprint;
        private int acceptedSeed;

        public bool HasGeneratedMap => current != null;
        public Vector2 StartSpawnPosition => HasGeneratedMap ? StartRoom.Spawn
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
                field.Initialize(Rect.MinMaxRect(min.x, min.y, max.x, max.y), InitialField(room, 1, 1f),
                    (min + max) * 0.5f, fracture, unchecked(worldSeed * 397 ^ room.Id * 7919 ^ 0x37ad51));
                fields.Add(room.Id, field);
            }
        }

        // Rooms further from the stage start are more likely to start with non-South sections.
        // Index 0 (the start room) always starts flat.
        private int InitialField(RoomData room, int index, float progress) => RoomGravityField.SeedConfiguration(room.Seed, index,
            fracture.nonSouthChance.Evaluate(Mathf.Clamp01(progress)));
        private int InitialField(RoomOption option) =>
            InitialField(option.Room, option.Node.Distance, option.Node.Distance / (float)StageDepthSteps);

        // Rooms start in their certified configuration (also on every entry, see EnterRoom).
        private void ResetFieldDirections()
        {
            if (rooms == null) return;
            foreach (var option in rooms)
                if (option != null && fields.TryGetValue(option.Room.Id, out var field))
                    field.SetInitialDirections(InitialField(option));
        }

        /// <summary>World bounds of any prepared room containing the position (used by projectiles).</summary>
        internal bool TryGetRoomBounds(Vector2 position, out Rect bounds)
        {
            if (rooms != null)
                foreach (var option in rooms)
                {
                    if (option == null) continue;
                    Vector2 min = map.CellToWorld((Vector3Int)option.Room.Bounds.min);
                    Vector2 max = map.CellToWorld((Vector3Int)option.Room.Bounds.max);
                    bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                    if (bounds.Contains(position)) return true;
                }
            bounds = default;
            return false;
        }
        private bool generating;
        private string status;
        private ShowcaseRouteClearance clearance;
        /// <summary>Most portals one room can show (one per grid side).</summary>
        public const int MaxPortals = 4;
        [Tooltip("Stage a new run starts at (raise it to test later, harder stages).")]
        [SerializeField, Min(1), UnityEngine.Serialization.FormerlySerializedAs("stage")] private int startStage = 1;
        [Tooltip("Seconds between reaching the goal and building the next stage.")]
        [SerializeField, Min(0f)] private float nextStageDelay = 1.2f;
        private int stage = 1;
        private bool advancing;
        [Tooltip("Legacy linear run weights; only read by the Merchant Balance editor tool.")]
        [SerializeField, Min(1)] private int normalWeight = 60;
        [Tooltip("Legacy linear run weights; only read by the Merchant Balance editor tool.")]
        [SerializeField, Min(1)] private int hardWeight = 40;
        [SerializeField, Min(0)] private int requiredRoomKills = 5;
        [SerializeField, Min(0)] private int hardRoomKills = 7;

        private sealed class RoomOption
        {
            public RoomData Room;
            public StageRoom Node;
            public EncounterType Type;
            public Vector2 Spawn, BossSpawn, GoalPosition;
            /// <summary>The exit the enemy plan was verified against (spawns must use the same one).</summary>
            public Vector2 PlannedExit;
            /// <summary>Door portal positions; Targets[i] is the room behind Exits[i].</summary>
            public Vector2[] Exits;
            public StageRoom[] Targets;
            /// <summary>Arrival pose at Exits[i]: section configuration (fractured) or global gravity.</summary>
            public int[] ExitConfigs;
            public GravityDirection[] ExitGravity;
            public GravityEndpointPlacementResult Leg;
            public MerchantStall Stall;
            public bool Visited, Defeated;
            public int Kills;
            public readonly HashSet<Enemy> Survivors = new HashSet<Enemy>();
            public VoidBatBoss Boss;
            /// <summary>The stage key, dropped by the boss and not yet collected.</summary>
            public StageKey Key;
        }

        private RoomOption[] rooms;
        private bool hasKey;
        /// <summary>The boss key was collected: the stage goal can open.</summary>
        public bool HasKey => hasKey;
        /// <summary>A dropped key is lying in the current room.</summary>
        public bool KeyInRoom => current?.Key != null;
        private StageLayout layout;
        private readonly Portal[] exits = new Portal[MaxPortals];
        private HashSet<Enemy> tracked => current.Survivors;
        private RoomOption current, previousRoom;
        private int kills => current.Kills;
        private bool bossDefeated => current.Defeated;
        private bool playing;
        private RoomOption StartRoom => rooms[layout.Start.Id];
        private StageDifficulty Difficulty => layout != null ? layout.Difficulty : StageDifficulty.For(stage);

        public StageLayout Layout => layout;
        /// <summary>Current stage number (1, 2, 3 ...). Endless.</summary>
        public int Stage => stage;
        /// <summary>Room theme index; changes every few stages.</summary>
        public int StageTheme => Difficulty.Theme;
        /// <summary>Highest stage reached in this run (shown on the death screen).</summary>
        public int StageReached => stage;
        public StageRoom CurrentNode => current?.Node;
        public bool HasVisited(StageRoom node) => rooms != null && node != null && rooms[node.Id] != null && rooms[node.Id].Visited;
        /// <summary>Doors walked from the start room; used for room themes.</summary>
        public int CurrentRoomIndex => current?.Node.Distance ?? 0;
        /// <summary>Largest door distance from the start in this stage (at least 1).</summary>
        public int StageDepthSteps
        {
            get
            {
                int max = 1;
                if (layout != null) foreach (var room in layout.Rooms) max = Mathf.Max(max, room.Distance);
                return max;
            }
        }
        /// <summary>Stage and grid cell, e.g. "1-C4".</summary>
        public string CurrentRoomLabel => current == null ? "" : $"{stage}-{(char)('A' + current.Node.Cell.x)}{current.Node.Cell.y + 1}";
        public int PortalCount => playing && current != null ? current.Targets.Length : 0;
        public Portal PortalAt(int index) => exits[index];
        public StageRoom PortalTarget(int index) => current.Targets[index];
        public bool CanUsePortal(int index) => index >= 0 && index < PortalCount && exits[index].gameObject.activeSelf
            && exits[index].CanEnter(player);
        public bool ShowPortalObjective => playing && player != null && player.isActiveAndEnabled;
        public bool IsCurrentBossRoom => current?.Type == EncounterType.Boss;
        public bool IsHardRoom => current?.Type == EncounterType.Hard;
        public bool IsMerchantRoom => current?.Type == EncounterType.Merchant;
        public bool IsExitRoom => current?.Type == EncounterType.Exit;
        private int Quota(EncounterType type)
        {
            if (type == EncounterType.Hard) return Math.Max(requiredRoomKills, hardRoomKills) + Difficulty.ExtraKills;
            if (type == EncounterType.Normal || type == EncounterType.Exit) return requiredRoomKills + Difficulty.ExtraKills;
            return 0; // start, treasure, merchant, boss (the boss itself is the objective)
        }
        public int RemainingRoomKills => current == null ? 0 : Mathf.Max(0, Quota(current.Type) - kills);
        public bool LevelComplete => goal != null && goal.Complete;
        /// <summary>True while the room keeps its onward portals (and the stage goal) closed.</summary>
        public bool CurrentExitLocked => current != null && (IsCurrentBossRoom ? !bossDefeated : RemainingRoomKills > 0);
        /// <summary>The stage goal in the exit room, otherwise the first door.</summary>
        public Vector3 CurrentExitPosition => current == null ? Vector3.zero : IsExitRoom ? (Vector3)current.GoalPosition
            : current.Exits.Length > 0 ? (Vector3)current.Exits[0] : (Vector3)current.Spawn;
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
            if (GetComponent<GravityRoguelike.UI.StageMinimap>() == null)
                gameObject.AddComponent<GravityRoguelike.UI.StageMinimap>();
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
            // Explicit confirmation lets players walk through a nearer portal to choose another.
            if (playing && !generating && LevelComplete)
            {
                StartCoroutine(NextStage());
                return;
            }
            if (playing && PortalCount > 0 && PortalKeyPressed() && TryUsePortal()) return;
            if (!MerchantShopUI.BlocksInput && !externalRunFlow && !generating && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                StartCoroutine(GenerateMap());
        }

        public bool TryUsePortal()
        {
            if (!playing || LevelComplete || Time.timeScale <= 0f || MerchantShopUI.BlocksInput ||
                GravityRoguelike.UI.FrontEndMenu.BlocksGameplay) return false;
            for (int i = 0; i < PortalCount; i++)
            {
                if (!CanUsePortal(i)) continue;
                var target = rooms[current.Targets[i].Id];
                int arrival = DoorBack(target, current);
                PauseRoom();
                previousRoom = current;
                // Arrive at the door in the target room that leads back here (see EnterRoom).
                float angle = fracturedGravity || arrival < 0 ? 0f : ShowcaseRouteClearance.Angle(target.ExitGravity[arrival]);
                exits[i].Travel(player, angle);
                EnterRoom(target, arrival);
                return true;
            }
            return false;
        }

        /// <summary>Prepare all possible destinations before the character selection screen. Starts a new run.</summary>
        public IEnumerator GenerateMap()
        {
            if (generating) throw new InvalidOperationException("Map generation is already running.");
            stage = startStage;
            advancing = false;
            yield return Build();
        }

        // Goal reached: the next, harder stage. Player, health, gold, items and upgrades carry over.
        private IEnumerator NextStage()
        {
            playing = false;
            var vfx = GravityRoguelike.VFX.GameVfx.EnsureInstance();
            if (player != null)
                vfx.ShowFloatingText($"Stage {stage} geschafft!", player.transform.position + Vector3.up * 1.5f, new Color(.6f, 1f, .6f), nextStageDelay + .3f);
            if (nextStageDelay > 0f) yield return new WaitForSeconds(nextStageDelay);
            stage++;
            // Every milestone stage heals fully; otherwise the current health is kept.
            var health = player != null ? player.GetComponent<GravityRoguelike.Combat.Health>() : null;
            if (health != null && !StageDifficulty.For(stage).IsMilestone) health.PauseEncounter();
            advancing = true;
            yield return Build();
            advancing = false;
        }

        private IEnumerator Build()
        {
            if (generating) throw new InvalidOperationException("Map generation is already running.");
            GravityRoguelike.Combat.ProjectileMotion.ClearRoom(gameObject.scene);
            if (roomVisuals != null) roomVisuals.BindTo(map);
            if (advancing)
            {
                playing = false;
                previousRoom = null;
            }
            else EndRun();
            ClearEncounter();
            if (rooms != null)
                foreach (var option in rooms)
                    if (option?.Stall != null) Destroy(option.Stall.gameObject);
            rooms = null;
            layout = null;
            generating = true;
            current = previousRoom = null;
            ClearFields();
            if (roomVisuals != null) roomVisuals.SetDecorationExclusions();
            if (player != null) player.gameObject.SetActive(false);
            portal.gameObject.SetActive(false);
            goal.gameObject.SetActive(false);
            exits[0] = portal;
            for (int i = 1; i < exits.Length; i++)
                if (exits[i] == null) exits[i] = Instantiate(portal, portal.transform.parent);
            foreach (var exit in exits) exit.gameObject.SetActive(false);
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
            if (player != null && !advancing) ItemEffects.ResetUpgrades(player);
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

        private EncounterType TypeOf(StageRoom node)
        {
            switch (node.Type)
            {
                case StageRoomType.Start: return EncounterType.Start;
                case StageRoomType.Hard: return EncounterType.Hard;
                case StageRoomType.Merchant: return merchantPool != null ? EncounterType.Merchant : EncounterType.Treasure;
                case StageRoomType.Treasure: return EncounterType.Treasure;
                case StageRoomType.Boss: return bossPrefab != null ? EncounterType.Boss : EncounterType.Hard;
                case StageRoomType.Exit: return EncounterType.Exit;
                default: return EncounterType.Normal;
            }
        }

        // Rooms with many doors (and the goal or boss) need the most geometry: place them first.
        private static int Demand(StageRoom node) => node.LinkCount
            + (node.Type == StageRoomType.Exit ? 1 : 0) + (node.Type == StageRoomType.Boss ? 2 : 0);

        private bool TryWorld(int candidate, out string reason)
        {
            layout = StageLayout.Generate(candidate, stage);
            var nodes = layout.Rooms;
            rooms = new RoomOption[nodes.Count];
            bool merchants = false;
            foreach (var node in nodes) if (TypeOf(node) == EncounterType.Merchant) merchants = true;
            int budget = Mathf.Max(maxRoomPairEvaluations, nodes.Count * 4);
            var placement = RoomPlacementGenerator.Generate(new RectInt(0, 0, 240, 180), candidate,
                42, 18, 32, 14, 24, 3, 1400).World;
            var world = new WorldData(placement.Bounds, placement.Seed);
            var shops = new Queue<RoomData>();
            var caves = new Queue<RoomData>();
            foreach (var room in placement.Rooms)
            {
                if (merchants && shops.Count < 2)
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
                if (caves.Count >= budget) break;
            }
            if (fracturedGravity) CreateFields(new List<RoomData>(caves), world.Seed);
            if (roomVisuals != null) roomVisuals.SetDecorationSeed(world.Seed);
            roomRenderer.RenderWorld(world);
            map.GetComponent<TilemapCollider2D>().ProcessTilemapChanges();
            Physics2D.SyncTransforms();
            using var replay = fracturedGravity ? new SectionRouteReplay(map, PlayerFootprint) : null;

            reason = $"Not enough rooms with safe entries, reachable doors and encounter space ({nodes.Count} needed).";
            int evaluations = 0;
            var exclusions = new List<Bounds>();
            var order = new List<StageRoom>(nodes);
            order.Sort((a, b) => Demand(b) != Demand(a) ? Demand(b).CompareTo(Demand(a)) : a.Id.CompareTo(b.Id));
            foreach (var node in order)
            {
                var type = TypeOf(node);
                bool merchant = type == EncounterType.Merchant;
                var pool = merchant ? shops : caves;
                int count = pool.Count;
                while (count-- > 0 && rooms[node.Id] == null)
                {
                    if (!merchant && ++evaluations > budget) return false;
                    var room = pool.Dequeue();
                    var option = PrepareRoom(room, node, type, candidate, replay);
                    if (option == null)
                    {
                        if (!merchant) pool.Enqueue(room);
                        continue;
                    }
                    rooms[node.Id] = option;
                }
                var prepared = rooms[node.Id];
                if (prepared == null) return false;
                var landing = SpawnBounds(PlayerFootprint, prepared.Spawn);
                if (!merchant) landing.Expand(new Vector3(2f, 1f, 0f));
                exclusions.Add(landing);
                foreach (var pos in prepared.Exits)
                    exclusions.Add(SpawnBounds(portal.GetComponent<BoxCollider2D>(), pos));
                if (type == EncounterType.Exit)
                    exclusions.Add(SpawnBounds(goal.GetComponent<BoxCollider2D>(), prepared.GoalPosition));
            }

            foreach (var option in rooms)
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
            current = StartRoom;
            acceptedSeed = candidate;
            if (merchantPool != null && (!advancing || economy == null))
            {
                RunEconomy.Begin(merchantPool, candidate);
                economy = RunEconomy.Current;
                if (shop == null) shop = gameObject.AddComponent<MerchantShopUI>();
                shop.Bind(this, economy);
            }
            if (advancing) ResumeOnNewStage();
            else if (!externalRunFlow) BeginPlay(player);
            return true;
        }

        private RoomOption PrepareRoom(RoomData room, StageRoom node, EncounterType type, int candidate, SectionRouteReplay replay)
        {
            var option = PreparePlaces(room, node, type, candidate, replay);
            if (option == null) return null;
            AssignDoors(option);
            return DoorsAreFairStarts(option, candidate) ? option : null;
        }

        // Each door portal goes to the side of the room its neighbour lies on, as far as the
        // verified exit cells allow. The exit room keeps one extra cell for the stage goal.
        private void AssignDoors(RoomOption option)
        {
            option.PlannedExit = option.Exits[0];
            var links = new List<StageDirection>(option.Node.Links());
            var free = new List<int>();
            for (int i = 0; i < option.Exits.Length; i++) free.Add(i);
            Vector2 center = clearance.Center(option.Room, new Vector2Int(option.Room.Width / 2, option.Room.Height / 2));
            var doors = new Vector2[links.Count];
            var targets = new StageRoom[links.Count];
            var configs = new int[links.Count];
            var gravity = new GravityDirection[links.Count];
            for (int i = 0; i < links.Count; i++)
            {
                Vector2 side = StageLayout.Step(links[i]);
                int best = 0;
                float bestScore = float.MinValue;
                for (int j = 0; j < free.Count; j++)
                {
                    float score = Vector2.Dot((option.Exits[free[j]] - center).normalized, side);
                    if (score > bestScore) { bestScore = score; best = j; }
                }
                int exit = free[best];
                doors[i] = option.Exits[exit];
                configs[i] = option.ExitConfigs[exit];
                gravity[i] = option.ExitGravity[exit];
                targets[i] = option.Node.Neighbor(links[i]);
                free.RemoveAt(best);
            }
            option.GoalPosition = free.Count > 0 ? option.Exits[free[0]] : option.Spawn;
            option.Exits = doors;
            option.Targets = targets;
            option.ExitConfigs = configs;
            option.ExitGravity = gravity;
        }

        // Arrival happens at the door that leads back, so every door must be a fair start:
        // the full enemy quota fits away from it, and the boss starts away from it.
        private bool DoorsAreFairStarts(RoomOption option, int candidate)
        {
            int quota = Quota(option.Type);
            foreach (var door in option.Exits)
            {
                if (option.Type == EncounterType.Boss && Vector2.Distance(door, option.BossSpawn) < 5f) return false;
                if (quota > 0 && enemySpawner.PlannedCount(enemyGrid, option.Room.Bounds, door, option.Spawn,
                        unchecked(candidate * 31 + option.Room.Seed)) < quota) return false;
            }
            return true;
        }

        private RoomOption PreparePlaces(RoomData room, StageRoom node, EncounterType type, int candidate, SectionRouteReplay replay)
        {
            var box = PlayerFootprint;
            bool exitRoom = type == EncounterType.Exit;
            var marker = exitRoom ? goal.GetComponent<BoxCollider2D>() : portal.GetComponent<BoxCollider2D>();
            int count = Math.Max(1, node.LinkCount + (exitRoom ? 1 : 0));
            var option = new RoomOption { Room = room, Node = node, Type = type, Exits = new Vector2[count],
                ExitConfigs = new int[count], ExitGravity = new GravityDirection[count] };
            if (type == EncounterType.Merchant)
            {
                var bounds = MerchantRoomTemplate.Bounds(room);
                var start = bounds.min + new Vector2Int(2, 1);
                if (!clearance.TryGroundedSpawn(room, start, box, out option.Spawn)) return null;
                for (int i = 0; i < count; i++)
                {
                    var end = new Vector2Int(bounds.xMax - 2 - 2 * i, start.y);
                    var path = new[] { new PlayerState(start, GravityDirection.Down), new PlayerState(end, GravityDirection.Down) };
                    if (!clearance.Accept(room, path, box, marker)) return null;
                    option.Exits[i] = clearance.Center(room, end);
                    option.Leg = new GravityEndpointPlacementResult { Start = start, Goal = end, Path = path };
                }
                return option;
            }

            GravityEndpointPlacementResult leg;
            if (fracturedGravity)
            {
                if (!fields.TryGetValue(room.Id, out var field)) return null;
                field.ConfigureHorizon(eventHorizonFinalRoom && exitRoom);
                field.SetInitialDirections(InitialField(room, node.Distance, node.Distance / (float)StageDepthSteps));
                // Finds the start and all `count` exits at once; every exit route is replayed physically.
                leg = SectionRouteSearch.Find(room, field, box, marker, clearance, replay, MinRequiredGravityRotations,
                    MaxRequiredGravityRotations, MinStartGoalDistance, MaxPlacementEvaluations, count);
            }
            else
                leg = GravityEndpointPlacement.Find(room, GravityDirection.Down, MinRequiredGravityRotations,
                    MaxRequiredGravityRotations, MinStartGoalDistance, MaxPlacementEvaluations,
                    route => clearance.Accept(room, route.Path, box, marker), new System.Random(room.Seed),
                    cell => clearance.TryGroundedSpawn(room, cell, box, out _));
            if (!leg.Succeeded || !clearance.TryGroundedSpawn(room, leg.Start.Value, box, out option.Spawn)) return null;
            option.Leg = leg;
            option.Exits[0] = clearance.Center(room, leg.Goal.Value);
            option.ExitGravity[0] = leg.Path != null && leg.Path.Count > 0 ? leg.Path[leg.Path.Count - 1].Gravity : GravityDirection.Down;
            if (fracturedGravity)
            {
                var configurations = leg.GoalConfigurations;
                if (configurations == null || configurations.Count < count) return null;
                for (int i = 0; i < count; i++) option.ExitConfigs[i] = configurations[i];
            }
            if (type == EncounterType.Boss)
            {
                // Players arrive at a door now, so the boss must start away from the spawn and the door.
                if (!TryBossSpawn(room, leg, new[] { option.Spawn, option.Exits[0] }, out option.BossSpawn)) return null;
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
                option.ExitGravity[placed] = path[path.Count - 1].Gravity;
                option.Exits[placed++] = pos;
                if (placed == count) return option;
            }
            return null;
        }

        // Only rooms on the run keep their field (and flow display); unused candidates are removed.
        private void KeepUsedFields()
        {
            var used = new HashSet<int>();
            foreach (var option in rooms)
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
            player.transform.SetPositionAndRotation(StartRoom.Spawn, Quaternion.identity);
            player.gameObject.SetActive(true);
            body.position = StartRoom.Spawn;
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
            previousRoom = null;
            var mainCamera = Camera.main;
            roomCamera = mainCamera != null ? mainCamera.GetComponent<CameraFollow2D>() : null;
            playing = true;
            EnterRoom(StartRoom);
        }

        // Like BeginPlay, but keeps everything bound to the running player (economy, health, upgrades).
        private void ResumeOnNewStage()
        {
            var body = player.GetComponent<Rigidbody2D>();
            player.transform.SetPositionAndRotation(StartRoom.Spawn, Quaternion.identity);
            player.gameObject.SetActive(true);
            body.position = StartRoom.Spawn;
            body.rotation = 0;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0;
            var gravity = GravityRotator.Instance;
            if (gravity != null)
            {
                gravity.BindPlayer(player);
                gravity.enabled = true;
            }
            previousRoom = null;
            playing = true;
            EnterRoom(StartRoom);
            var difficulty = Difficulty;
            string note = difficulty.IsMilestone ? " · Geheilt" : "";
            GravityRoguelike.VFX.GameVfx.EnsureInstance().ShowFloatingText($"Stage {stage}{note}",
                (Vector3)StartRoom.Spawn + Vector3.up * 2f, new Color(.85f, .65f, 1f), 2.2f);
            Debug.Log("[Stages] " + difficulty, this);
        }

        /// <summary>Index of the door in <paramref name="room"/> that leads to <paramref name="from"/>, or -1.</summary>
        private static int DoorBack(RoomOption room, RoomOption from)
        {
            for (int i = 0; i < room.Targets.Length; i++)
                if (room.Targets[i] == from.Node) return i;
            return -1;
        }

        private Vector2 ArrivalPoint(RoomOption room, RoomOption from)
        {
            int door = DoorBack(room, from);
            return door >= 0 ? room.Exits[door] : room.Spawn;
        }

        private void EnterRoom(RoomOption room, int arrivalDoor = -1)
        {
            foreach (var exit in exits) exit.gameObject.SetActive(false);
            current = room;
            if (enemyGrid != null) enemyGrid.ActiveRoom = room.Room.Bounds;
            if (roomVisuals != null) roomVisuals.SetVisibleRoom(room.Room.Bounds);
            // The section gravity is set to the verified pose of the arrival door (or the start pose).
            Vector2 entry = arrivalDoor >= 0 ? room.Exits[arrivalDoor] : room.Spawn;
            if (fields.TryGetValue(room.Room.Id, out var field))
                field.SetInitialDirections(arrivalDoor >= 0 ? room.ExitConfigs[arrivalDoor] : InitialField(room));
            routeHint = IsMerchantRoom ? "" : "\nRoute to first door: " + (room.Leg.SectionTurnKeys ?? TurnKeys(room.Leg));
            boss = room.Boss;
            goal.gameObject.SetActive(IsExitRoom);
            if (IsExitRoom)
            {
                goal.transform.position = room.GoalPosition;
                goal.ResetGoal();
            }
            if (room.Key != null) room.Key.gameObject.SetActive(true);
            GravityRoguelike.Combat.Health.PlayerDamageScale = Difficulty.EnemyDamage;
            // Room keys are unique per stage, so merchant stock does not carry over between stages.
            economy?.Enter(stage * 100 + room.Node.Id, IsMerchantRoom);
            if (IsMerchantRoom) shop.Arrive();
            else if (room.Visited)
            {
                foreach (var enemy in tracked)
                    if (enemy != null) enemy.gameObject.SetActive(true);
                if (boss != null && !bossDefeated) boss.gameObject.SetActive(true);
            }
            else if (IsCurrentBossRoom)
            {
                room.Boss = boss = Instantiate(bossPrefab, room.BossSpawn, Quaternion.identity);
                boss.GetComponent<GravityRoguelike.Combat.Health>().ScaleMaxHealth(Difficulty.EnemyHealth);
                boss.Configure(enemyGrid, player.transform, room.Room.Bounds);
                boss.Died += OnBossDied;
                boss.ActivateEncounter();
            }
            else if (Quota(room.Type) > 0 && enemySpawner != null && enemyGrid != null)
            {
                // Same arguments as DoorsAreFairStarts / PreparePlaces, so the planned quota is spawned.
                enemySpawner.SpawnInRoom(enemyGrid, player.transform, room.Room.Bounds, entry,
                    arrivalDoor >= 0 ? room.Spawn : room.PlannedExit,
                    unchecked(acceptedSeed * 31 + room.Room.Seed), enemy =>
                    {
                        enemy.GetComponent<GravityRoguelike.Combat.Health>().ScaleMaxHealth(Difficulty.EnemyHealth);
                        tracked.Add(enemy);
                        enemy.Died += OnRoomEnemyDied;
                        enemy.Retired += OnRoomEnemyDied;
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
            roomCamera.FrameRoom(new Rect(min, max - min), previousRoom != null);
        }

        private void UpdateRoomExit()
        {
            if (!playing || current == null) return;
            bool locked = CurrentExitLocked;
            // The goal also needs the boss key; the doors of the exit room do not.
            if (IsExitRoom) goal.SetLocked(locked || !hasKey);
            // Boss rooms hide their portal until the boss is defeated.
            bool hidden = IsCurrentBossRoom && !bossDefeated;
            for (int i = 0; i < current.Targets.Length; i++)
            {
                var target = rooms[current.Targets[i].Id];
                var door = exits[i];
                if (hidden)
                {
                    door.gameObject.SetActive(false);
                    continue;
                }
                door.transform.position = current.Exits[i];
                door.PrepareChoice(target.Type, ArrivalPoint(target, current));
                // The way back stays open, so a fight can always be left the way it was entered.
                if (locked && target != previousRoom) door.SetLocked(true);
                door.gameObject.SetActive(true);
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
            foreach (var enemy in tracked) PauseEnemy(enemy);
            if (!bossDefeated) PauseEnemy(boss);
            if (current.Key != null)
            {
                current.Key.ReturnHome();
                current.Key.gameObject.SetActive(false);
            }
        }

        private void ClearEncounter()
        {
            if (enemyGrid != null) enemyGrid.ActiveRoom = null;
            if (roomVisuals != null) roomVisuals.SetVisibleRoom(null);
            if (roomCamera != null) roomCamera.ClearRoom();
            if (rooms != null)
                foreach (var room in rooms)
                {
                    if (room == null) continue;
                    foreach (var enemy in room.Survivors)
                    {
                        if (enemy == null) continue;
                        enemy.Died -= OnRoomEnemyDied;
                        enemy.Retired -= OnRoomEnemyDied;
                    }
                    room.Survivors.Clear();
                    room.Kills = 0;
                    room.Visited = room.Defeated = false;
                    if (room.Key != null)
                    {
                        room.Key.gameObject.SetActive(false);
                        Destroy(room.Key.gameObject);
                        room.Key = null;
                    }
                    if (room.Boss == null) continue;
                    room.Boss.Died -= OnBossDied;
                    room.Boss.gameObject.SetActive(false);
                    Destroy(room.Boss.gameObject);
                    room.Boss = null;
                }
            boss = null;
            hasKey = false;
            if (enemySpawner != null) enemySpawner.Clear();
            foreach (var exit in exits) if (exit != null) exit.gameObject.SetActive(false);
        }

        private void EndRun()
        {
            playing = false;
            previousRoom = null;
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
            previousRoom = null;
            current = rooms != null && layout != null ? StartRoom : null;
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

        private bool TryBossSpawn(RoomData room, GravityEndpointPlacementResult route, Vector2[] avoid, out Vector2 position)
        {
            position = Vector2.zero;
            if (enemyGrid == null || route.Path == null) return false;
            float bestDistance = 5f;
            bool found = false;
            for (int i = route.Path.Count - 1; i >= 0; i--)
            {
                Vector2 candidate = clearance.Center(room, route.Path[i].Position);
                float nearest = float.MaxValue;
                foreach (var point in avoid) nearest = Mathf.Min(nearest, Vector2.Distance(point, candidate));
                if (nearest < bestDistance) continue;
                if (!VoidBatBoss.Fits(enemyGrid, room.Bounds, candidate, bossPrefab.BodySize)) continue;
                position = candidate;
                bestDistance = nearest;
                found = true;
            }
            return found;
        }

        private void OnBossDied(Enemy defeated)
        {
            if (defeated != boss) return;
            current.Defeated = true;
            // The key appears where the boss died (it floats, so mid-air is fine).
            if (!hasKey && current.Key == null)
                current.Key = StageKey.Spawn(transform, defeated.transform.position, OnKeyCollected);
            UpdateRoomExit();
        }

        private void OnKeyCollected(StageKey collected)
        {
            hasKey = true;
            if (rooms != null)
                foreach (var room in rooms)
                    if (room != null && room.Key == collected) room.Key = null;
            UpdateRoomExit();
        }

        private void OnRoomEnemyDied(Enemy defeated)
        {
            if (!tracked.Remove(defeated)) return;
            defeated.Died -= OnRoomEnemyDied;
            defeated.Retired -= OnRoomEnemyDied;
            current.Kills++;
            UpdateRoomExit();
        }

        private void OnDestroy()
        {
            if (roomCamera != null) roomCamera.ClearRoom();
            if (rooms != null)
                foreach (var room in rooms)
                {
                    if (room == null) continue;
                    foreach (var enemy in room.Survivors)
                    {
                        if (enemy == null) continue;
                        enemy.Died -= OnRoomEnemyDied;
                        enemy.Retired -= OnRoomEnemyDied;
                    }
                    if (room.Boss != null) room.Boss.Died -= OnBossDied;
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
                string objective = IsMerchantRoom ? "Trade, then choose a portal" : IsCurrentBossRoom && !bossDefeated ? "Defeat the Void Bat"
                    : CurrentExitLocked ? $"Enemies defeated: {kills}/{Quota(current.Type)}"
                    : IsExitRoom ? hasKey ? "Reach the green goal" : "Goal needs the boss key" : "Choose a portal with Y";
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
