using System.Reflection;
using GravityRoguelike.Combat;
using GravityRoguelike.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace GravityRoguelike.Tests
{
    public class VoidBatBossTests
    {
        private GameObject world, target, instance;
        private Tile tile;
        private RoomGrid grid;
        private VoidBatBoss boss;
        private static readonly RectInt Bounds = new RectInt(0, 0, 12, 12);

        [SetUp]
        public void Setup()
        {
            world = new GameObject("Boss test grid", typeof(Grid));
            var tiles = new GameObject("Walls", typeof(Tilemap), typeof(TilemapRenderer), typeof(TilemapCollider2D));
            tiles.transform.SetParent(world.transform);
            tiles.layer = LayerMask.NameToLayer("Ground");
            var map = tiles.GetComponent<Tilemap>();
            tile = ScriptableObject.CreateInstance<Tile>();
            tile.colliderType = Tile.ColliderType.Grid;
            for (int i = 0; i < 12; i++)
            {
                map.SetTile(new Vector3Int(i, 0), tile); map.SetTile(new Vector3Int(i, 11), tile);
                map.SetTile(new Vector3Int(0, i), tile); map.SetTile(new Vector3Int(11, i), tile);
            }
            tiles.GetComponent<TilemapCollider2D>().ProcessTilemapChanges();
            grid = world.AddComponent<RoomGrid>(); grid.solid = map;
            target = new GameObject("Target", typeof(BoxCollider2D)); target.transform.position = new Vector2(3.5f, 3.5f);
            instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/VoidBatBoss.prefab"));
            instance.transform.position = new Vector2(6.5f, 6.5f);
            boss = instance.GetComponent<VoidBatBoss>();
            // EditMode does not run MonoBehaviour lifecycle automatically.
            Invoke(instance.GetComponent<Health>(), "Awake");
            Invoke(instance.GetComponent<Health>(), "OnEnable");
            Invoke(boss, "Awake");
            boss.Configure(grid, target.transform, Bounds);
            Physics2D.SyncTransforms();
        }
        private static void Invoke(object owner, string method)
        {
            owner.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, null);
        }
        [TearDown]
        public void Cleanup()
        {
            Object.DestroyImmediate(instance); Object.DestroyImmediate(target); Object.DestroyImmediate(world); Object.DestroyImmediate(tile);
        }
        [Test]
        public void DormantBossDoesNotTakeDamageOrAttack()
        {
            Assert.That(boss.CurrentPhase, Is.EqualTo(VoidBatBoss.Phase.Dormant));
            Assert.That(boss.GetComponent<Collider2D>().enabled, Is.False);
            Assert.That(boss.BossHealth.TakeDamage(2), Is.False);
        }
        [Test]
        public void ActivatedBossHasThirtyHealthAndCannotBeKnockedBack()
        {
            boss.ActivateEncounter(); Invoke(boss.BossHealth, "OnEnable");
            Assert.That(boss.BossHealth.CurrentHealth, Is.EqualTo(30));
            Assert.That(boss.EncounterActive, Is.True);
            boss.BossHealth.TakeDamage(new DamageInfo { amount = 2, knockbackForce = 50, sourcePosition = Vector2.zero });
            Assert.That(boss.BossHealth.CurrentHealth, Is.EqualTo(28));
            Assert.That(boss.GetComponent<Rigidbody2D>().bodyType, Is.EqualTo(RigidbodyType2D.Kinematic));
            Assert.That(boss.GetComponent<Rigidbody2D>().linearVelocity, Is.EqualTo(Vector2.zero));
        }
        [Test]
        public void DeathFiresOnceAndRemovesDamageCollider()
        {
            boss.ActivateEncounter(); Invoke(boss.BossHealth, "OnEnable");
            int deaths = 0; boss.Died += _ => deaths++;
            boss.BossHealth.TakeDamage(1000);
            boss.BossHealth.TakeDamage(1000);
            Assert.That(deaths, Is.EqualTo(1));
            Assert.That(boss.CurrentPhase, Is.EqualTo(VoidBatBoss.Phase.Dead));
            Assert.That(boss.GetComponent<Collider2D>().enabled, Is.False);
        }
        [Test]
        public void SpawnAndMovementClearanceRejectsWallsAndOtherRooms()
        {
            Assert.That(VoidBatBoss.Fits(grid, Bounds, new Vector2(6.5f, 6.5f), boss.BodySize), Is.True);
            Assert.That(VoidBatBoss.Fits(grid, Bounds, new Vector2(.5f, .5f), boss.BodySize), Is.False);
            Assert.That(VoidBatBoss.Fits(grid, Bounds, new Vector2(15, 15), boss.BodySize), Is.False);
        }
        [Test]
        public void OffGridChargePositionCanEscapeAroundWallWithoutClipping()
        {
            for (int y = 1; y < 8; y++) grid.solid.SetTile(new Vector3Int(6, y, 0), tile);
            grid.solid.GetComponent<TilemapCollider2D>().ProcessTilemapChanges(); Physics2D.SyncTransforms();
            // Its containing cell centre is blocked for the body, but the actual position is clear.
            Vector2 start = new Vector2(5.1f, 4.2f);
            Vector2 size = Vector2.one;
            var route = BossFlightNavigation.Plan(grid, Bounds, size, start, new Vector2(8.5f, 4.5f));
            Assert.That(route, Is.Not.Null);
            Assert.That(route.Count, Is.GreaterThan(1));
            Vector2 previous = start;
            foreach (var point in route)
            {
                Assert.That(BossFlightNavigation.ClearSegment(grid, Bounds, size, previous, point), Is.True);
                previous = point;
            }
            Assert.That(previous.x, Is.GreaterThan(6));
        }

        [Test]
        public void InaccessibleTargetDoesNotKeepBossOnSameSpot()
        {
            for (int y = 1; y < 11; y++) grid.solid.SetTile(new Vector3Int(6, y, 0), tile);
            grid.solid.GetComponent<TilemapCollider2D>().ProcessTilemapChanges(); Physics2D.SyncTransforms();
            Vector2 start = new Vector2(3.5f, 4.5f);
            var route = BossFlightNavigation.Plan(grid, Bounds, Vector2.one, start, new Vector2(9.5f, 4.5f));
            Assert.That(route, Is.Not.Null);
            Assert.That(Vector2.Distance(route[route.Count - 1], start), Is.GreaterThan(.5f));
            Assert.That(route[route.Count - 1].x, Is.LessThan(6));
        }

        [Test]
        public void ChargeImmediatelyTransitionsToTakeoff()
        {
            boss.ActivateEncounter(); Invoke(boss.BossHealth, "OnEnable");
            var enter = typeof(VoidBatBoss).GetMethod("Enter", BindingFlags.Instance | BindingFlags.NonPublic);
            enter.Invoke(boss, new object[] { VoidBatBoss.Phase.Dash, -1f });
            typeof(VoidBatBoss).GetField("aim", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(boss, Vector2.right);
            Invoke(boss, "FixedUpdate");
            Assert.That(boss.CurrentPhase, Is.EqualTo(VoidBatBoss.Phase.Takeoff));
        }
        [TestCase(0, -1, 0)]
        [TestCase(1, 0, 90)]
        [TestCase(0, 1, 180)]
        [TestCase(-1, 0, 270)]
        public void GravityRotatesArtworkWithoutChangingCollisionFootprint(int x, int y, float angle)
        {
            var size = boss.BodySize;
            var position = boss.transform.position;
            var method = typeof(VoidBatBoss).GetMethod("AlignWithGravity", BindingFlags.Instance | BindingFlags.NonPublic);
            method.Invoke(boss, new object[] { new Vector2Int(x, y) });
            var art = boss.GetComponentInChildren<SpriteRenderer>();
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(art.transform.eulerAngles.z, angle)), Is.LessThan(.01f));
            Assert.That(boss.transform.rotation, Is.EqualTo(Quaternion.identity));
            Assert.That(boss.BodySize, Is.EqualTo(size));
            Assert.That(boss.transform.position, Is.EqualTo(position));
        }
        [Test]
        public void GoalStaysLockedUntilExplicitlyReleasedAndResetClearsLock()
        {
            var goal = target.AddComponent<DemoGoal>();
            goal.ResetGoal(); goal.SetLocked(true);
            Assert.That(goal.Locked, Is.True);
            Assert.That(target.GetComponent<Collider2D>().enabled, Is.False);
            goal.SetLocked(false);
            Assert.That(target.GetComponent<Collider2D>().enabled, Is.True);
            goal.SetLocked(true); goal.ResetGoal();
            Assert.That(goal.Locked || goal.Complete, Is.False);
        }
    }
}
