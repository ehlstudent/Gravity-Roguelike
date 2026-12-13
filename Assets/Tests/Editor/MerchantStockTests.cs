using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GravityRoguelike.Combat;
using GravityRoguelike.Economy;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GravityRoguelike.Tests
{
    public class MerchantStockTests
    {
        [TestCase("Warrior")]
        [TestCase("Archer")]
        [TestCase("Mage")]
        public void RerollsSellEveryEligibleSkill(string role)
        {
            var pool=AssetDatabase.LoadAssetAtPath<ShopPoolDefinition>("Assets/Data/Economy/Lantern Exchange.asset");
            var choice=role=="Warrior" ? pool.warrior : role=="Mage" ? pool.mage : pool.archer;
            var expected=AssetDatabase.FindAssets("t:UpgradeDefinition",new[]{"Assets/SkillUpgrades"})
                .Select(guid=>AssetDatabase.LoadAssetAtPath<UpgradeDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(skill=>skill is GlobalUpgradeDefinition || role=="Warrior" && skill is SwordUpgradeDefinition ||
                    role=="Mage" && skill is MageUpgradeDefinition || role=="Archer" && skill is ArcherUpgradeDefinition).ToList();
            var actor=Object.Instantiate(choice.PlayerPrefab);
            try
            {
                var hp=actor.GetComponent<Health>();
                typeof(Health).GetMethod("OnEnable",BindingFlags.NonPublic | BindingFlags.Instance).Invoke(hp,null);
                RunEconomy.Begin(pool,1024);
                var run=RunEconomy.Current;
                run.Bind(actor.GetComponent<PlayerController2D>(),choice);
                run.Enter(2,true);
                var first=run.Stock().ToList();
                Assert.AreEqual(pool.stockSize,first.Count);
                Assert.IsFalse(run.TryReroll());
                CollectionAssert.AreEqual(first,run.Stock());
                run.AddGold(1000);
                Assert.IsTrue(run.TryReroll());
                Assert.AreEqual(1000-pool.rerollPrice,run.Gold);
                Assert.That(run.Stock().Except(first),Is.Not.Empty);
                var purchased=new HashSet<UpgradeDefinition>();
                for (int roll=0;roll<32;roll++)
                {
                    foreach (var item in run.Stock())
                    {
                        Assert.IsTrue(item.AvailableTo(choice));
                        if (item.skill==null) continue;
                        CollectionAssert.Contains(expected,item.skill);
                        Assert.IsTrue(run.Buy(item),item.title);
                        Assert.IsFalse(run.Buy(item));
                        purchased.Add(item.skill);
                    }
                    if (purchased.Count==expected.Count) break;
                    Assert.IsTrue(run.TryReroll());
                }
                CollectionAssert.AreEquivalent(expected,purchased);
                var globals=actor.GetComponentInChildren<GlobalUpgrades>(true);
                Assert.Greater(globals.HealPerKill,0);
                Assert.IsTrue(hp.IsMaxHealthLocked);
                if (role=="Warrior") Assert.IsTrue(actor.GetComponentInChildren<SwordUpgrades>(true).HasSecondSword);
                if (role=="Archer") Assert.IsTrue(actor.GetComponentInChildren<ArcherUpgrades>(true).PointBlankEnabled);
                if (role=="Mage") Assert.Greater(actor.GetComponentInChildren<MageUpgrades>(true).ExplosionRadius,0);
                RunEconomy.End();
                Assert.AreEqual(0,globals.HealPerKill);
                Assert.IsFalse(hp.IsMaxHealthLocked);
            }
            finally { RunEconomy.End(); Object.DestroyImmediate(actor); }
        }

        [Test]
        public void WheelDeltaIsCappedAndStopsAtTheListEnds()
        {
            var root=new GameObject("Viewport",typeof(RectTransform));
            try
            {
                var scroll=root.AddComponent<MerchantScrollRect>();
                scroll.viewport=(RectTransform)root.transform;
                scroll.viewport.sizeDelta=new Vector2(400,320);
                scroll.content=new GameObject("Rows",typeof(RectTransform)).GetComponent<RectTransform>();
                scroll.content.SetParent(scroll.viewport,false);
                scroll.content.sizeDelta=new Vector2(400,480);
                scroll.scrollSensitivity=8;
                var wheel=new PointerEventData(null) {scrollDelta=new Vector2(0,-120)};
                scroll.OnScroll(wheel);
                Assert.AreEqual(8,scroll.content.anchoredPosition.y);
                scroll.content.anchoredPosition=new Vector2(0,159);
                scroll.OnScroll(wheel);
                Assert.AreEqual(160,scroll.content.anchoredPosition.y);
                scroll.content.anchoredPosition=Vector2.zero;
                wheel.scrollDelta=Vector2.up*120;
                scroll.OnScroll(wheel);
                Assert.AreEqual(0,scroll.content.anchoredPosition.y);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
