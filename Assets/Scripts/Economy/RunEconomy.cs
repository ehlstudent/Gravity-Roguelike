using System;
using System.Collections.Generic;
using GravityRoguelike.Combat;
using GravityRoguelike.Run;
using UnityEngine;

namespace GravityRoguelike.Economy
{
    // One in-memory purse and inventory per generated run. The player can spawn after the map.
    public sealed class RunEconomy
    {
        public static RunEconomy Current { get; private set; }
        public readonly ShopPoolDefinition Pool;
        public readonly int Seed;
        public int Gold { get; private set; }
        public PlayerController2D Player { get; private set; }
        public Rigidbody2D PlayerBody { get; private set; }
        public Health PlayerHealth { get; private set; }
        public ClassDefinition Choice { get; private set; }
        public bool InMerchant { get; private set; }
        public int Room { get; private set; } = -1;
        public event Action<int> OnGoldChanged;
        public event Action<ShopItemDefinition> OnItemPurchased;
        public event Action InsufficientGold;
        public event Action Ended;
        readonly Dictionary<ShopItemDefinition,int> inventory = new Dictionary<ShopItemDefinition,int>();
        readonly Dictionary<ShopEffect,float> modifiers = new Dictionary<ShopEffect,float>();
        readonly Dictionary<(int,ClassDefinition),List<ShopItemDefinition>> stock = new Dictionary<(int,ClassDefinition),List<ShopItemDefinition>>();
        readonly Dictionary<(int,ClassDefinition),int> rerolls = new Dictionary<(int,ClassDefinition),int>();
        UpgradeContext skillContext;
        readonly HashSet<(int,ShopItemDefinition)> sold = new HashSet<(int,ShopItemDefinition)>();
        readonly HashSet<int> visited = new HashSet<int>(), shieldUsed = new HashSet<int>();
        float stolenLife;

        RunEconomy(ShopPoolDefinition pool,int seed) { Pool = pool; Seed = seed; }
        public static void Begin(ShopPoolDefinition pool,int seed) { End(); Current = new RunEconomy(pool,seed); }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void End()
        {
            var previous = Current;
            Current = null;
            if (previous == null) return;
            previous.ApplyOwnedSkills(reset:true);
            if (previous.Player != null && previous.Value(ShopEffect.Reach) > 0)
                foreach (var sword in previous.Player.GetComponentsInChildren<Sword>(true)) sword.SetWidthMultiplier(1f);
            if (previous.PlayerHealth != null && previous.Value(ShopEffect.Vitality) > 0)
                previous.PlayerHealth.ResetMaxHealth();
            previous.Gold = 0;
            previous.inventory.Clear(); previous.modifiers.Clear();
            previous.sold.Clear(); previous.stock.Clear(); previous.rerolls.Clear(); previous.visited.Clear(); previous.shieldUsed.Clear();
            previous.stolenLife = 0;
            previous.Ended?.Invoke();
            previous.OnGoldChanged?.Invoke(0);
            previous.Player = null; previous.PlayerHealth = null; previous.PlayerBody = null;
        }
        public void Bind(PlayerController2D player, ClassDefinition choice)
        {
            if (Player == player && Choice == choice) return;
            ApplyOwnedSkills(reset:true);
            Player = player;
            PlayerBody = player.GetComponent<Rigidbody2D>();
            Choice = choice;
            PlayerHealth = player.GetComponent<Health>();
            skillContext = new UpgradeContext(player.gameObject,player.GetComponentInChildren<ActiveWeapon>(true));
            int vitality = Mathf.RoundToInt(Value(ShopEffect.Vitality));
            if (vitality > 0) PlayerHealth.AddMaxHealth(vitality);
            ApplyOwnedSkills(reset:false);
            ApplyReach();
        }
        void ApplyOwnedSkills(bool reset)
        {
            if (Player == null || skillContext == null) return;
            foreach (var purchase in inventory)
                if (purchase.Key.skill != null && purchase.Key.AvailableTo(Choice))
                    purchase.Key.skill.Apply(skillContext,reset ? 0 : purchase.Value);
        }
        public void Enter(int room, bool merchant)
        {
            Room = room; InMerchant = merchant;
            if (merchant) visited.Add(room);
        }
        public float Value(ShopEffect effect) => modifiers.TryGetValue(effect,out float n) ? n : 0;
        public static float Bonus(ShopEffect effect) => Current?.Value(effect) ?? 0;
        public int Owned(ShopItemDefinition item) => inventory.TryGetValue(item,out int n) ? n : 0;
        public void AddGold(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
            Gold = checked(Gold + amount); OnGoldChanged?.Invoke(Gold);
        }
        public bool TrySpend(int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (Gold < amount) { InsufficientGold?.Invoke(); return false; }
            Gold -= amount; OnGoldChanged?.Invoke(Gold); return true;
        }

        public IReadOnlyList<ShopItemDefinition> Stock()
        {
            var key = (Room,Choice);
            if (!stock.TryGetValue(key,out var existing))
                stock[key] = existing = DrawStock(0,null);
            return existing;
        }
        bool Eligible(ShopItemDefinition item) => item != null && item.AvailableTo(Choice) && !Sold(item)
            && (item.skill == null || (skillContext != null && item.skill.IsAvailable(skillContext)));

