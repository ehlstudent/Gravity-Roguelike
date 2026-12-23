using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace GravityRoguelike.Tests
{
    public class EnemySearchBoundsTests
    {
        [Test]
        public void FloodFillIsBoundedEvenWithNoWallsAndDiscardsIncompleteResults()
        {
            var bounds = new RectInt(-4, -2, 8, 4);
            var cells = RoomGrid.CollectReachable(Vector2Int.zero, bounds, p =>
            {
                Assert.IsTrue(bounds.Contains(p));
                return p.x == -1;
            });
            Assert.AreEqual(16, cells.Count);
            Assert.IsTrue(cells.TrueForAll(p => p.x >= 0));
            Assert.IsEmpty(RoomGrid.CollectReachable(Vector2Int.zero, bounds, p => true));
            Assert.IsEmpty(RoomGrid.CollectReachable(Vector2Int.zero, new RectInt(0, 0, 100, 100), p => false));
            Assert.AreEqual(Pathfinder.MaxSearchCells, RoomGrid.CollectReachable(Vector2Int.zero,
                new RectInt(0, 0, Pathfinder.MaxSearchCells, 1), p => false).Count);
        }

        [Test]
        public void AStarRejectsOutsideTargetsAndCannotDetourThroughAnotherRoom()
        {
            var bounds = new RectInt(-2, -1, 5, 3);
            int calls = 0;
            IEnumerable<Vector2Int> Neighbors(Vector2Int p)
            {
                calls++;
                Assert.IsTrue(bounds.Contains(p));
                yield return p + Vector2Int.up;
                yield return p + Vector2Int.down;
                if (p.y > 1 || p.x != -1) yield return p + Vector2Int.right;
            }

            var start = new Vector2Int(-2, 0);
            Assert.IsNull(Pathfinder.FindPath(start, new Vector2Int(3, 0), Neighbors, bounds));
            Assert.AreEqual(0, calls);
            Assert.IsNull(Pathfinder.FindPath(start, Vector2Int.right, Neighbors, bounds));
            Assert.AreEqual(6, calls);
            CollectionAssert.AreEqual(new[] { Vector2Int.left },
                Pathfinder.FindPath(start, Vector2Int.left, Neighbors, bounds));
        }

        [Test]
        public void UnboundedNeighborSourceStopsAtSafetyLimit()
        {
            int calls = 0;
            IEnumerable<Vector2Int> East(Vector2Int cell)
            {
                if (++calls > Pathfinder.MaxSearchCells) Assert.Fail("Search exceeded the budget.");
                yield return cell + Vector2Int.right;
            }
            Assert.IsNull(Pathfinder.FindPath(Vector2Int.zero, Vector2Int.left, East));
            Assert.AreEqual(Pathfinder.MaxSearchCells, calls);
        }

        [Test]
        public void SpawnFloodFillRejectsEmptyMapsAndRespectsOpenRoomEdges()
        {
            var root = new GameObject("Grid", typeof(Grid));
            var tile = ScriptableObject.CreateInstance<Tile>();
            try
            {
                var grid = root.AddComponent<RoomGrid>();
                var bounds = new RectInt(-1, -1, 3, 3);
                Assert.IsEmpty(grid.GetReachableCells(Vector2Int.zero));
                grid.solid = new GameObject("Tiles", typeof(Tilemap)).GetComponent<Tilemap>();
                grid.solid.transform.SetParent(root.transform);
                grid.ActiveRoom = bounds;
                Assert.IsEmpty(grid.GetReachableCells(Vector2Int.zero));
                grid.solid.SetTile(Vector3Int.up, tile);
                grid.solid.SetTile(new Vector3Int(5, 5, 0), tile);
                var cells = grid.GetReachableCells(Vector2Int.zero);
                Assert.AreEqual(8, cells.Count);
                Assert.IsTrue(cells.TrueForAll(bounds.Contains));
                Assert.IsEmpty(grid.GetReachableCells(Vector2Int.up));
                Assert.IsEmpty(grid.GetReachableCells(Vector2Int.right * 2));
                Assert.IsEmpty(grid.GetReachableCells(Vector2Int.zero, new RectInt(0, 0, 100, 100)));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(tile);
            }
        }
    }
}
