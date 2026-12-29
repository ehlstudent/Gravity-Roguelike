using System.Collections.Generic;
using System.Text;
using GravityRoguelike.Economy;
using GravityRoguelike.World;
using UnityEditor;
using UnityEngine;

public static class MerchantBalance
{
    [MenuItem("Tools/Economy/Estimate current demo balance")]
    public static void Estimate()
    {
        var demo = Object.FindAnyObjectByType<ProceduralGameplayDemo>();
        var spawner = Object.FindAnyObjectByType<EnemySpawner>();
        if (demo == null || spawner == null) { Debug.LogWarning("Open a procedural demo scene first."); return; }
        var config = new SerializedObject(demo);
        var pool = config.FindProperty("merchantPool").objectReferenceValue as ShopPoolDefinition;
        if (pool == null) { Debug.LogWarning("Assign a merchant pool on the generator."); return; }
        var roster = new SerializedObject(spawner).FindProperty("enemies");
        float roomGold = 0;
        int foes = 0;
        for (int i=0; i<roster.arraySize; i++)
        {
            var entry=roster.GetArrayElementAtIndex(i);
            var prefab=entry.FindPropertyRelative("prefab").objectReferenceValue as Enemy;
            if (prefab == null || !prefab.TryGetComponent<GoldDropper>(out var drop)) continue;
            int count=entry.FindPropertyRelative("count").intValue;
            foes+=count; roomGold+=count*drop.table.Mean;
        }
        var boss=config.FindProperty("bossPrefab").objectReferenceValue as Enemy;
        float bossGold=boss!=null ? boss.GetComponent<GoldDropper>().table.Mean : 0;
        const int length=PortalRun.RoomCount; // legacy linear run estimate
        var funds = new SortedSet<float>();
        float total=0, merchants=0;
        for (int seed=0;seed<256;seed++)
        {
            var run = new PortalRun(seed, config.FindProperty("normalWeight").intValue,
                config.FindProperty("hardWeight").intValue, true, boss != null);
            var choice = new System.Random(seed ^ 0x45434F4E);
            float purse=roomGold;
            for (int i=0;i<length-1;i++)
            {
                var offers = run.Options(i);
                var encounter = offers[choice.Next(offers.Count)];
                if (encounter == EncounterType.Merchant) { funds.Add(purse); merchants++; }
                else purse+=encounter == EncounterType.Boss ? bossGold : roomGold;
            }
            total+=purse;
        }
        var note=new StringBuilder("Full-clear estimate with random portal choices, before spending or bounty bonuses.");
        note.AppendLine().Append($"Normal room: {foes} planned enemies, {roomGold:0.#} gold. Boss: {bossGold:0.#}.");
        note.AppendLine().Append($"{length} rooms: {total/256:0.#} gold, {merchants/256:0.##} merchants per run.");
        foreach (float purse in funds)
        {
            note.AppendLine().Append($"Arrive with {purse:0.#}: ");
            var prices=new SortedSet<int>();
            foreach (var item in pool.items) prices.Add(item.price);
            foreach (int price in prices) note.Append($"{price}g × {Mathf.Min(pool.stockSize,Mathf.FloorToInt(purse/price))}  ");
        }
        Debug.Log(note.ToString(),demo);
    }
}
