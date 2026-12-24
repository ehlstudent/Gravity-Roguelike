using System.Collections;
using System.Collections.Generic;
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
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GravityRoguelike.Tests
{
    public class MerchantRunTest
    {
        private static IEnumerator TakePortal(ProceduralGameplayDemo demo, RunEconomy run, bool visitBoss = false)
        {
            int depth = demo.CurrentRoomIndex;
            foreach (var enemy in Object.FindObjectsByType<Enemy>())
            {
                if (!demo.IsCurrentBossRoom && demo.RemainingRoomKills > 0)
                    Assert.AreEqual(0, demo.ChoiceCount, "Combat exits opened before the quota.");
                enemy.GetComponent<Health>().TakeDamage(10000);
            }
            Assert.That(demo.ChoiceCount, Is.InRange(2, 3));
            int choice = 0;
            for (int i = 0; i < demo.ChoiceCount; i++)
            {
                var type = demo.Choice(i).Destination;
                if (run.InMerchant && !visitBoss && type == EncounterType.Merchant) continue;
                if (type == EncounterType.Merchant || (visitBoss && type == EncounterType.Boss))
                {
                    choice = i;
                    break;
                }
                if (type == EncounterType.Hard || (run.InMerchant && type == EncounterType.Normal)) choice = i;
            }
            var destination = demo.Choice(choice).Destination;
            var keyboard = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            run.PlayerBody.position = demo.Choice(choice).transform.position;
            run.PlayerBody.linearVelocity = Vector2.zero;
            for (int i = 0; i < 60 && !demo.CanChoose(choice); i++) yield return null;
            Assert.IsTrue(demo.CanChoose(choice));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return null;
            Assert.AreEqual(depth, demo.CurrentRoomIndex, "W must not trigger a portal.");
            var portalKey = keyboard.FindKeyOnCurrentKeyboardLayout("y") ?? keyboard.yKey;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(portalKey.keyCode));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            for (int i = 0; i < 60 && run.Room == depth; i++) yield return null;
            Assert.AreEqual(depth + 1, run.Room);
            Assert.AreEqual(destination == EncounterType.Boss, demo.IsCurrentBossRoom);
            Assert.AreEqual(destination == EncounterType.Merchant, demo.IsMerchantRoom);
            Assert.AreEqual(destination == EncounterType.Hard, demo.IsHardRoom);
        }

        private static IEnumerator UsePortal(ProceduralGameplayDemo demo, Portal portal, int expectedDepth)
        {
            var run = RunEconomy.Current;
            float deadline = Time.realtimeSinceStartup + 10;
            // Killing blows briefly freeze gameplay. Wait before attempting interaction.
            while (Time.timeScale <= 0f && Time.realtimeSinceStartup < deadline) yield return null;
            run.PlayerBody.position = portal.transform.position;
            run.PlayerBody.linearVelocity = Vector2.zero;
            Physics2D.SyncTransforms();
            while (!portal.CanEnter(run.Player) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(portal.CanEnter(run.Player),
                $"Room {demo.CurrentRoomIndex}, {portal.name} at {portal.transform.position}, player at {run.PlayerBody.position}");
            Assert.IsTrue(demo.TryUsePortal(), $"Room {demo.CurrentRoomIndex}, scale {Time.timeScale}, blocked {FrontEndMenu.BlocksGameplay}");
            Assert.AreEqual(expectedDepth, demo.CurrentRoomIndex);
        }

        [UnityTest]
        public IEnumerator ReturnThroughArrivalPortalPreservesFight()
        {
            if (!Application.isPlaying) EditorSceneManager.OpenScene("Assets/Scenes/ProceduralGameplayDemo.unity");
            yield return new EnterPlayMode();
            var demo = Object.FindAnyObjectByType<ProceduralGameplayDemo>();
            bool background = Application.runInBackground;
            Application.runInBackground = true;
            try
            {
                yield return CheckReturn(demo);
            }
            finally { Application.runInBackground = background; }
            yield return new ExitPlayMode();
        }

        private static IEnumerator CheckReturn(ProceduralGameplayDemo demo)
        {
            float deadline = Time.realtimeSinceStartup + 45;
            while (RunEconomy.Current?.Player == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.NotNull(RunEconomy.Current?.Player);
            var first = demo.CurrentRoom;
            foreach (var enemy in Object.FindObjectsByType<Enemy>())
                enemy.GetComponent<Health>().TakeDamage(10000);
            int choice = Enumerable.Range(0, demo.ChoiceCount).First(i =>
                demo.Choice(i).Destination == EncounterType.Normal || demo.Choice(i).Destination == EncounterType.Hard);
            yield return UsePortal(demo, demo.Choice(choice), 1);
            var second = demo.CurrentRoom;
            var enemies = Object.FindObjectsByType<Enemy>();
            enemies[0].GetComponent<Health>().TakeDamage(10000);
            var survivor = enemies[1].GetComponent<Health>();
            if (survivor.CurrentHealth > 1) survivor.TakeDamage(1);
            int hp = survivor.CurrentHealth, remaining = demo.RemainingRoomKills;
            Assert.IsTrue(demo.CurrentExitLocked);
            yield return UsePortal(demo, demo.ReturnPortal, 0);
            Assert.AreSame(first, demo.CurrentRoom);
            Assert.IsFalse(demo.CurrentExitLocked);
            Assert.IsFalse(demo.ReturnPortal.isActiveAndEnabled);
            yield return UsePortal(demo, demo.Choice(choice), 1);
            Assert.AreSame(second, demo.CurrentRoom);
            Assert.AreEqual(remaining, demo.RemainingRoomKills);
            Assert.IsTrue(survivor.isActiveAndEnabled);
            Assert.AreEqual(hp, survivor.CurrentHealth);
        }

        [UnityTest]
        public IEnumerator CompleteBranchingRun()
        {
            if (!Application.isPlaying) EditorSceneManager.OpenScene("Assets/Scenes/ProceduralGameplayDemo.unity");
            yield return new EnterPlayMode();
            var demo = Object.FindAnyObjectByType<ProceduralGameplayDemo>();
            for (int i = 0; i < 150 && RunEconomy.Current?.Player == null; i++) yield return null;
            var run = RunEconomy.Current;
            Assert.NotNull(run?.Player);
            var rooms = new HashSet<int>();
            for (int i = 0; i < PortalRun.RoomCount; i++)
            {
                Assert.AreEqual(i, demo.CurrentRoomIndex);
                Assert.IsTrue(rooms.Add(demo.CurrentRoom.Id));
                Assert.AreEqual(!demo.IsMerchantRoom, demo.CurrentExitLocked);
                if (i < PortalRun.RoomCount - 1) yield return TakePortal(demo, run, true);
            }
            Assert.AreEqual(3, demo.BossPortalsOffered);
            Assert.AreEqual(3, demo.MerchantPortalsOffered);
            Assert.AreEqual(0, demo.ChoiceCount);
            foreach (var enemy in Object.FindObjectsByType<Enemy>())
                enemy.GetComponent<Health>().TakeDamage(10000);
            Assert.IsFalse(demo.CurrentExitLocked);
            run.PlayerBody.position = demo.CurrentExitPosition;
            for (int i = 0; i < 60 && !demo.LevelComplete; i++) yield return null;
            Assert.IsTrue(demo.LevelComplete);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ShopReceivesPointerClicksAfterSelectingEachClass()
        {
            if (!Application.isPlaying) EditorSceneManager.OpenScene("Assets/Scenes/CharacterSelectDemo.unity");
            yield return new EnterPlayMode();
            bool background = Application.runInBackground;
            Application.runInBackground = true;
            yield return null;
            var flow = Object.FindAnyObjectByType<RunFlowController>();
            var demo = Object.FindAnyObjectByType<ProceduralGameplayDemo>();
            var selection = Object.FindAnyObjectByType<CharacterSelectUI>(FindObjectsInactive.Include);
            try
            {
                var menu = Object.FindAnyObjectByType<FrontEndMenu>();
                if (menu != null && menu.IsOpen) menu.Play();
                for (int index = 0; index < 3; index++)
                {
                    if (index > 0) flow.ReturnToSelection();
                    float deadline = Time.realtimeSinceStartup + 30;
                    while (!selection.IsSelecting && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.IsTrue(selection.IsSelecting, $"Picker did not open for class {index}. Flow: {flow.CurrentState}, generated map: {demo.HasGeneratedMap}.");
                    selection.Confirm(index);
                    while (flow.Player == null && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.NotNull(flow.Player);
                    Assert.IsFalse(selection.gameObject.activeInHierarchy);
                    var events = EventSystem.current;
                    Assert.NotNull(events, "Hiding the class picker disabled UI input.");
                    Assert.IsInstanceOf<UnityEngine.InputSystem.UI.InputSystemUIInputModule>(events.currentInputModule);

                    var run = RunEconomy.Current;
                    while (!run.InMerchant) yield return TakePortal(demo, run);
                    run.PlayerBody.position = demo.CurrentStall.transform.position + Vector3.up;
                    run.AddGold(100);
                    var shop = Object.FindAnyObjectByType<MerchantShopUI>();
                    shop.Open();
                    Assert.IsTrue(shop.IsOpen);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var item = run.Stock().First(i => run.Useful(i) && !run.Sold(i));
                    var button = shop.GetComponentsInChildren<Button>().Single(b => b.name == item.title);
                    var rect = (RectTransform)button.transform;
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                    int expectedGold = run.Gold - run.Price(item);
                    int expectedStacks = run.Owned(item) + 1;
                    // Resolve the visible target even when the editor has no hardware mouse focus.
                    var pointer = new PointerEventData(events) { position = point, button = PointerEventData.InputButton.Left };
                    var hits = new List<RaycastResult>();
                    events.RaycastAll(pointer, hits);
                    Assert.IsNotEmpty(hits, $"No UI under {item.title} at {point}.");
                    var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
                    Assert.AreEqual(button.gameObject, target, $"Top UI hit was {hits[0].gameObject.name}.");
                    ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
                    Assert.AreEqual(expectedGold, run.Gold, run.Choice.DisplayName);
                    Assert.AreEqual(expectedStacks, run.Owned(item));
                    Assert.IsFalse(button.interactable);
                    shop.CloseNow();
                }
            }
            finally
            {
                Application.runInBackground = background;
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void BuyAndReset()
        {
            var pool=AssetDatabase.LoadAssetAtPath<ShopPoolDefinition>("Assets/Data/Economy/Lantern Exchange.asset");
            var actor=Object.Instantiate(pool.warrior.PlayerPrefab);
            try
            {
                var hp=actor.GetComponent<Health>();
                // Edit Mode does not run the prefab's normal Awake/OnEnable lifecycle.
                var flags=System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                typeof(Health).GetMethod("Awake",flags).Invoke(hp,null);
                typeof(Health).GetMethod("OnEnable",flags).Invoke(hp,null);
                RunEconomy.Begin(pool,123);
                var run=RunEconomy.Current;
                run.Bind(actor.GetComponent<PlayerController2D>(),pool.warrior);
                run.Enter(2,true);
                run.AddGold(60);
                hp.TakeDamage(1);
                var stock=run.Stock();
                var stat=stock.First(i=>i.category==ShopCategory.StatBoost && run.Useful(i));
                var potion=stock.First(i=>i.HasEffect(ShopEffect.Heal));
                int expected=60-run.Price(stat)-run.Price(potion);
                Assert.IsTrue(run.Buy(stat));
                Assert.AreEqual(stat.effect.amount,run.Value(stat.effect.stat),.001f);
                Assert.IsTrue(run.Buy(potion)); Assert.AreEqual(hp.MaxHealth,hp.CurrentHealth);
                Assert.IsFalse(run.Buy(stat)); Assert.AreEqual(expected,run.Gold);
                run.Enter(3,false);
                Assert.AreEqual(1,run.Owned(stat));
                RunEconomy.Begin(pool,321);
                Assert.AreEqual(0,RunEconomy.Current.Gold);
                Assert.AreEqual(0,RunEconomy.Current.Owned(stat));
                Assert.AreEqual(0,RunEconomy.Current.Value(stat.effect.stat));
            }
            finally { RunEconomy.End(); Object.DestroyImmediate(actor); }
        }

        [UnityTest]
        public IEnumerator TradeDuringRun()
        {
            if (!Application.isPlaying) EditorSceneManager.OpenScene("Assets/Scenes/ProceduralGameplayDemo.unity");
            yield return new EnterPlayMode();
            var demo=Object.FindAnyObjectByType<ProceduralGameplayDemo>();
            for (int i=0;i<150 && RunEconomy.Current?.Player==null;i++) yield return null;
            var run=RunEconomy.Current;
            Assert.NotNull(run?.Player,"The procedural demo must generate its playable route.");
            var player=run.Player;
            var rb=player.GetComponent<Rigidbody2D>();
            var enemy=Object.FindObjectsByType<Enemy>()
                .Where(e=>!(e is VoidBatBoss)).OrderBy(e=>(e.transform.position-player.transform.position).sqrMagnitude).First();
            enemy.GetComponent<Health>().TakeDamage(1000);
            var coins=Object.FindObjectsByType<GoldPickup>();
            Assert.IsNotEmpty(coins,"An actual killing hit must spawn at least one coin.");
            foreach (var coin in coins) coin.GetComponent<Rigidbody2D>().position=rb.position;
            for (int i=0;i<90 && run.Gold==0;i++) yield return null;
            Assert.Greater(run.Gold,0,"The player's collider must collect the drops.");
            var shop=Object.FindAnyObjectByType<MerchantShopUI>();
            var counter=shop.GetComponentsInChildren<TMPro.TextMeshProUGUI>().First(t=>t.transform.parent.name=="Gold");
            for (int i=0;i<90 && counter.text!=run.Gold.ToString();i++) yield return null;
            Assert.AreEqual(run.Gold.ToString(),counter.text);
            int before=run.Gold;
            var keyboard=Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(run.Pool.debugGoldKey));
            for (int i=0;i<30 && run.Gold==before;i++) yield return null;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            Assert.AreEqual(before+run.Pool.debugGold,run.Gold);

            // Stage a single trade without fighting the entire run. Traverse the actual portals.
            while (!run.InMerchant) yield return TakePortal(demo, run);
            run.PlayerHealth.Heal(Health.MaxHealthCap);
            var atStall=demo.CurrentStall.transform.position+Vector3.up;
            player.transform.position=atStall;
            rb.position=atStall;
            rb.linearVelocity=Vector2.zero; Physics2D.SyncTransforms();
            for (int i=0;i<180 && run.PlayerHealth.CurrentHealth==run.PlayerHealth.MaxHealth;i++)
            {
                run.PlayerHealth.TakeDamage(1);
                yield return null;
            }
            var prompt=shop.GetComponentsInChildren<TMPro.TextMeshProUGUI>().First(t=>t.text.EndsWith(" Trade"));
            for (int i=0;i<180 && !prompt.enabled;i++) yield return null;
            Assert.IsTrue(prompt.enabled,"Trade prompt must be visible after hit feedback and physics settle.");
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(run.Pool.interactKey));
            for (int i=0;i<30 && !shop.IsOpen;i++) yield return null;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            Assert.IsTrue(shop.IsOpen); Assert.AreEqual(0,Time.timeScale);
            var offers=run.Stock();
            var boost=offers.First(i=>i.category==ShopCategory.StatBoost && run.Useful(i));
            var potion=offers.First(i=>i.HasEffect(ShopEffect.Heal));
            int expected=run.Gold-run.Price(boost)-run.Price(potion);
            foreach(var item in new[]{boost,potion})
            {
                if (item==potion && run.PlayerHealth.CurrentHealth==run.PlayerHealth.MaxHealth)
                {
                    // Vitality heals its added slot and keeps any pre-existing missing heart.
                    Assert.Fail("Potion setup needs a missing heart.");
                }
                var buy=shop.GetComponentsInChildren<Button>().First(b=>b.name==item.title);
                buy.onClick.Invoke(); buy.onClick.Invoke();
                Assert.AreEqual(1,run.Owned(item)); Assert.IsTrue(run.Sold(item));
            }
            Assert.AreEqual(expected,run.Gold);
            Assert.AreEqual(boost.effect.amount,run.Value(boost.effect.stat),.001f);
            Assert.AreEqual(run.PlayerHealth.MaxHealth,run.PlayerHealth.CurrentHealth);
            shop.CloseNow();
            yield return TakePortal(demo, run);
            Assert.IsFalse(run.InMerchant);
            yield return demo.GenerateMap();
            Assert.NotNull(RunEconomy.Current?.Player);
            Assert.AreEqual(0,RunEconomy.Current.Gold);
            Assert.AreEqual(0,RunEconomy.Current.Owned(boost));
            Assert.AreEqual(0,RunEconomy.Current.Value(boost.effect.stat));
            yield return new ExitPlayMode();
        }
    }
}
