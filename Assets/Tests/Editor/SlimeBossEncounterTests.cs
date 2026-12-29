using System;
using System.Collections;
using System.Linq;
using GravityRoguelike.Combat;
using GravityRoguelike.Economy;
using GravityRoguelike.World;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class SlimeBossEncounterTests
{
    private static IEnumerator Until(Func<bool> condition, float seconds, string message)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!condition() && Time.realtimeSinceStartup < until) yield return null;
        Assert.IsTrue(condition(),message);
    }

    [UnityTest]
    public IEnumerator BatThenSlimeInGeneratedRooms()
    {
        if (!Application.isPlaying) EditorSceneManager.OpenScene("Assets/Scenes/ProceduralGameplayDemo.unity");
        yield return new EnterPlayMode();
        bool background = Application.runInBackground;
        Application.runInBackground = true;
        try { yield return Encounter(); }
        finally { Application.runInBackground = background; }
        yield return new ExitPlayMode();
    }

    private static IEnumerator Encounter()
    {
        var demo = Object.FindAnyObjectByType<ProceduralGameplayDemo>();
        yield return Until(() => RunEconomy.Current?.Player != null,90,"Demo did not start.");
        var economy = RunEconomy.Current;
        bool batSeen = false;
        while (!(demo.CurrentBoss is SlimeBossController))
        {
            if (demo.CurrentBoss != null)
            {
                Assert.IsFalse(batSeen,"A second bat spawned before the slime.");
                Assert.IsInstanceOf<VoidBatBoss>(demo.CurrentBoss);
                batSeen = true;
            }
            foreach (var enemy in Object.FindObjectsByType<Enemy>())
                enemy.GetComponent<Health>().TakeDamage(10000);
            yield return Until(() => demo.ChoiceCount > 0 && Time.timeScale > 0,5,"Exits did not open.");
            int choice = Enumerable.Range(0,demo.ChoiceCount).FirstOrDefault(i => demo.Choice(i).Destination == EncounterType.Boss);
            var exit = demo.Choice(choice);
            economy.PlayerBody.position = exit.transform.position;
            economy.PlayerBody.linearVelocity = Vector2.zero;
            Physics2D.SyncTransforms();
            yield return Until(() => demo.CanChoose(choice),5,"Cannot enter selected portal.");
            Assert.IsTrue(demo.TryUsePortal());
        }
        Assert.IsTrue(batSeen);
        var boss = (SlimeBossController)demo.CurrentBoss;
        var box = boss.GetComponent<BoxCollider2D>();
        var hp = boss.GetComponent<Health>();
        var playerHP = economy.Player.GetComponent<Health>();
        var animator = boss.GetComponent<Animator>();
        var field = RoomGravityField.At(box.bounds.center);
        int original = field.IsHorizon ? field.ConvergingConfiguration : field.Configuration;
        int turns = 0, heavyHits = 0;
        Action<RoomGravityField,int,Vector2Int> turned = (f,s,d) => { if (f == field) turns++; };
        Action<DamageInfo> damaged = hit => { if (hit.heavyKnockbackSeconds > 0) heavyHits++; };
        GravityRotator.SectionRotated += turned;
        playerHP.Damaged += damaged;
        try
        {
            economy.PlayerBody.position = box.bounds.center + boss.transform.right*(box.size.x*boss.transform.lossyScale.x*.5f+.45f);
            Physics2D.SyncTransforms();
            yield return Until(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Attack"),8,"Missing normal spike attack.");
            yield return Until(() => boss.GetComponent<ShadowSlimeCombat>().CanStartSpecial,5,"Spike cooldown did not finish.");
            playerHP.Heal(playerHP.MaxHealth);
            Assert.IsTrue(boss.BeginChaos());
            Assert.AreEqual(SlimeBossController.Phase.Telegraph,boss.CurrentPhase);
            yield return Until(() => boss.CurrentPhase == SlimeBossController.Phase.Flight,5,"Missing first flight.");
            economy.PlayerBody.position = box.bounds.center;
            Physics2D.SyncTransforms();
            yield return Until(() => heavyHits > 0,2,"Flight failed to deal heavy contact damage.");
            playerHP.Heal(playerHP.MaxHealth);
            // Keep the witness alive after measuring one real contact.
            var playerData = new UnityEditor.SerializedObject(playerHP);
            playerData.FindProperty("invincibilityDuration").floatValue = 50;
            playerData.ApplyModifiedPropertiesWithoutUndo();
            yield return Until(() => boss.CurrentPhase == SlimeBossController.Phase.Exhausted,30,"Missing landed recovery.");
            Assert.GreaterOrEqual(turns,boss.Definition.gravityChanges);
            yield return Until(() => field.Configuration == original,12,"Room gravity did not restore.");
            BossId? defeated = null;
            boss.BossDefeated += id => defeated = id;
            int goldBefore = economy.Gold;
            hp.TakeDamage(10000);
            yield return Until(() => defeated.HasValue,3,"Missing death-clip reward.");
            Assert.AreEqual(BossId.Slime,defeated);
            Assert.IsFalse(demo.CurrentExitLocked);
            Assert.IsTrue(Object.FindObjectsByType<GoldPickup>().Length > 0 || economy.Gold > goldBefore);
            var run = (PortalRun)typeof(ProceduralGameplayDemo).GetField("run",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(demo);
            CollectionAssert.AreEqual(new[]{ BossId.Bat, BossId.Slime },run.DefeatedBosses);
            Assert.AreEqual(BossId.Bat,BossSelector.Choose(run.DefeatedBosses,BossFallback.LeastRecentlyDefeated));
            run.Reset();
            Assert.IsEmpty(run.DefeatedBosses);
            Assert.AreEqual(BossId.Bat,BossSelector.Choose(run.DefeatedBosses,BossFallback.LeastRecentlyDefeated));
        }
        finally
        {
            GravityRotator.SectionRotated -= turned;
            playerHP.Damaged -= damaged;
        }
    }
}

