using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityRoguelike.World
{
    internal static class SectionRouteSearch
    {
        private struct Landing
        {
            public Vector2Int Cell;
            public int Config, Section, Parent, Cost;
            public GravityTurn Turn;
        }

        public static GravityEndpointPlacementResult Find(RoomData room, RoomGravityField field, BoxCollider2D player,
            BoxCollider2D marker, ShowcaseRouteClearance clearance, SectionRouteReplay replay, int minimum, int maximum,
            int minDistance, int pairLimit, int exitCount = 1)
        {
            // Branching rooms need several exits from the same start; each one is replayed on its own.
            exitCount = Math.Max(1, exitCount);
            var result = new GravityEndpointPlacementResult { FailureReason = "No physically verified section route within budget." };
            var starts = new List<Vector2Int>();
            for (int y = 1; y < room.Height-1; y++)
            for (int x = 1; x < room.Width-1; x++)
            {
                var cell = new Vector2Int(x,y);
                if (room.GetCell(cell) == CellType.Empty && room.GetCell(cell + Vector2Int.down) == CellType.Solid)
                    starts.Add(cell);
            }
            var random = new System.Random(room.Seed);
            for (int i = starts.Count-1; i > 0; i--)
            {
                int j = random.Next(i+1);
                (starts[i], starts[j]) = (starts[j], starts[i]);
            }
            // A stable south-facing entry is a conservative subset compatible with the existing portal arrival pose.
            int expansions = field.Settings.searchBudget, ticks = field.Settings.replayTickBudget;
            var sectionMap = new int[room.Width,room.Height];
            for (int y=0;y<room.Height;y++)
            for (int x=0;x<room.Width;x++)
                sectionMap[x,y] = field.SectionAt(clearance.Center(room,new Vector2Int(x,y)));
            var trace = new int[room.Width,room.Height];
            int traceId = 0;
            foreach (var start in starts)
            {
                int first = sectionMap[start.x,start.y];
                if (RoomGravityField.DirectionAt(field.Configuration,first) != GravityDirection.Down ||
                    !clearance.TryGroundedSpawn(room,start,player,out var spawn) || field.SectionAt(spawn) != first) continue;
                var nodes = new List<Landing> { new Landing { Cell=start, Config=field.Configuration, Section=first, Parent=-1 } };
                var seen = new HashSet<(Vector2Int,int,int)> { (start,field.Configuration,first) };
                var resting = new Dictionary<Vector2Int,int> { [start]=0 };
                var goals = new List<int>();
                // FIFO: each edge means one key press, followed by a hands-off fall and a safe cooldown wait.
                for (int n=0; n<nodes.Count && expansions>0; n++)
                {
                    var current = nodes[n];
                    if (current.Cost >= maximum) continue;
                    expansions--;
                    for (int turn=0; turn<3; turn++)
                    {
                        var move = (GravityTurn)turn;
                        int config = RoomGravityField.Turn(current.Config,current.Section,move);
                        Vector2Int cell = current.Cell;
                        int section = current.Section;
                        traceId++;
                        bool settled = false;
                        while (trace[cell.x,cell.y] != traceId)
                        {
                            trace[cell.x,cell.y] = traceId;
                            var step = RoomGravityField.Axis(RoomGravityField.DirectionAt(config,section));
                            Vector2Int next = cell + step;
                            if (!room.ContainsLocal(next)) break;
                            if (room.GetCell(next) == CellType.Solid) { settled = true; break; }
                            cell = next;
                            section = sectionMap[cell.x,cell.y];
                        }
                        if (!settled || !seen.Add((cell,config,section))) continue;
                        int cost = current.Cost+1;
                        nodes.Add(new Landing { Cell=cell, Section=section, Config=config, Parent=n, Cost=cost, Turn=move });
                        if (!resting.ContainsKey(cell)) resting.Add(cell,cost);
                        if (resting[cell] >= minimum && Distance(start,cell) >= minDistance && cell != start)
                            goals.Add(nodes.Count-1);
                    }
                }
                goals.Sort((a,b) => {
                    int distance = Distance(start,nodes[b].Cell).CompareTo(Distance(start,nodes[a].Cell));
                    return distance != 0 ? distance : a.CompareTo(b);
                });
                int tries = 0;
                var accepted = new List<int>();
                List<PlayerState> firstPath = null;
                List<GravityTurn> firstTurns = null;
                foreach (int index in goals)
                {
                    if (tries++ >= 8 * exitCount) break;
                    // Alternative exits keep the same 4-unit spacing as the normal branching rooms.
                    Vector2 here = clearance.Center(room, nodes[index].Cell);
                    bool spaced = true;
                    foreach (int other in accepted)
                        if ((clearance.Center(room, nodes[other].Cell) - here).sqrMagnitude < 16f) spaced = false;
                    if (!spaced) continue;
                    if (++result.EvaluatedPairs > pairLimit || ticks <= 0) return result;
                    var path = new List<PlayerState>();
                    var turns = new List<GravityTurn>();
                    for (int i=index; i>=0; i=nodes[i].Parent)
                    {
                        Landing node = nodes[i];
                        path.Add(new PlayerState(node.Cell, RoomGravityField.DirectionAt(node.Config,node.Section)));
                        if (node.Parent >= 0) turns.Add(node.Turn);
                    }
                    path.Reverse(); turns.Reverse();
                    if (!replay.Accept(field,room,spawn,marker,path,turns,ref ticks)) continue;
                    if (accepted.Count == 0) { firstPath = path; firstTurns = turns; }
                    accepted.Add(index);
                    if (accepted.Count < exitCount) continue;
                    int best = accepted[0];
                    result.Start=start; result.Goal=nodes[best].Cell; result.Path=firstPath;
                    result.Distance=Distance(start,nodes[best].Cell); result.RestingCosts=resting;
                    result.SectionTurnKeys=string.Join(" → ",firstTurns.ConvertAll(t => GravityRotator.Instance != null ? GravityRotator.Instance.Binding(t).ToString() :
                        t == GravityTurn.Left ? "Q" : t == GravityTurn.Right ? "E" : "X"));
                    result.InitialGravity=GravityDirection.Down;
                    result.MinimumRotations=resting[nodes[best].Cell]; result.FailureReason=null;
                    var alternatives = new List<Vector2Int>();
                    for (int a = 1; a < accepted.Count; a++) alternatives.Add(nodes[accepted[a]].Cell);
                    result.AlternativeGoals = alternatives;
                    var configurations = new List<int>();
                    foreach (int goalIndex in accepted) configurations.Add(nodes[goalIndex].Config);
                    result.GoalConfigurations = configurations;
                    return result;
                }
                if (expansions<=0 || ticks<=0) break;
            }
            return result;
        }

        private static int Distance(Vector2Int a, Vector2Int b) => Math.Abs(a.x-b.x)+Math.Abs(a.y-b.y);
    }
}
