using System;
using System.Collections.Generic;
using UnityEngine;

// implements A* for enemy pathfinding
public static class Pathfinder
{
    // Generated rooms are at most 32 x 24. Allow larger hand-authored test rooms.
    public const int MaxSearchCells = 4096;
    // Estimated cost from a to b when diagonal moves are allowed (octile distance).
    static int Heuristic(Vector2Int a, Vector2Int b)
    {
        int dx = Mathf.Abs(a.x - b.x);
        int dy = Mathf.Abs(a.y - b.y);
        return 10 * (dx + dy) - 6 * Mathf.Min(dx, dy);   // 14*min + 10*(max-min), simplified
    }

    public static List<Vector2Int> FindPath(
        Vector2Int start, Vector2Int goal,
        Func<Vector2Int, IEnumerable<Vector2Int>> neighbors, RectInt? bounds = null, bool allowPartial = false)
    {
        if (bounds.HasValue && (!bounds.Value.Contains(start) || !bounds.Value.Contains(goal))) return null;
        var open = new List<Vector2Int> { start };
        var cameFrom = new Dictionary<Vector2Int, Vector2Int>();
        var g = new Dictionary<Vector2Int, int> { [start] = 0 };
        var f = new Dictionary<Vector2Int, int> { [start] = Heuristic(start, goal) };
        var closed = new HashSet<Vector2Int>();
        Vector2Int nearest = start;

        while (open.Count > 0)
        {
            // Pick the open cell with the lowest f (a linear scan is fine for room-sized grids;
            // swap in a heap if profiling ever shows this is slow)
            int best = 0;
            for (int i = 1; i < open.Count; i++)
                if (f[open[i]] < f[open[best]]) best = i;

            Vector2Int current = open[best];
            if (allowPartial && Heuristic(current, goal) < Heuristic(nearest, goal)) nearest = current;
            if (current == goal) return Reconstruct(cameFrom, start, goal);

            open.RemoveAt(best);
            closed.Add(current);

            foreach (Vector2Int next in neighbors(current))
            {
                if ((bounds.HasValue && !bounds.Value.Contains(next)) || closed.Contains(next)) continue;

                int tentative = g[current] + StepCost(current, next);
                bool discovered = g.TryGetValue(next, out int old);
                if (discovered && tentative >= old) continue;
                if (!discovered && g.Count >= MaxSearchCells)
                    return allowPartial ? Reconstruct(cameFrom, start, nearest) : null;

                cameFrom[next] = current;
                g[next] = tentative;
                f[next] = tentative + Heuristic(next, goal);
                if (!discovered) open.Add(next);
            }
        }
        // A large boss can approach a ledge even if it cannot occupy the player's cell.
        return allowPartial ? Reconstruct(cameFrom, start, nearest) : null;
    }

    static List<Vector2Int> Reconstruct(
        Dictionary<Vector2Int, Vector2Int> cameFrom, Vector2Int start, Vector2Int goal)
    {
        var path = new List<Vector2Int>();
        for (var c = goal; c != start; c = cameFrom[c]) path.Add(c);
        path.Reverse();
        return path;   // excludes the start cell, includes the goal
    }
    // Cost of moving between two adjacent cells: 10 for straight, 14 for diagonal.
    static int StepCost(Vector2Int a, Vector2Int b) =>
        (a.x != b.x && a.y != b.y) ? 14 : 10;

    // Removes unnecessary waypoints: from each anchor, jumps to the farthest cell
    // that has a clear straight line to it, according to the supplied check.
    public static List<Vector2Int> Smooth(
        List<Vector2Int> path, Vector2Int start,
        Func<Vector2Int, Vector2Int, bool> hasClearLine)
    {
        var result = new List<Vector2Int>();
        Vector2Int anchor = start;
        int idx = 0;

        while (idx < path.Count)
        {
            int best = idx;   // the next cell is always reachable (it was a valid step)
            for (int j = path.Count - 1; j > idx; j--)
            {
                if (hasClearLine(anchor, path[j])) { best = j; break; }
            }
            result.Add(path[best]);
            anchor = path[best];
            idx = best + 1;
        }
        return result;
    }
}
