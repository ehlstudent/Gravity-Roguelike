using System.Collections;
using System.Linq;
using GravityRoguelike.Combat;
using GravityRoguelike.Economy;
using GravityRoguelike.Run;
using GravityRoguelike.UI;
using GravityRoguelike.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace GravityRoguelike.Tests
{
    public class RedCoinTests
    {
        [TestCase(0)]
        [TestCase(2)]
        [TestCase(8)]
        public void OffersPreserveCombatAndSpecials(int offers)
        {
            for (int seed = 0; seed < 100; seed++)
            {
                var run = new PortalRun(seed, 60, 40, true, true, offers);
                int challenges = 0;
                for (int i = 0; i < PortalRun.RoomCount - 1; i++)
                {
                    var row = run.Options(i);
                    Assert.That(row.Count, Is.InRange(2, 3));
                    Assert.AreEqual(row.Count, row.Distinct().Count());
                    Assert.IsTrue(row.Contains(EncounterType.Normal) || row.Contains(EncounterType.Hard));
                    if (row.Contains(EncounterType.Challenge)) challenges++;
                    if (offers == 8 && i < 8) Assert.AreEqual(i + 1, challenges);
                    run.Reveal();
                    run.Choose(0);
                }
                Assert.AreEqual(offers, challenges);
                Assert.AreEqual(3, run.MerchantOffers);
                Assert.AreEqual(3, run.BossOffers);
            }
        }

        [Test]
        public void DeadlineAndDuplicatesCannotGrantExtraGold()
        {
            var path = Enumerable.Range(1, 8).Select(i => Vector2.right * (i * 2)).ToArray();
            Assert.IsNull(RedCoinChallenge.Plan(Vector2.zero, Vector2.left, path.Take(7).Concat(path.Take(7)).ToArray()));
            var round = RedCoinChallenge.Plan(Vector2.zero, Vector2.left, path);
            CollectionAssert.AreEqual(path, round.Coins);
            round.Start(10);
            round.Start(20);
            Assert.IsTrue(round.Collect(0, 20));
            Assert.IsFalse(round.Collect(0, 21));
            Assert.IsFalse(round.Collect(1, 40));
            Assert.IsTrue(round.Expire(40));
            round.Start(41);
            Assert.IsFalse(round.Running);
            Assert.IsFalse(round.Won);
            round.Reset();
            round.Start(50);
            for (int i = 0; i < 8; i++) Assert.IsTrue(round.Collect(i, 51 + i));
            Assert.IsTrue(round.Won);
            Assert.IsTrue(round.Finished);
            Assert.IsFalse(round.Collect(7, 60));
        }

        [UnityTest]
        public IEnumerator PlayChallengeAndReturn()
        {
            return CheckRoom("ProceduralGameplayDemo", false);
        }

        [UnityTest]
        public IEnumerator MainMenuChallengeTimesOutWithoutReward()
        {
            return CheckRoom("MainMenuDemo", true);
        }

        private static IEnumerator CheckRoom(string scene, bool timeout)
        {
            yield return new EnterPlayMode();
            bool background = Application.runInBackground;
            Application.runInBackground = true;
            try
            {
                EditorSceneManager.LoadSceneInPlayMode($"Assets/Scenes/{scene}.unity",
                    new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
                yield return null;
                float deadline = Time.realtimeSinceStartup + 60;
                if (timeout)
                {
                    yield return null;
                    Object.FindAnyObjectByType<FrontEndMenu>().Play();
                    var flow = Object.FindAnyObjectByType<RunFlowController>();
                    while (flow.CurrentState != RunFlowController.RunState.SelectingClass && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Assert.AreEqual(RunFlowController.RunState.SelectingClass, flow.CurrentState);
                    SelectedClass.Confirm(AssetDatabase.LoadAssetAtPath<ClassDefinition>("Assets/Data/Classes/Warrior.asset"));
                }
                while (RunEconomy.Current?.Player == null && Time.realtimeSinceStartup < deadline) yield return null;
                var run = RunEconomy.Current;
                Assert.NotNull(run?.Player);
                var demo = Object.FindAnyObjectByType<ProceduralGameplayDemo>();
                foreach (var enemy in Object.FindObjectsByType<Enemy>())
                    enemy.GetComponent<Health>().TakeDamage(10000);
                while (Time.timeScale <= 0 && Time.realtimeSinceStartup < deadline) yield return null;
                var portal = Enumerable.Range(0, demo.ChoiceCount).Select(demo.Choice)
                    .Single(p => p.Destination == EncounterType.Challenge);
                void Move(Vector2 position)
                {
                    run.PlayerBody.position = position;
                    run.PlayerBody.linearVelocity = Vector2.zero;
                    Physics2D.SyncTransforms();
                }
                Move(portal.transform.position);
                Assert.IsTrue(demo.TryUsePortal());
                yield return null;
                var challenge = demo.Challenge;
                Assert.NotNull(challenge);
                Assert.IsFalse(challenge.Running);
                // Dead enemies in the previous room may still be playing their death animation.
                Assert.IsFalse(Object.FindObjectsByType<Enemy>().Any(e => !e.GetComponent<Health>().IsDead));
                Move(challenge.Plate + Vector2.up * .55f);
                yield return null;
                Assert.IsTrue(challenge.Running);
                Assert.IsTrue(demo.ReturnPortal.Locked);
                Assert.AreEqual(0, demo.ChoiceCount);
                int before = run.Gold;
                if (timeout)
                {
                    float scale = Time.timeScale;
                    try
                    {
                        Time.timeScale = 0;
                        float paused = challenge.Remaining(Time.time);
                        yield return null;
                        Assert.AreEqual(paused, challenge.Remaining(Time.time));
                        Time.timeScale = 10;
                        deadline = Time.realtimeSinceStartup + 20;
                        while (challenge.Running && Time.realtimeSinceStartup < deadline) yield return null;
                    }
                    finally { Time.timeScale = scale; }
                }
                else
                {
                    foreach (var point in challenge.Coins)
                    {
                        Move(point);
                        yield return null;
                    }
                }
                Assert.IsTrue(challenge.Finished);
                Assert.AreEqual(!timeout, challenge.Won);
                int expected = before + (timeout ? 0 : 20);
                Assert.AreEqual(expected, run.Gold);
                Assert.IsFalse(demo.ReturnPortal.Locked);
                Assert.GreaterOrEqual(demo.ChoiceCount, 2);
                Move(demo.ReturnPortal.transform.position);
                Assert.IsTrue(demo.TryUsePortal());
                Move(portal.transform.position);
                Assert.IsTrue(demo.TryUsePortal());
                Assert.IsTrue(demo.Challenge.Finished);
                Assert.AreEqual(expected, run.Gold);
            }
            finally { Application.runInBackground = background; }
            yield return new ExitPlayMode();
        }
    }
}
