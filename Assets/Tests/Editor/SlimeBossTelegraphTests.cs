using System.Collections;
using GravityRoguelike.Combat;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public class SlimeBossTelegraphTests
{
    [UnityTest]
    public IEnumerator PullFollowupAndAnnouncedFlights()
    {
        if (!Application.isPlaying) EditorSceneManager.OpenScene("Assets/Scenes/SlimeBossScene.unity");
        yield return new EnterPlayMode();
        bool background = Application.runInBackground;
        Application.runInBackground = true;
        try { yield return Fight(); }
        finally { Application.runInBackground = background; }
        yield return new ExitPlayMode();
    }

    private static IEnumerator Fight()
    {
        yield return null;
        var boss = Object.FindFirstObjectByType<SlimeBossController>();
        var player = Object.FindFirstObjectByType<PlayerController2D>();
        var body = player.GetComponent<Rigidbody2D>();
        var box = boss.GetComponent<BoxCollider2D>();
        var hurt = boss.transform.Find("Hurtbox").GetComponent<BoxCollider2D>();
        var cue = boss.transform.Find("Attack warning").GetComponent<SpriteRenderer>();
        var hp = new SerializedObject(player.GetComponent<Health>());
        hp.FindProperty("invincibilityDuration").floatValue = 60;
        hp.ApplyModifiedPropertiesWithoutUndo();
        Assert.Greater(hurt.bounds.size.x,box.bounds.size.x);
        Assert.NotNull(player.GetComponentInChildren<Sword>());

        // Start beyond suction reach. The boss must pursue before the pull can start.
        float radius = boss.Definition.suctionRange * box.bounds.size.x;
        body.position = (Vector2)box.bounds.center + Vector2.right*(radius+7) + Vector2.up*5;
        float until = Time.realtimeSinceStartup+45;
        bool inhale = false, pull = false, followup = false, chaos = false, exhausted = false;
        float startDistance = 0, nearest = float.PositiveInfinity;
        int warnings = 0;
        bool lastLane = false;
        while (Time.realtimeSinceStartup < until && !exhausted)
        {
            yield return null;
            var phase = boss.CurrentPhase;
            float distance = Vector2.Distance(body.position,box.bounds.center);
            if (phase == SlimeBossController.Phase.Inhale && !inhale && cue.enabled)
            {
                var playerCenter = player.GetComponent<Collider2D>().bounds.center;
                Assert.LessOrEqual(Vector2.Distance(playerCenter, box.bounds.center), radius + .1f);
                inhale = true;
            }
            if (phase == SlimeBossController.Phase.Pull)
            {
                if (!pull) startDistance = distance;
                pull = true;
                nearest = Mathf.Min(nearest,distance);
            }
            if (pull && boss.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Attack")) followup = true;
            if (followup && !chaos) chaos = boss.BeginChaos();
            bool lane = chaos && cue.enabled &&
                (phase == SlimeBossController.Phase.Telegraph || phase == SlimeBossController.Phase.WallPause);
            if (lane && !lastLane) warnings++;
            lastLane = lane;
            if (chaos && phase == SlimeBossController.Phase.Flight) Assert.IsFalse(cue.enabled);
            exhausted = chaos && phase == SlimeBossController.Phase.Exhausted && cue.enabled;
        }
        Assert.IsTrue(inhale && pull && nearest < startDistance && followup,
            $"Inhale {inhale}, pull {pull}, distance {startDistance} -> {nearest}, spikes {followup}");
        Assert.IsTrue(exhausted,"The announced launches must end in visible exhaustion.");
        Assert.AreEqual(boss.Definition.minLaunches,warnings);
    }
}
