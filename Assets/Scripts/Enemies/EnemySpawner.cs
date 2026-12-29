using System.Collections.Generic;
using UnityEngine;

// One line in the Inspector list: which enemy, and how many of it.
[System.Serializable]
public class EnemySpawnEntry
{
    public Enemy prefab;
    public int count = 1;
}

// Spawns the configured enemies at random valid cells at scene start and injects their references.
public class EnemySpawner : MonoBehaviour
{
    [SerializeField] private EnemySpawnEntry[] enemies;          // e.g. Walker x2, Bat x3
    [SerializeField] private float minDistanceFromPlayer = 5f;   // no enemies spawning on top of the player
    [SerializeField] private bool useFixedSeed = true;           // off = a different layout every run
    [SerializeField] private int seed = 1234;                    // same seed = same enemy layout
    [Tooltip("Disable when the procedural demo calls SpawnInRoom after generation.")]
    [SerializeField] private bool spawnOnStart = true;

    private RoomGrid roomGrid;
    private Transform player;
    private System.Random rng;
    private readonly List<Enemy> spawned = new List<Enemy>();

    // Finds the scene references once, collects the usable cells, then spawns every entry.
    private void Start()
    {
        if (!spawnOnStart) return;
        rng = useFixedSeed ? new System.Random(seed) : new System.Random();

        roomGrid = FindFirstObjectByType<RoomGrid>();
        var target = GameObject.FindWithTag("Player");
        if (roomGrid == null || roomGrid.solid == null || target == null || enemies == null) return;
        player = target.transform;

        Vector2Int playerCell = roomGrid.WorldToCell(player.position);
        List<Vector2Int> cells = roomGrid.GetReachableCells(playerCell);
        if (cells.Count == 0) return;

        foreach (EnemySpawnEntry entry in enemies)
            for (int i = 0; i < entry.count; i++)
                if (!SpawnRandom(entry.prefab, cells)) break;
    }

    /// <summary>Uses the existing spawn rules after a generated room and its arrival are known.</summary>
    public int SpawnInRoom(RoomGrid grid, Transform target, RectInt bounds, Vector2 entry,
        Vector2 exit, int roomSeed, System.Action<Enemy> onSpawned = null)
    {
        roomGrid = grid;
        player = target;
        var plan = PlanRoom(grid, bounds, entry, exit, roomSeed);
        foreach (var spawn in plan)
        {
            Enemy enemy = Instantiate(spawn.prefab, grid.CellToWorld(spawn.cell), Quaternion.identity);
            enemy.Init(grid, target);
            spawned.Add(enemy);
            onSpawned?.Invoke(enemy);
        }
        return plan.Count;
    }

    // Used before accepting a room as well as when spawning: the same seed and
    // candidate rules guarantee that a kill gate has enough actual opponents.
    public int PlannedCount(RoomGrid grid, RectInt bounds, Vector2 entry, Vector2 exit, int roomSeed)
        => PlanRoom(grid, bounds, entry, exit, roomSeed).Count;

    private List<(Enemy prefab, Vector2Int cell)> PlanRoom(RoomGrid grid, RectInt bounds,
        Vector2 entry, Vector2 exit, int roomSeed)
    {
        roomGrid = grid;
        var random = new System.Random(roomSeed);
        var plan = new List<(Enemy prefab, Vector2Int cell)>();
        if (grid == null || grid.solid == null || enemies == null) return plan;
        List<Vector2Int> cells = grid.GetReachableCells(grid.WorldToCell(entry), bounds);
        if (cells.Count == 0) return plan;
        cells.RemoveAll(cell =>
        {
            Vector2 point = grid.CellToWorld(cell);
            return Vector2.Distance(point, entry) < minDistanceFromPlayer
                || Vector2.Distance(point, exit) < minDistanceFromPlayer;
        });
        foreach (EnemySpawnEntry configuration in enemies)
        {
            if (configuration == null || configuration.prefab == null || configuration.count <= 0) continue;

            var candidates = cells.FindAll(cell => configuration.prefab.CanSpawnAt(grid, cell)
                && BodyFits(roomGrid, configuration.prefab, cell));
            var spaced = candidates.FindAll(cell => !plan.Exists(other =>
                (other.cell - cell).sqrMagnitude <= 2));
            for (int i = 0; i < configuration.count && candidates.Count > 0; i++)
            {
                // Prefer a free cell between opponents, but keep the quota feasible in tight rooms.
                var pool = spaced.Count > 0 ? spaced : candidates;
                Vector2Int chosen = pool[random.Next(pool.Count)];
                candidates.Remove(chosen);
                spaced.RemoveAll(cell => (cell - chosen).sqrMagnitude <= 2);
                cells.Remove(chosen);
                plan.Add((configuration.prefab, chosen));
            }
        }
        return plan;
    }

    /// <summary>Clears the previous run before its collision map is replaced.</summary>
    public void Clear()
    {
        foreach (Enemy enemy in spawned)
        {
            if (enemy == null) continue;
            enemy.gameObject.SetActive(false);
            Destroy(enemy.gameObject);
        }
        spawned.Clear();
    }

    // Picks a random cell that suits this prefab, spawns it there and removes the cell from the pool.
    private bool SpawnRandom(Enemy prefab, List<Vector2Int> cells)
    {
        var candidates = new List<Vector2Int>();
        foreach (Vector2Int c in cells)
        {
            bool farEnough = Vector2.Distance(roomGrid.CellToWorld(c), player.position) >= minDistanceFromPlayer;
            if (farEnough && prefab.CanSpawnAt(roomGrid, c) && BodyFits(roomGrid, prefab, c)) candidates.Add(c);
        }

        if (candidates.Count == 0)
        {
            Debug.LogWarning($"No valid spawn cell for {prefab.name}");
            return false;
        }

        Vector2Int chosen = candidates[rng.Next(candidates.Count)];
        cells.Remove(chosen);   // so two enemies never share a cell

        Enemy enemy = Instantiate(prefab, roomGrid.CellToWorld(chosen), Quaternion.identity);
        enemy.Init(roomGrid, player);
        spawned.Add(enemy);
        return true;
    }

    internal static bool BodyFits(RoomGrid roomGrid, Enemy prefab, Vector2Int cell)
    {
        BoxCollider2D box = prefab.GetComponent<BoxCollider2D>();
        if (box == null) return true;
        Vector2 scale = prefab.transform.lossyScale;
        float angle = Vector2.SignedAngle(Vector2.down, roomGrid.GravityAt(cell));
        Vector2 offset = Quaternion.Euler(0, 0, angle) * Vector2.Scale(box.offset, scale);
        Vector2 center = roomGrid.CellToWorld(cell) + offset;
        Vector2 size = Vector2.Scale(box.size, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
        return Physics2D.OverlapBox(center, size, angle, 1 << roomGrid.solid.gameObject.layer) == null;
    }

    // Keeps counts from going negative when typed in the Inspector.
    private void OnValidate()
    {
        if (enemies == null) return;
        foreach (EnemySpawnEntry entry in enemies)
            entry.count = Mathf.Max(0, entry.count);
    }
}
