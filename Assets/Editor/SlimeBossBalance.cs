using GravityRoguelike.Combat;
using UnityEditor;
using UnityEngine;

internal static class SlimeBossBalance
{
    [MenuItem("Tools/Bosses/Estimate Slime Boss TTK")]
    internal static void Estimate()
    {
        var boss = Load<SlimeBossController>("Enemies/SlimeBoss");
        var sword = Data(Load<Sword>("Warrior"));
        var bow = Data(Load<ArcherBow>("Archer"));
        var mage = Data(Load<MageSpellController>("Mage"));
        float hp = Data(Load<Health>("Enemies/ShadowSlime")).FindProperty("maxHealth").intValue *
            boss.Definition.healthMultiplier / (1 - boss.Definition.resistance);
        int swordDamage = sword.FindProperty("damage").intValue;
        float cooldown = Seconds(sword,"attackCooldown");
        string Report(string name, int damage, float interval) =>
            $"{name}: {Mathf.CeilToInt(hp/damage)} hits, {Mathf.CeilToInt(hp/damage)*interval:F1} s";
        Debug.Log($"Slime boss, {hp:F1} effective HP. Sustained base attacks at full uptime, including one cycle per hit; excludes bonuses and exhaustion.\n" +
            Report("Warrior slash",swordDamage,Mathf.Max(cooldown,Seconds(sword,"attackDuration"))) + "\n" +
            Report("Warrior stab",swordDamage,Mathf.Max(cooldown,Seconds(sword,"stabDuration"))) + "\n" +
            Report("Archer arrow",ProjectileDamage(bow,"arrowPrefab"),Mathf.Max(Seconds(bow,"shootDuration"),Seconds(bow,"attackDelay"))) + "\n" +
            Report("Mage Spell A",ProjectileDamage(mage,"spellAOrb"),Seconds(mage,"fireInterval")));
    }

    [MenuItem("Tools/Bosses/Check Slime Boss Dodge Windows")]
    internal static void Fairness()
    {
        var boss = Load<SlimeBossController>("Enemies/SlimeBoss");
        var d = boss.Definition;
        var player = Load<PlayerController2D>("Warrior");
        float run = player.MoveSpeed;
        var box = boss.GetComponent<BoxCollider2D>();
        float scale = boss.transform.localScale.x*d.scale;
        Vector2 footprint = box.size*scale;
        var playerBox = player.GetComponent<BoxCollider2D>();
        Vector2 playerSize = Vector2.Scale(playerBox.size,playerBox.transform.lossyScale);
        float halfPlayer = Mathf.Max(playerSize.x,playerSize.y)*.5f;
        float widestLane = Mathf.Min(Mathf.Min(footprint.x,footprint.y),Mathf.Max(footprint.x,footprint.y)*15/22)*d.hitboxShrink;
        string Row(string attack,float warning,float distance) =>
            $"{attack}: {warning:F2}s warning, {run*warning:F2} units of travel, {distance:F2} units to clear.";
        Debug.Log($"Slime boss, base run speed {run:F2}. Straight movement on open ground; lateral clearance includes the player collider.\\n" +
            Row("Spike (side-step one spoke)",d.Windup(false),d.spikeWidth*scale*.5f+halfPlayer) +
            $" Radial reach {d.spikeReach*scale:F2}. Enraged windup {d.Windup(true):F2}s.\\n" +
            Row("Widest flight lane",Mathf.Max(d.laneFloor,d.laneTelegraphTime),widestLane*.5f+halfPlayer) +
            $" Enraged warning {Mathf.Max(d.laneFloor,d.laneTelegraphTime*d.enragedCooldownMultiplier):F2}s.\\n" +
            Row("Inhale (trigger radius, pull has no hitbox)",Mathf.Max(d.inhaleFloor,d.inhaleTime),d.suctionRange*footprint.x));
    }

    private static T Load<T>(string name) where T : Component =>
        AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/"+name+".prefab").GetComponentInChildren<T>(true);
    private static SerializedObject Data(Object obj) => new SerializedObject(obj);
    private static float Seconds(SerializedObject obj,string field) => obj.FindProperty(field).floatValue;
    private static int ProjectileDamage(SerializedObject weapon,string field) =>
        Data(weapon.FindProperty(field).objectReferenceValue).FindProperty("damage").intValue;
}

