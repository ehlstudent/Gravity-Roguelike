using UnityEngine;
using GravityRoguelike.World;
using UnityEngine.Tilemaps;
using System.Collections.Generic;

// this class is used by the enemy pathfinder. It translates vectors to solid/empty block logic
public class RoomGrid : MonoBehaviour
{
    public Tilemap solid;                          // all blocking tiles, ground included
    // Generated rooms share a Tilemap. Standalone scenes use its finite cell bounds.
    public RectInt? ActiveRoom { get; set; }

    public RectInt SearchBounds
    {
        get
        {
            if (ActiveRoom.HasValue) return ActiveRoom.Value;
            if (solid == null) return default;
            var cells = solid.cellBounds;
            return new RectInt(cells.xMin, cells.yMin, cells.size.x, cells.size.y);
        }
    }
    // Current gravity direction as a unit vector, read live from the GravityRotator.
    public Vector2Int gravity =>
        GravityRotator.Instance != null
            ? Vector2Int.RoundToInt(GravityRotator.Instance.GravityRotation * Vector2.down)
            : Vector2Int.down;

    public Vector2Int GravityAt(Vector2Int cell) => RoomGravityField.DownAt(CellToWorld(cell));

    static readonly Vector2Int[] Dirs =
    { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

    static readonly Vector2Int[] Dirs8 =
{
    Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right,
    new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1)
};

    // Yields free neighbours in 8 directions; a diagonal is only allowed if both
    // adjacent straight cells are free, so the enemy never cuts through a wall corner.
    public IEnumerable<Vector2Int> FlyingNeighbors8(Vector2Int c)
    {
        foreach (var d in Dirs8)
        {
            if (IsSolid(c + d)) continue;

            bool diagonal = d.x != 0 && d.y != 0;
            if (diagonal && (IsSolid(c + new Vector2Int(d.x, 0)) || IsSolid(c + new Vector2Int(0, d.y))))
                continue;

            yield return c + d;
        }
    }

    static readonly int[] Sides = { 1, -1 };

    // Yields the cells a walker can reach in one step: along the ground, up onto a one-cell
    // step (a "jump"), or straight along gravity when in the air.
    public IEnumerable<Vector2Int> WalkingNeighbors(Vector2Int c)
    {
        Vector2Int gravity = GravityAt(c);
        Vector2Int tangent = new Vector2Int(-gravity.y, gravity.x);

        if (!IsStandable(c))
        {
            // In the air: only fall one cell along gravity.
            if (!IsSolid(c + gravity)) yield return c + gravity;
            yield break;
        }

        foreach (int s in Sides)
        {
            Vector2Int side = c + tangent * s;

            if (!IsSolid(side))
            {
                yield return side;   // free cell: walk (or step off a ledge)
                continue;
            }

            // Solid cell in the way: climb it if there is headroom and space on top.
            Vector2Int headroom = c - gravity;
            Vector2Int landing = side - gravity;   // standable, since 'side' is solid
            if (!IsSolid(headroom) && !IsSolid(landing)) yield return landing;
        }
    }

    public bool IsSolid(Vector2Int c) =>
        solid.HasTile(new Vector3Int(c.x, c.y, 0));

    public bool IsStandable(Vector2Int c) =>
        !IsSolid(c) && IsSolid(c + GravityAt(c));

    public Vector2Int WorldToCell(Vector2 w)
    {
        var c = solid.WorldToCell(w);
        return new Vector2Int(c.x, c.y);
    }

    public Vector2 CellToWorld(Vector2Int c) =>
        solid.GetCellCenterWorld(new Vector3Int(c.x, c.y, 0));

    public IEnumerable<Vector2Int> FlyingNeighbors(Vector2Int c)
    {
        foreach (var d in Dirs)
            if (!IsSolid(c + d)) yield return c + d;
    }

    // True if a straight line between two cells passes only through free cells,
    // checking a small margin around the line so a body with the given radius fits.
    public bool HasClearLine(Vector2Int a, Vector2Int b, float radius)
    {
        Vector2 pa = CellToWorld(a);
        Vector2 pb = CellToWorld(b);
        float step = solid.cellSize.x * 0.25f;                 // sample 4 times per cell
        int samples = Mathf.CeilToInt(Vector2.Distance(pa, pb) / step);

        for (int i = 0; i <= samples; i++)
        {
            Vector2 p = Vector2.Lerp(pa, pb, samples == 0 ? 0f : (float)i / samples);

            // Check the centre point and four points around it at body radius
            if (IsSolid(WorldToCell(p))) return false;
            if (IsSolid(WorldToCell(p + Vector2.right * radius))) return false;
            if (IsSolid(WorldToCell(p + Vector2.left * radius))) return false;
            if (IsSolid(WorldToCell(p + Vector2.up * radius))) return false;
            if (IsSolid(WorldToCell(p + Vector2.down * radius))) return false;
        }
        return true;
    }

    // Follows gravity from a cell until it finds a standable cell (ground below it).
    // Returns false if nothing is found within maxSteps, e.g. when the player is above a pit.
    public bool TryFindGround(Vector2Int c, out Vector2Int ground, int maxSteps = 30)
    {
        for (int i = 0; i < maxSteps; i++)
        {
            if (IsStandable(c)) { ground = c; return true; }
            if (IsSolid(c)) break;     // started inside a wall: no valid ground
            c += GravityAt(c);
        }
        ground = c;
        return false;
    }

    // Collects every empty cell connected to 'start' (flood fill / BFS), so we never
    // pick cells that are sealed off from the player, e.g. outside the room walls.
    public List<Vector2Int> GetReachableCells(Vector2Int start, RectInt? room = null)
    {
        var bounds = room ?? SearchBounds;
        if (solid == null || !bounds.Contains(start) || solid.GetUsedTilesCount() == 0)
            return new List<Vector2Int>();
        return CollectReachable(start, bounds, IsSolid);
    }

    public static List<Vector2Int> CollectReachable(Vector2Int start, RectInt bounds,
        System.Func<Vector2Int, bool> blocked)
    {
        var result = new List<Vector2Int>();
        if (!bounds.Contains(start) || blocked(start)) return result;
        var visited = new HashSet<Vector2Int> { start };
        var queue = new Queue<Vector2Int>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            Vector2Int c = queue.Dequeue();
            result.Add(c);

            foreach (var direction in Dirs)
            {
                var next = c + direction;
                if (!bounds.Contains(next) || !visited.Add(next) || blocked(next)) continue;
                // Never use a partial flood fill to approve a room's kill quota.
                if (result.Count + queue.Count >= Pathfinder.MaxSearchCells)
                {
                    result.Clear();
                    return result;
                }
                queue.Enqueue(next);
            }
        }
        return result;
    }
}

