using System.Collections.Generic;
using System.Reflection;
using GravityRoguelike.World;
using NUnit.Framework;
using UnityEngine;

namespace GravityRoguelike.Tests
{
    public class RoomProgressionTests
    {
        [Test]
        public void CameraKeepsViewportInsideOffsetRoomAndCentersSmallRooms()
        {
            var bounds = new Rect(10, -20, 40, 20);
            Assert.AreEqual(new Vector2(18, -5),
                CameraFollow2D.ClampCenter(bounds, new Vector2(9, 2), new Vector2(8, 5)));
            Assert.AreEqual(new Vector2(42, -15),
                CameraFollow2D.ClampCenter(bounds, new Vector2(52, -25), new Vector2(8, 5)));
            Assert.AreEqual(bounds.center,
                CameraFollow2D.ClampCenter(bounds, Vector2.zero, new Vector2(24, 14)));
        }

        [Test]
        public void CoinMustFitCompletelyInsideLootArea()
        {
            var bounds = new Rect(-2, 4, 10, 5);
            Assert.IsTrue(Economy.GoldDropper.Fits(bounds, new Vector2(-1.5f, 8.5f), .5f));
            Assert.IsFalse(Economy.GoldDropper.Fits(bounds, new Vector2(-1.6f, 8.5f), .5f));
            Assert.IsFalse(Economy.GoldDropper.Fits(bounds, new Vector2(7.5f, 4.4f), .5f));
        }

        [TestCase(1f, 0f, -90f)]
        [TestCase(0f, 1f, 0f)]
        [TestCase(-1f, 0f, 90f)]
        [TestCase(0f, -1f, -180f)]
        public void ExitArrowPointsAlongScreenDirection(float x, float y, float expected)
        {
            Assert.That(GravityRoguelike.UI.PortalObjectiveHUD.BearingAngle(new Vector2(x, y)),
                Is.EqualTo(expected).Within(.001f));
        }
        private GameObject root;
        private ProceduralGameplayDemo demo;
        private Portal[] exits;
        private DemoGoal goal;
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private void Call(string method, params object[] args) => typeof(ProceduralGameplayDemo).GetMethod(method, Flags).Invoke(demo, args);

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Progression test");
            root.SetActive(false);
            demo = root.AddComponent<ProceduralGameplayDemo>();
            exits = (Portal[])typeof(ProceduralGameplayDemo).GetField("exits", Flags).GetValue(demo);
            for (int i = 0; i < exits.Length; i++)
            {
                var obj = new GameObject("Exit", typeof(BoxCollider2D), typeof(SpriteRenderer), typeof(Portal));
                obj.transform.SetParent(root.transform);
                exits[i] = obj.GetComponent<Portal>();
            }
            var end = new GameObject("Goal", typeof(BoxCollider2D), typeof(SpriteRenderer), typeof(DemoGoal));
            end.transform.SetParent(root.transform);
            goal = end.GetComponent<DemoGoal>();
            typeof(ProceduralGameplayDemo).GetField("goal", Flags).SetValue(demo, goal);
        }

        [TearDown] public void TearDown() => Object.DestroyImmediate(root);

        [Test]
        public void BossSelectionIsSeededAndCoversEveryRoomExceptFirst()
        {
            var slots = new HashSet<int>();
            for (int seed = -100; seed < 100; seed++)
            {
                int slot = ProceduralGameplayDemo.SelectBossRoom(seed);
                Assert.That(slot, Is.InRange(1, 4));
                Assert.That(ProceduralGameplayDemo.SelectBossRoom(seed), Is.EqualTo(slot));
                slots.Add(slot);
            }
            Assert.That(slots.Count, Is.EqualTo(4));
        }

        [Test]
        public void KillsAreRoomLocalCountOnceAndReset()
        {
            var tracked = (Dictionary<Enemy, int>)typeof(ProceduralGameplayDemo).GetField("enemyRooms", Flags).GetValue(demo);
            for (int i = 0; i < 5; i++) Call("UpdateRoomExit", i);
            for (int i = 0; i < 5; i++)
            {
                var obj = new GameObject("Enemy");
                obj.SetActive(false);
                obj.transform.SetParent(root.transform);
                var enemy = obj.AddComponent<WalkerEnemy>();
                tracked.Add(enemy, 0);
                Call("OnRoomEnemyDied", enemy);
                Call("OnRoomEnemyDied", enemy);
                Assert.That(exits[0].Locked, Is.EqualTo(i < 4));
            }
            Assert.That(exits[1].Locked, Is.True);
            Assert.That(goal.Locked, Is.True);
            Assert.That(exits[0].GetComponent<SpriteRenderer>().color.b, Is.GreaterThan(exits[0].GetComponent<SpriteRenderer>().color.r));
            Call("ClearRoomKills");
            Call("UpdateRoomExit", 0);
            Assert.That(exits[0].Locked, Is.True);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void BossExitRequiresBossInsteadOfFiveKills(int slot)
        {
            typeof(ProceduralGameplayDemo).GetField("<BossRoomIndex>k__BackingField", Flags).SetValue(demo, slot);
            var kills = (int[])typeof(ProceduralGameplayDemo).GetField("roomKills", Flags).GetValue(demo);
            kills[slot] = 5;
            Call("UpdateRoomExit", slot);
            Assert.That(slot == 4 ? goal.Locked : exits[slot].Locked, Is.True);
            kills[slot] = 0;
            typeof(ProceduralGameplayDemo).GetField("bossDefeated", Flags).SetValue(demo, true);
            Call("UpdateRoomExit", slot);
            Assert.That(slot == 4 ? goal.Locked : exits[slot].Locked, Is.False);
        }
    }
}
