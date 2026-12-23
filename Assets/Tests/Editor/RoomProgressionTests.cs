using System.Collections.Generic;
using GravityRoguelike.World;
using NUnit.Framework;
using UnityEngine;

namespace GravityRoguelike.Tests
{
    public class RoomProgressionTests
    {
        [Test]
        public void RoomLabelsFollowPortalChoicesAndBacktracking()
        {
            var run = new PortalRun(42, 60, 40, true, true);
            Assert.AreEqual("1/10", run.RoomLabel);
            for (int depth = 1; depth < PortalRun.RoomCount; depth++)
            {
                string previous = run.RoomLabel;
                for (int i = 0; i < run.Options(depth - 1).Count; i++)
                {
                    run.Reveal();
                    Assert.IsTrue(run.Choose(i));
                    Assert.AreEqual($"{depth + 1}{"ABC"[i]}/10", run.RoomLabel);
                    Assert.IsTrue(run.Back());
                    Assert.AreEqual(previous, run.RoomLabel);
                }
                run.Reveal();
                Assert.IsTrue(run.Choose(1));
            }
            Assert.AreEqual("10B/10", run.RoomLabel);
            run.Reset();
            Assert.AreEqual("1/10", run.RoomLabel);
        }

        [Test]
        public void BacktrackingRestoresBranchAndCountsEachOfferOnlyOnce()
        {
            var run = new PortalRun(42, 60, 40, true, true);
            Assert.IsFalse(run.Back());
            for (int i = 0; i < PortalRun.RoomCount - 1; i++)
            {
                Assert.IsTrue(run.Reveal());
                Assert.IsTrue(run.Choose(i % 2));
            }
            for (int i = PortalRun.RoomCount - 2; i >= 0; i--)
            {
                Assert.IsTrue(run.Back());
                Assert.AreEqual(i == 0 ? 0 : (i - 1) % 2, run.CurrentOption);
                Assert.IsTrue(run.Reveal());
            }
            Assert.IsFalse(run.Back());
            Assert.AreEqual(3, run.MerchantOffers);
            Assert.AreEqual(3, run.BossOffers);
            Assert.IsTrue(run.Choose(1));
            Assert.AreEqual(1, run.CurrentOption);
            run.Reset();
            Assert.IsFalse(run.Back());
            Assert.AreEqual(0, run.CurrentOption);
        }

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
        [Test]
        public void SeededChoicesAreDistinctAndSpecialOffersAreCountedOnce()
        {
            for (int seed = 0; seed < 1000; seed++)
            {
                var run = new PortalRun(seed, 60, 40, true, true);
                var repeat = new PortalRun(seed, 60, 40, true, true);
                for (int depth = 0; depth < PortalRun.RoomCount - 1; depth++)
                {
                    Assert.AreEqual(depth, run.Depth);
                    var row = run.Options(depth);
                    CollectionAssert.AreEqual(row, repeat.Options(depth));
                    Assert.That(row.Count, Is.InRange(2, 3));
                    var types = new HashSet<EncounterType>(row);
                    Assert.AreEqual(row.Count, types.Count);
                    Assert.IsTrue(types.Contains(EncounterType.Normal) || types.Contains(EncounterType.Hard));
                    Assert.IsFalse(run.Choose(0));
                    Assert.IsTrue(run.Reveal());
                    Assert.IsFalse(run.Reveal());
                    Assert.IsFalse(run.Choose(row.Count));
                    Assert.IsTrue(run.Choose(seed % row.Count));
                    if (depth % 3 == 2)
                    {
                        Assert.AreEqual((depth + 1) / 3, run.BossOffers);
                        Assert.AreEqual((depth + 1) / 3, run.MerchantOffers);
                    }
                }
                Assert.IsFalse(run.Reveal());
                Assert.IsEmpty(run.Options(run.Depth));
                run.Reset();
                Assert.AreEqual(0, run.Depth);
                Assert.AreEqual(0, run.BossOffers);
                Assert.AreEqual(0, run.MerchantOffers);
                Assert.IsFalse(run.Open);
            }
        }

        [Test]
        public void CombatWeightsAffectSingleCombatSlotsWithoutChangingSpecialOffers()
        {
            int changed = 0;
            for (int seed = 0; seed < 100; seed++)
            {
                var normal = new PortalRun(seed, 99, 1, true, true);
                var hard = new PortalRun(seed, 1, 99, true, true);
                for (int depth = 0; depth < PortalRun.RoomCount - 1; depth++)
                {
                    var a = normal.Options(depth);
                    var b = hard.Options(depth);
                    Assert.AreEqual(a.Count, b.Count);
                    for (int i = 0; i < a.Count; i++)
                    {
                        if (a[i] == EncounterType.Boss || a[i] == EncounterType.Merchant)
                        {
                            Assert.AreEqual(a[i], b[i]);
                            if (a.Count == 2 && a[1-i] == EncounterType.Normal && b[1-i] == EncounterType.Hard)
                                changed++;
                        }
                    }
                }
            }
            Assert.Greater(changed, 200);
        }

        [Test]
        public void BossOffersFavorLaterDecisionsAndMissingPrefabsAreExcluded()
        {
            int[] counts = new int[3];
            for (int seed = 0; seed < 1000; seed++)
            {
                var run = new PortalRun(seed, 60, 40, true, true);
                for (int i = 0; i < 3; i++)
                    foreach (var type in run.Options(i))
                        if (type == EncounterType.Boss) counts[i]++;
            }
            Assert.Less(counts[0], counts[1]);
            Assert.Less(counts[1], counts[2]);
            var combat = new PortalRun(1, 60, 40, false, false);
            for (int i = 0; i < PortalRun.RoomCount - 1; i++)
                CollectionAssert.AreEquivalent(new[] { EncounterType.Normal, EncounterType.Hard }, combat.Options(i));
        }
    }
}
