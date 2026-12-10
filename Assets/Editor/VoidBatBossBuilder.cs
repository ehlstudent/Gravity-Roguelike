using System.Linq;
using GravityRoguelike.Combat;
using GravityRoguelike.UI;
using GravityRoguelike.World;
using UnityEditor;
using UnityEngine;

public static class VoidBatBossBuilder
{
    public static void Build()
    {
        const string path = "Assets/Prefabs/Enemies/VoidBatBoss.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
        var root = new GameObject("Void Bat Boss", typeof(Rigidbody2D), typeof(BoxCollider2D));
        var art = new GameObject("Visual", typeof(SpriteRenderer));
        art.transform.SetParent(root.transform, false);
        var visual = art.GetComponent<SpriteRenderer>();
        var body = root.GetComponent<BoxCollider2D>();
        body.size = new Vector2(1.3f, 1f);
        body.isTrigger = true;
        root.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        var boss = root.AddComponent<VoidBatBoss>();
        root.AddComponent<BossHealthBar>();
        var frames = AssetDatabase.LoadAllAssetsAtPath("Assets/Sprites/enemies/Flying enemies/Bat/Bat_Fly.png").OfType<Sprite>().OrderBy(s => s.name).ToArray();
        visual.sprite = frames[0];
        visual.sortingOrder = 20;
        // The scaled collision shape is also used by generation and movement clearance checks.
        root.transform.localScale = Vector3.one * 1.5f;
        var settings = new SerializedObject(boss);
        settings.FindProperty("visual").objectReferenceValue = visual;
        var images = settings.FindProperty("flightFrames"); images.arraySize = frames.Length;
        for (int i = 0; i < frames.Length; i++) images.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
        settings.FindProperty("projectilePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/BatProjectile.prefab").GetComponent<BatProjectile>();
        settings.FindProperty("stunDuration").floatValue = 0;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var health = new SerializedObject(root.GetComponent<Health>());
        health.FindProperty("maxHealth").intValue = 30;
        health.FindProperty("invincibilityDuration").floatValue = .12f;
        health.ApplyModifiedPropertiesWithoutUndo();
        var line = root.AddComponent<LineRenderer>();
        line.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.startWidth = line.endWidth = .08f;
        line.startColor = line.endColor = new Color(1, .3f, .4f, .7f);
        line.sortingOrder = 21;
        line.enabled = false;
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
    }
}
