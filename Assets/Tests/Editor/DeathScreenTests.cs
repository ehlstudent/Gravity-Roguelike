using System.Reflection;
using GravityRoguelike.Run;
using GravityRoguelike.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace GravityRoguelike.Tests
{
    public class DeathScreenTests
    {
        private GameObject flowObject, menuObject;
        private FrontEndMenu menu;
        private float originalScale;
        private EventSystem existingEvents;
        private Transform eventsParent;

        [SetUp]
        public void SetUp()
        {
            originalScale = Time.timeScale;
            existingEvents = EventSystem.current;
            if (existingEvents != null) eventsParent = existingEvents.transform.parent;
            flowObject = new GameObject("Death screen flow");
            flowObject.SetActive(false);
            var flow = flowObject.AddComponent<RunFlowController>();
            menuObject = new GameObject("Death screen UI");
            menu = menuObject.AddComponent<FrontEndMenu>();
            menu.Initialize(flow);
            // Remove initial controls immediately in EditMode; gameplay uses deferred Destroy.
            var page = (RectTransform)typeof(FrontEndMenu).GetField("page", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(menu);
            for (int i = page.childCount - 1; i >= 0; i--)
                if (page.GetChild(i).name != "Background") Object.DestroyImmediate(page.GetChild(i).gameObject);
        }

        [TearDown]
        public void TearDown()
        {
            if (existingEvents != null) existingEvents.transform.SetParent(eventsParent);
            for (int i = menuObject.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(menuObject.transform.GetChild(i).gameObject);
            Object.DestroyImmediate(menuObject);
            Object.DestroyImmediate(flowObject);
            Time.timeScale = originalScale;
        }

        private void Advance(float seconds) => typeof(FrontEndMenu)
            .GetMethod("UpdateDeath", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(menu, new object[] { seconds });

        private float Alpha => ((Image)typeof(FrontEndMenu)
            .GetField("shade", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(menu)).color.a;

        [Test]
        public void FadeRunsWhilePausedAndButtonsWaitTwoSecondsAfterBlack()
        {
            menu.ShowDeath();
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(FrontEndMenu.BlocksGameplay, Is.True);
            Assert.That(Alpha, Is.EqualTo(.35f).Within(.001f));
            Assert.That(menuObject.GetComponentsInChildren<Button>(), Is.Empty);
            Advance(1f);
            Assert.That(Alpha, Is.InRange(.36f, .99f));
            Advance(1f);
            Assert.That(Alpha, Is.EqualTo(1f));
            Advance(1.9f);
            Assert.That(menuObject.GetComponentsInChildren<Button>(), Is.Empty);
            Advance(.11f);
            var buttons = menuObject.GetComponentsInChildren<Button>();
            Assert.That(buttons.Length, Is.EqualTo(3));
            Assert.That(buttons[0].GetComponentInChildren<Text>().text, Is.EqualTo("Respawn"));
            Assert.That(buttons[1].GetComponentInChildren<Text>().text, Is.EqualTo("Respawn & Change Character"));
            Assert.That(buttons[2].GetComponentInChildren<Text>().text, Is.EqualTo("Back to Menu"));
            Advance(10f);
            Assert.That(menuObject.GetComponentsInChildren<Button>().Length, Is.EqualTo(3));
        }

        [Test]
        public void DeathDuringHitStopRestoresNormalTimeWhenReleased()
        {
            Time.timeScale = 0f;
            menu.ShowDeath();
            typeof(FrontEndMenu).GetMethod("ReleasePause", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(menu, null);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }
    }
}
