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
        public IEnumerator GeneratedRoomCrossing()
        {
            if (!Application.isPlaying)
                EditorSceneManager.OpenScene("Assets/Scenes/ProceduralGameplayDemo.unity");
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
                if (Mathf.Abs(y-field.Bounds.center.y)<2) continue;
                var p = new Vector2(field.Bounds.center.x,y);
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
