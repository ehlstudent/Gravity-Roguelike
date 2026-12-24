using System.Collections;
using GravityRoguelike.Run;
using GravityRoguelike.UI;
using GravityRoguelike.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace GravityRoguelike.Tests
{
    public class FracturedRoomIntegrationTests
    {
        [UnityTest]
        public IEnumerator DelayedSwitchKeepsItsSection()
        {
            if (!Application.isPlaying)
                EditorSceneManager.OpenScene("Assets/Scenes/CharacterSelectDemo.unity");
            yield return new EnterPlayMode();
            bool background = Application.runInBackground;
            Application.runInBackground = true;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return null;
                var menu = Object.FindAnyObjectByType<FrontEndMenu>();
                if (menu != null && menu.IsOpen) menu.Play();
                var flow = Object.FindAnyObjectByType<RunFlowController>();
                float deadline = Time.realtimeSinceStartup + 45f;
                while (flow.CurrentState != RunFlowController.RunState.SelectingClass && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.AreEqual(RunFlowController.RunState.SelectingClass,flow.CurrentState);
                SelectedClass.Confirm(AssetDatabase.LoadAssetAtPath<ClassDefinition>("Assets/Data/Classes/Warrior.asset"));
                yield return new WaitForFixedUpdate();
                var player = flow.Player;
                var rb = player.GetComponent<Rigidbody2D>();
                rb.constraints = RigidbodyConstraints2D.FreezeAll;
                var gravity = player.GetComponent<GravityBody>();
                gravity.Sample();
                var field = gravity.Field;
                int source = gravity.Section, destination = (source+1)%4;
                var rotator = GravityRotator.Instance;
                var bat = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Bat.prefab"),
                    player.transform.position + Vector3.up*5f, Quaternion.identity).GetComponent<Animator>();
                void Press(Key key)
                {
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(key));
                    InputSystem.Update();
                    rotator.SendMessage("Update");
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                    InputSystem.Update();
                }
                Assert.AreEqual(0,bat.GetInteger("State"));
                Press(Key.Q);
                Assert.AreEqual(1,bat.GetInteger("State"),"Bat must wake on acceptance.");
                Assert.AreEqual(source,rotator.PendingSection);
                Assert.AreEqual(GravityDirection.Down,field.GetSection(source).Direction);
                Press(Key.E);
                Assert.AreEqual(Vector2Int.left,rotator.PendingDirection);
                rb.position = field.GetSection(destination).Bounds.center;
                gravity.Sample();
                Assert.AreEqual(destination,gravity.Section);
                yield return new WaitForSeconds(rotator.SwitchDelay + .1f);
                Assert.AreEqual(GravityDirection.Left,field.GetSection(source).Direction);
                Assert.AreEqual(GravityDirection.Down,field.GetSection(destination).Direction);
                yield return new WaitUntil(() => rotator.CooldownRemaining <= 0f, System.TimeSpan.FromSeconds(8),
                    () => Assert.Fail("Rotation cooldown did not expire after Q."));
                Press(rotator.Binding(GravityTurn.Flip));
                Assert.AreEqual(Vector2Int.up,rotator.PendingDirection);
                Assert.AreEqual(GravityDirection.Down,field.GetSection(destination).Direction);
                yield return new WaitForSeconds(rotator.SwitchDelay + .1f);
                Assert.AreEqual(GravityDirection.Up,field.GetSection(destination).Direction);
                yield return new WaitUntil(() => rotator.CooldownRemaining <= 0f, System.TimeSpan.FromSeconds(8),
                    () => Assert.Fail("Rotation cooldown did not expire after the flip."));
                var settings = new SerializedObject(rotator);
                settings.FindProperty("gravitySwitchDelay").floatValue = 0f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                Press(Key.E);
                Assert.IsFalse(rotator.HasPending);
                Assert.AreEqual(GravityDirection.Left,field.GetSection(destination).Direction);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                Application.runInBackground = background;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator GeneratedRoomCrossing()
        {
            if (!Application.isPlaying)
                EditorSceneManager.OpenScene("Assets/Scenes/CharacterSelectDemo.unity");
            yield return new EnterPlayMode();
            var generator = Object.FindAnyObjectByType<ProceduralGameplayDemo>();
            var flow = Object.FindAnyObjectByType<RunFlowController>();
            yield return null; // Start creates the demo's front-end menu.
            var menu = Object.FindAnyObjectByType<FrontEndMenu>();
            if (menu != null) menu.Play();
            for (int i = 0; i < 100 && flow.CurrentState != RunFlowController.RunState.SelectingClass; i++)
                yield return null;
            Assert.IsTrue(generator.HasGeneratedMap, "No five-room route was certified.");
            Assert.AreEqual(RunFlowController.RunState.SelectingClass, flow.CurrentState);
            SelectedClass.Confirm(AssetDatabase.LoadAssetAtPath<ClassDefinition>("Assets/Data/Classes/Warrior.asset"));
            yield return new WaitForFixedUpdate();
            var player = flow.Player;
            Assert.NotNull(player);
            var rb = player.GetComponent<Rigidbody2D>();
            var gravity = player.GetComponent<GravityBody>();
            gravity.Sample();
            var field = gravity.Field;
            Assert.NotNull(field);
            Assert.AreEqual(0,field.Configuration, "First room starts entirely South.");
            Assert.Greater(field.Strength(field.Bounds.max - Vector2.one * .01f), field.Strength(field.Entry));
            // Stage the approach at an unobstructed seam of the generated cave so the random spawn
            // and the optional presence of a wall between it and the seam cannot determine this test.
            Vector2 start = default;
            bool found = false;
            for (float y = field.Bounds.yMin+2; y < field.Bounds.yMax-2; y += .5f)
            {
                var west = field.GetSection(field.SectionAt(new Vector2(field.Bounds.xMin,y))).Bounds;
                var p = new Vector2(west.xMax,y);
                if (field.SectionAt(p-Vector2.right) == field.SectionAt(p+Vector2.right)) continue;
                if (Physics2D.OverlapBox(p,new Vector2(5,3),0,1 << LayerMask.NameToLayer("Ground")) != null) continue;
                start = p + Vector2.right*.9f; found=true; break;
            }
            Assert.IsTrue(found, "The generated start room has no open east-to-west seam for this check.");
            rb.position=start; rb.linearVelocity=Vector2.zero; gravity.Sample();
            int origin=gravity.Section;
            var keyboard=Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Q));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            Assert.AreEqual(GravityDirection.Down,field.GetSection(origin).Direction,"The section keeps its gravity during the charge.");
            yield return new WaitForSeconds(GravityRotator.Instance.SwitchDelay + Time.fixedDeltaTime);
            Assert.AreEqual(GravityDirection.Left,field.GetSection(origin).Direction,"Q turns only the occupied section west.");
            for (int i=0;i<80 && gravity.Section==origin;i++) yield return new WaitForFixedUpdate();
            Assert.AreNotEqual(origin,gravity.Section);
            Assert.AreEqual(Vector2.down,gravity.Down);
            for (int i=0;i<150 && !player.IsGrounded;i++) yield return new WaitForFixedUpdate();
            Assert.IsTrue(player.IsGrounded,"Player lands in the new gravity direction.");
            rb.position=start; gravity.Sample();
            Assert.AreEqual(Vector2.left,gravity.Down,"Returning preserves the edit.");
            // Move the player clear of the shot's trigger before checking its acceleration.
            rb.position = generator.StartSpawnPosition;
            Physics2D.SyncTransforms();
            var enemy=Object.FindAnyObjectByType<ShadowSlimeEnemy>();
            Assert.NotNull(enemy);
            var enemyBody=enemy.GetComponent<GravityBody>();
            enemy.GetComponent<Rigidbody2D>().position=start+Vector2.right*.6f;
            enemyBody.Sample();
            Assert.AreEqual(Vector2.left,enemyBody.Down);
            var prefab=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/BatProjectile.prefab");
            var shot=Object.Instantiate(prefab,start+Vector2.up*.2f,Quaternion.identity);
            shot.GetComponent<BatProjectile>().Launch(enemy.transform,Vector2.up);
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            Assert.Less(shot.GetComponent<Rigidbody2D>().linearVelocity.x,0f,"Low-influence shot bends west.");
            yield return new ExitPlayMode();
        }
    }
}
