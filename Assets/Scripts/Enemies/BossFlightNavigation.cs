using System.Collections.Generic;
using UnityEngine;

/// <summary>Connects an off-grid flight position to the existing A* grid without cutting corners.</summary>
public static class BossFlightNavigation
{
    public static bool ClearSegment(RoomGrid grid, RectInt bounds, Vector2 size, Vector2 from, Vector2 to)
    {
        if (!VoidBatBoss.Fits(grid, bounds, to, size)) return false;
        Vector2 delta = to - from;
        return delta.sqrMagnitude < .000001f || !Physics2D.BoxCast(from, size + Vector2.one * .06f,
            0, delta.normalized, delta.magnitude, 1 << grid.solid.gameObject.layer);
    }

    public static List<Vector2> Plan(RoomGrid grid, RectInt bounds, Vector2 size, Vector2 from, Vector2 desired)
    {
        // A charge ends between cell centres. First connect to a visible, body-safe centre.
        Vector2Int current = grid.WorldToCell(from);
        Vector2Int anchor = current;
        float closest = float.PositiveInfinity;
        for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++)
        {
            var cell = current + new Vector2Int(x, y);
            Vector2 point = grid.CellToWorld(cell);
            float distance = (point - from).sqrMagnitude;
            if (distance < closest && ClearSegment(grid, bounds, size, from, point))
            { anchor = cell; closest = distance; }
        }
        if (float.IsPositiveInfinity(closest)) return null;

        var candidates = new List<Vector2Int>();
        foreach (var cell in bounds.allPositionsWithin)
            if (VoidBatBoss.Fits(grid, bounds, grid.CellToWorld(cell), size)) candidates.Add(cell);
        candidates.Sort((a, b) => {
            int score = (grid.CellToWorld(a) - desired).sqrMagnitude.CompareTo((grid.CellToWorld(b) - desired).sqrMagnitude);
            if (score != 0) return score;
            return a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x);
        });
        IEnumerable<Vector2Int> Neighbors(Vector2Int cell)
        {
            foreach (var next in grid.FlyingNeighbors8(cell))
                if (ClearSegment(grid, bounds, size, grid.CellToWorld(cell), grid.CellToWorld(next))) yield return next;
        }
        // A nearby target can be behind a wall. Try alternative destinations, not the same failed one forever.
        int limit = Mathf.Min(16, candidates.Count);
        for (int i = 0; i < limit; i++)
        {
            if (candidates[i] == anchor) continue;
            var route = Pathfinder.FindPath(anchor, candidates[i], Neighbors, bounds);
            if (route == null || route.Count == 0) continue;
            var result = new List<Vector2> { grid.CellToWorld(anchor) };
            foreach (var cell in route) result.Add(grid.CellToWorld(cell));
            return result;
        }
        // The player may occupy a pocket this body cannot enter. Keep moving within
        // our connected space instead of repeatedly selecting the unreachable pocket.
        Vector2Int fallback = anchor;
        float fallbackDistance = float.PositiveInfinity;
        foreach (var next in Neighbors(anchor))
        {
            float distance = (grid.CellToWorld(next) - desired).sqrMagnitude;
            if (distance < fallbackDistance) { fallback = next; fallbackDistance = distance; }
        }
        var escape = new List<Vector2> { grid.CellToWorld(anchor) };
        if (fallback != anchor) escape.Add(grid.CellToWorld(fallback));
        return escape;
    }
}