        List<ShopItemDefinition> DrawStock(int roll,List<ShopItemDefinition> previous)
        {
            var candidates = new List<ShopItemDefinition>();
            var offers = new List<ShopItemDefinition>();
            foreach (var item in Pool.items)
                if (Eligible(item) && !candidates.Contains(item)) candidates.Add(item);
            var rng = new System.Random(unchecked(Seed * 397 ^ Room * 7919 ^ roll * 104729));
            for (int i=candidates.Count-1;i>0;i--)
            {
                int j = rng.Next(i+1);
                (candidates[i],candidates[j]) = (candidates[j],candidates[i]);
            }
            // Obey the same quotas on reroll, preferring previously unseen wares within each group.
            void Pick(Predicate<ShopItemDefinition> match)
            {
                if (offers.Count >= Pool.stockSize) return;
                int i = candidates.FindIndex(item => match(item) && (previous == null || !previous.Contains(item)));
                if (i < 0) i = candidates.FindIndex(match);
                if (i < 0) return;
                offers.Add(candidates[i]);
                candidates.RemoveAt(i);
            }
            Pick(item => item.HasEffect(ShopEffect.Heal));
            Pick(item => item.category == ShopCategory.StatBoost);
            for (int i=0;i<2;i++)
                Pick(item => item.category == ShopCategory.Skill && item.allowedClasses != null && item.allowedClasses.Length == 1);
            Pick(item => item.category == ShopCategory.Skill);
            while (offers.Count < Pool.stockSize && candidates.Count > 0) Pick(item => true);
            return offers;
        }
        public bool CanReroll()
        {
            if (!InMerchant || PlayerHealth == null || PlayerHealth.IsDead ||
                !stock.TryGetValue((Room,Choice),out var previous)) return false;
            return Array.Exists(Pool.items,item => Eligible(item) && !previous.Contains(item));
        }
        public bool TryReroll()
        {
            if (!CanReroll()) return false;
            var key = (Room,Choice);
            var old = stock[key];
            rerolls.TryGetValue(key,out int roll);
            var next = DrawStock(roll+1,old);
            // Small custom stock sizes can leave all slots reserved. Still guarantee a new offer.
            if (next.TrueForAll(old.Contains))
                next[next.Count-1] = Array.Find(Pool.items,item => Eligible(item) && !old.Contains(item));
            if (!TrySpend(Mathf.Max(1,Pool.rerollPrice))) return false;
            stock[key] = next;
            rerolls[key] = roll+1;
            return true;
        }
        public bool Sold(ShopItemDefinition item) => sold.Contains((Room,item)) || Owned(item) >= item.StackLimit;
        public int Price(ShopItemDefinition item) => Mathf.CeilToInt(item.price *
            (1 + Mathf.Max(0,visited.Count-1)*Pool.visitMarkup + Owned(item)*Pool.stackMarkup));
        public bool Useful(ShopItemDefinition item) => item.skill != null ? item.skill.IsAvailable(skillContext) :
            item.HasEffect(ShopEffect.Heal) ? PlayerHealth.CurrentHealth < PlayerHealth.MaxHealth :
            !item.HasEffect(ShopEffect.Vitality) || (!PlayerHealth.IsMaxHealthLocked && PlayerHealth.MaxHealth < Health.MaxHealthCap);
        public bool Buy(ShopItemDefinition item)
        {
            if (!InMerchant || PlayerHealth == null || PlayerHealth.IsDead || !item.AvailableTo(Choice) ||
                !stock.TryGetValue((Room,Choice),out var offers) || !offers.Contains(item) || Sold(item) || !Useful(item)) return false;
            if (Gold < Price(item)) { InsufficientGold?.Invoke(); return false; }
            // Reserve before notifying listeners to make repeat clicks/reentrant calls harmless.
            sold.Add((Room,item));
            TrySpend(Price(item));
            inventory[item] = Owned(item)+1;
            var effect = item.effect;
            if (item.skill != null) item.skill.Apply(skillContext,Owned(item));
            else if (effect.stat == ShopEffect.Heal) PlayerHealth.Heal(Mathf.RoundToInt(effect.amount));
            else
            {
                modifiers[effect.stat] = Value(effect.stat)+effect.amount;
                if (effect.stat == ShopEffect.Vitality) PlayerHealth.AddMaxHealth(Mathf.RoundToInt(effect.amount));
                if (effect.stat == ShopEffect.Reach) ApplyReach();
            }
            OnItemPurchased?.Invoke(item);
            return true;
        }
        void ApplyReach()
        {
            if (Value(ShopEffect.Reach) <= 0) return;
            var skills = skillContext.GetPlayerComponent<SwordUpgrades>();
            float width = skills != null ? skills.WidthMultiplier : 1f;
            foreach (var sword in Player.GetComponentsInChildren<Sword>(true))
                sword.SetWidthMultiplier(width * (1 + Value(ShopEffect.Reach)));
        }
        public bool UseShield() => Room >= 0 && Value(ShopEffect.Shield) > 0 && shieldUsed.Add(Room);
        public void Leech()
        {
            stolenLife += Value(ShopEffect.Lifesteal);
            int hearts = Mathf.FloorToInt(stolenLife);
            if (hearts > 0) { stolenLife -= hearts; PlayerHealth.Heal(hearts); }
        }
    }
}
