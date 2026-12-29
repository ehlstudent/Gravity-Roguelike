using System.Reflection;
using GravityRoguelike.Combat;
using GravityRoguelike.UI;
using NUnit.Framework;
using UnityEngine;

namespace GravityRoguelike.Tests
{
    public class PlayerMobilityTests
    {
        private GameObject root;
        private PlayerController2D player;
        private Rigidbody2D body;
        private Vector2 originalGravity;

        private void Set(string name, object value) => typeof(PlayerController2D)
            .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(player, value);
        private object Call(string name) => typeof(PlayerController2D)
            .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(player, null);

        [SetUp]
        public void Setup()
        {
            originalGravity = Physics2D.gravity;
            root = new GameObject("Mobility test");
            root.SetActive(false);
            root.AddComponent<Health>();
            root.AddComponent<BoxCollider2D>();
            player = root.AddComponent<PlayerController2D>();
            body = root.GetComponent<Rigidbody2D>();
            body.gravityScale = 1.8f;
            Set("groundLayer", (LayerMask)1);
            Call("Awake");
        }

        [TearDown]
        public void Cleanup()
        {
            Object.DestroyImmediate(root);
            Physics2D.gravity = originalGravity;
        }

        [Test]
        public void IceCancelsDashAndBlocksAnotherEvenWithoutCooldown()
        {
            Set("dashCooldown", 0f);
            Assert.IsTrue((bool)Call("TryStartDash"));
            typeof(PlayerController2D).GetMethod("OnHit", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(player, new object[] { new DamageInfo { element = EnemyElement.Ice } });
            Assert.IsTrue(player.IsSlowed);
            Assert.IsFalse(player.IsDashing);
            Assert.IsFalse((bool)Call("TryStartDash"));
        }

        [Test]
        public void GroundJumpThenOneAirJumpButNoThirdJump()
        {
            Set("coyoteTimer", 0.1f);
            Assert.That(Call("TryJump"), Is.True);
            Assert.That(Call("TryJump"), Is.True);
            Assert.That(Call("TryJump"), Is.False);
            Assert.That(body.linearVelocity.y, Is.EqualTo(14f).Within(0.001f));
        }

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(180f)]
        [TestCase(270f)]
        public void AirJumpOpposesGravityAndRotationDoesNotRefillIt(float angle)
        {
            root.transform.rotation = Quaternion.Euler(0, 0, angle);
            body.linearVelocity = -(Vector2)root.transform.up * 20f;
            Assert.That(Call("TryJump"), Is.True);
            Assert.That(Vector2.Dot(body.linearVelocity, root.transform.up), Is.EqualTo(14f).Within(0.001f));
            root.transform.Rotate(0, 0, 90);
            Assert.That(Call("TryJump"), Is.False);
        }

        [Test]
        public void DashCooldownRemainsAfterDashEnds()
        {
            Assert.That(Call("TryStartDash"), Is.True);
            Assert.That(player.DashCooldownRemaining, Is.EqualTo(3f).Within(0.01f));
            Set("dashRemaining", 0f);
            Assert.That(Call("TryStartDash"), Is.False);
            Set("nextDashTime", Time.time - 0.01f);
            Assert.That(Call("TryStartDash"), Is.True);
        }

        [Test]
        public void FallingAcceleratesWithoutChangingLateralSpeed()
        {
            Physics2D.gravity = new Vector2(0, -10);
            body.linearVelocity = new Vector2(0, -4);
            Set("horizontalInput", 1f);
            Call("FixedUpdate");
            Assert.That(body.linearVelocity.x, Is.EqualTo(7f).Within(0.001f));
            Assert.That(body.linearVelocity.y, Is.EqualTo(-4f - 10f * 1.8f * 0.4f * Time.fixedDeltaTime).Within(0.001f));
        }

        [Test]
        public void DashSweepStopsBeforeWall()
        {
            root.SetActive(true);
            var wall = new GameObject("Dash wall", typeof(BoxCollider2D));
            try
            {
                wall.transform.position = new Vector3(0.8f, 0f, 0f);
                wall.transform.localScale = new Vector3(0.1f, 5f, 1f);
                Physics2D.SyncTransforms();
                Set("horizontalInput", 1f);
                Call("TryStartDash");
                Call("FixedUpdate");
                Assert.That(player.IsDashing, Is.False);
                Assert.That(body.linearVelocity.x * Time.fixedDeltaTime, Is.LessThanOrEqualTo(0.25f));
            }
            finally { Object.DestroyImmediate(wall); }
        }

        [Test]
        public void HealthBarReflectsDamageHealingAndDeath()
        {
            var target = new GameObject("Health bar test", typeof(Health), typeof(EnemyHealthBar));
            try
            {
                var health = target.GetComponent<Health>();
                var bar = target.GetComponent<EnemyHealthBar>();
                target.SendMessage("Awake");
                target.SendMessage("OnEnable", SendMessageOptions.DontRequireReceiver);
                Assert.That(bar.IsVisible, Is.False);
                health.TakeDamage(1);
                Assert.That(bar.IsVisible, Is.True);
                Assert.That(bar.Fill, Is.EqualTo(2f / 3f).Within(0.001f));
                health.Heal(1);
                Assert.That(bar.IsVisible, Is.False);
                health.TakeDamage(3);
                Assert.That(bar.IsVisible, Is.False);
            }
            finally { Object.DestroyImmediate(target); }
        }
    }
}
