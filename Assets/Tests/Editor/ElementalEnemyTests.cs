using System.Reflection;
using GravityRoguelike.Combat;
using GravityRoguelike.World;
using NUnit.Framework;
using UnityEngine;

namespace GravityRoguelike.Tests
{
    public class ElementalEnemyTests
    {
        [TestCase(0, EnemyElement.Ice)]
        [TestCase(1, EnemyElement.Fire)]
        [TestCase(2, EnemyElement.Poison)]
        public void RoomSeedSelectsElement(int seed, EnemyElement expected)
        {
            Assert.AreEqual(expected, ProceduralGameplayDemo.ElementForSeed(seed));
        }

        [Test]
        public void StatusTimersFollowRefreshAndExpireWithLastTick()
        {
            var effects = new ElementalEffects();
            effects.Apply(EnemyElement.Ice, 10f);
            effects.Apply(EnemyElement.Poison, 10f);
            Assert.AreEqual(1f, effects.IceRemaining(11f));
            Assert.AreEqual(2f, effects.PoisonRemaining(11f));
            Assert.IsTrue(effects.ConsumePoisonTick(11.5f));
            Assert.AreEqual(1.5f, effects.PoisonRemaining(11.5f));
            effects.Apply(EnemyElement.Poison, 12f);
            Assert.AreEqual(0f, effects.IceRemaining(12f));
            Assert.AreEqual(2.5f, effects.PoisonRemaining(12f));
            Assert.IsTrue(effects.ConsumePoisonTick(13f));
            Assert.IsTrue(effects.ConsumePoisonTick(14.5f));
            Assert.AreEqual(0f, effects.PoisonRemaining(14.5f));
        }

        [Test]
        public void IceExpiresAndPoisonRefreshesWithoutStacking()
        {
            var effects = new ElementalEffects();
            effects.Apply(EnemyElement.Ice, 10f);
            effects.Apply(EnemyElement.Poison, 10f);
            effects.Apply(EnemyElement.Poison, 11f);
            Assert.IsTrue(effects.IsSlowed(11f));
            Assert.IsFalse(effects.ConsumePoisonTick(11f));
            Assert.IsTrue(effects.ConsumePoisonTick(11.5f));
            Assert.IsFalse(effects.IsSlowed(12f));
            Assert.IsTrue(effects.ConsumePoisonTick(13f));
            Assert.IsFalse(effects.IsPoisoned);
            Assert.IsFalse(effects.ConsumePoisonTick(15f));
        }

        [TestCase(EnemyElement.None, 1)]
        [TestCase(EnemyElement.Fire, 3)]
        [TestCase(EnemyElement.Ice, 1)]
        [TestCase(EnemyElement.Poison, 1)]
        public void OnlyFireAddsImmediateDamage(EnemyElement element, int damage)
        {
            var target = new GameObject("Elemental target");
            try
            {
                var hp = target.AddComponent<Health>();
                typeof(Health).GetMethod("OnEnable", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(hp, null);
                int before = hp.CurrentHealth;
                Assert.IsTrue(hp.TakeDamage(new DamageInfo { amount = 1, element = element }));
                Assert.AreEqual(before - damage, hp.CurrentHealth);
            }
            finally { Object.DestroyImmediate(target); }
        }
    }
}
