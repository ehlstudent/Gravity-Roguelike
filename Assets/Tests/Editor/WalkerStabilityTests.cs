using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace GravityRoguelike.Tests
{
    public class WalkerStabilityTests
    {
        private GameObject root, actor;
        private Tile tile;
        private RoomGrid grid;
        private WalkerEnemy walker;
        private Rigidbody2D body;

        private object Call(string method, params object[] args) => typeof(WalkerEnemy)
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(walker, args);

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Walker stability grid", typeof(Grid), typeof(RoomGrid));
            root.transform.position = new Vector3(-4000, -4000);
            var terrain = new GameObject("Terrain", typeof(Tilemap), typeof(TilemapCollider2D));
            terrain.transform.SetParent(root.transform, false);
            grid = root.GetComponent<RoomGrid>();
            grid.solid = terrain.GetComponent<Tilemap>();
            tile = ScriptableObject.CreateInstance<Tile>();
            tile.colliderType = Tile.ColliderType.Grid;
            actor = new GameObject("Walker", typeof(BoxCollider2D), typeof(WalkerEnemy));
            walker = actor.GetComponent<WalkerEnemy>();
            // EditMode tests do not invoke gameplay Awake automatically.
            Call("Awake");
            body = actor.GetComponent<Rigidbody2D>();
            walker.Init(grid, root.transform);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(actor);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(tile);
        }

        [TestCase(-0.02f)]
        [TestCase(0f)]
        [TestCase(0.02f)]
        public void SingleCellPlatformDoesNotAlternateDirection(float offset)
        {
            grid.solid.SetTile(Vector3Int.zero, tile);
            var cell = new Vector2Int(0, 1);
            body.position = grid.CellToWorld(cell) + Vector2.right * offset;
            for (int tick = 0; tick < 100; tick++)
            {
                Assert.That(Call("TurnIfAtEdge", cell, Vector2Int.down), Is.False);
                Assert.That(typeof(WalkerEnemy).GetField("patrolSign", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(walker), Is.EqualTo(1));
            }
        }

        [Test]
        public void NormalLedgeReversesOnlyOnceAndCanResumeWhenGroundIsAdded()
        {
            grid.solid.SetTile(Vector3Int.zero, tile);
            var cell = new Vector2Int(0, 1);
            body.position = grid.CellToWorld(cell);
            Assert.That(Call("TurnIfAtEdge", cell, Vector2Int.down), Is.False);
            grid.solid.SetTile(Vector3Int.left, tile);
            Assert.That(Call("TurnIfAtEdge", cell, Vector2Int.down), Is.True);
            Assert.That(Call("TurnIfAtEdge", cell, Vector2Int.down), Is.True);
            Assert.That(typeof(WalkerEnemy).GetField("patrolSign", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(walker), Is.EqualTo(-1));
        }

        [Test]
        public void WideBodyStopsAtTerrainButCanMoveAway()
        {
            var collider = actor.GetComponent<BoxCollider2D>();
            collider.size = new Vector2(1.275f, 0.85f); // Actual slime world dimensions.
            grid.solid.SetTile(new Vector3Int(1, 1, 0), tile);
            grid.solid.GetComponent<TilemapCollider2D>().ProcessTilemapChanges();
            body.position = (Vector2)root.transform.position + new Vector2(0.34f, 1.5f);
            Physics2D.SyncTransforms();
            float toward = (float)Call("LimitSpeedAtWall", Vector2.right, 2.5f);
            Assert.That(toward, Is.LessThan(0.3f));
            Assert.That((float)Call("LimitSpeedAtWall", Vector2.right, -2.5f), Is.EqualTo(-2.5f));
        }
    }
}
