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
