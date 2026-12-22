using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;

namespace GravityRoguelike.Tests
{
    public class BatReturnTests
    {
        [UnityTest]
        public IEnumerator ResumeWithAndWithoutCeiling()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var original = Physics2D.gravity;
            try
            {
                Physics2D.gravity = Vector2.down * 10;
                var room = new GameObject("Room", typeof(Grid)).AddComponent<RoomGrid>();
                room.solid = new GameObject("Walls").AddComponent<Tilemap>();
                room.solid.transform.SetParent(room.transform);
                var tile = ScriptableObject.CreateInstance<Tile>();
                room.solid.SetTile(Vector3Int.up, tile);
                var target = new GameObject("Target");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Bat.prefab");
                var bat = Object.Instantiate(prefab, room.CellToWorld(Vector2Int.zero), Quaternion.identity);
                bat.GetComponent<BatEnemy>().Init(room, target.transform);
                var animator = bat.GetComponent<Animator>();
                var chase = bat.GetComponent<EnemyChase>();
                Assert.IsTrue(animator.keepAnimatorStateOnDisable);
                animator.Update(0f);
                bat.SetActive(false);
                bat.SetActive(true);
                animator.Update(0f);
                Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Sleep"));
                Assert.IsFalse(chase.enabled);

                bat.SetActive(false);
                Physics2D.gravity = Vector2.left * 10;
                bat.SetActive(true);
                animator.Update(0f);
                Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Flying"));
                Assert.IsTrue(chase.enabled);

                bat.SetActive(false);
                Physics2D.gravity = Vector2.down * 10;
                bat.SetActive(true);
                animator.Update(0f);
                Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Flying"));
                Assert.IsTrue(chase.enabled);
            }
            finally { Physics2D.gravity = original; }
            yield return new ExitPlayMode();
        }
    }
}
