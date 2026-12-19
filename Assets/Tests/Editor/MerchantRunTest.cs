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
                    while (!run.InMerchant)
                    {
                        var exit = Object.FindObjectsByType<Portal>().First(p => !p.Used &&
                            Vector2.Distance(p.transform.position, demo.CurrentExitPosition) < .1f);
                        int room = run.Room;
                        exit.SetLocked(false);
                        run.PlayerBody.position = exit.transform.position;
                        run.PlayerBody.linearVelocity = Vector2.zero;
                        while (run.Room == room && Time.realtimeSinceStartup < deadline) yield return null;
                        Assert.Greater(run.Room, room);
                    }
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
            while (!run.InMerchant)
            {
                var exit=Object.FindObjectsByType<Portal>()
                    .First(p=>!p.Used && Vector2.Distance(p.transform.position,demo.CurrentExitPosition)<.1f);
                exit.SetLocked(false); int room=run.Room;
                rb.position=exit.transform.position; rb.linearVelocity=Vector2.zero;
                for(int i=0;i<100 && run.Room==room;i++) yield return null;
                Assert.Greater(run.Room,room,"Portal did not deliver the player to the next room.");
            }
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
            var shopExit=Object.FindObjectsByType<Portal>()
                .First(p=>!p.Used && Vector2.Distance(p.transform.position,demo.CurrentExitPosition)<.1f);
            Assert.IsFalse(shopExit.Locked);
            rb.position=shopExit.transform.position;
            for (int i=0;i<100 && run.InMerchant;i++) yield return null;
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
