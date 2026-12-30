using System.Collections.Generic;
using GravityRoguelike.World.Stages;
using NUnit.Framework;

namespace GravityRoguelike.Tests
{
    /// <summary>Pure data checks for the stage maze generator (no scene needed).</summary>
    public class StageLayoutTests
    {
        [Test]
        public void EveryRoomIsReachableAndDoorsArePaired()
        {
            for (int seed = 0; seed < 200; seed++)
            for (int stage = 1; stage <= 8; stage += 7)
            {
                var layout = StageLayout.Generate(seed, stage);
                var distances = layout.Distances(layout.Start);
                foreach (var room in layout.Rooms)
                {
                    Assert.GreaterOrEqual(distances[room.Id], 0, $"seed {seed}: {room} is unreachable");
                    Assert.LessOrEqual(room.LinkCount, 4);
                    foreach (var direction in room.Links())
                        Assert.AreSame(room, room.Neighbor(direction).Neighbor(StageLayout.Opposite(direction)),
                            $"seed {seed}: door {direction} of {room} has no way back");
                }
            }
        }

        [Test]
        public void SpecialRoomsAreUniqueAndApart()
        {
            for (int seed = 0; seed < 200; seed++)
            {
                var layout = StageLayout.Generate(seed, 1);
                var counts = new Dictionary<StageRoomType, int>();
                foreach (var room in layout.Rooms)
                    counts[room.Type] = counts.TryGetValue(room.Type, out int n) ? n + 1 : 1;
                Assert.AreEqual(1, counts[StageRoomType.Start]);
                Assert.AreEqual(1, counts[StageRoomType.Boss]);
                Assert.AreEqual(1, counts[StageRoomType.Exit]);
                Assert.LessOrEqual(counts.TryGetValue(StageRoomType.Merchant, out int merchants) ? merchants : 0, 1);
                Assert.GreaterOrEqual(layout.Boss.Distance, 3, $"seed {seed}: boss too close to the start");
                Assert.GreaterOrEqual(layout.Distances(layout.Boss)[layout.Exit.Id], 2, $"seed {seed}: exit next to boss");
            }
        }

        [Test]
        public void SameSeedSameStageGivesSameMaze()
        {
            var a = StageLayout.Generate(1234, 3);
            var b = StageLayout.Generate(1234, 3);
            Assert.AreEqual(a.Rooms.Count, b.Rooms.Count);
            for (int i = 0; i < a.Rooms.Count; i++)
            {
                Assert.AreEqual(a.Rooms[i].Cell, b.Rooms[i].Cell);
                Assert.AreEqual(a.Rooms[i].Type, b.Rooms[i].Type);
                Assert.AreEqual(a.Rooms[i].LinkCount, b.Rooms[i].LinkCount);
            }
        }

        [Test]
        public void DifficultyKeepsGrowing()
        {
            var first = StageDifficulty.For(1);
            var later = StageDifficulty.For(12);
            Assert.Greater(later.RoomCount, first.RoomCount);
            Assert.Greater(later.EnemyHealth, first.EnemyHealth);
            Assert.Greater(later.EnemyDamage, first.EnemyDamage);
            Assert.IsTrue(StageDifficulty.For(5).IsMilestone);
            Assert.IsFalse(StageDifficulty.For(4).IsMilestone);
        }
    }
}
