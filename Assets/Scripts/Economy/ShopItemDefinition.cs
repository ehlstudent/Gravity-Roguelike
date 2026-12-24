using GravityRoguelike.Run;
using GravityRoguelike.Combat;
using UnityEngine;

namespace GravityRoguelike.Economy
{
    public enum ShopCategory { Skill, StatBoost, Item }

    [CreateAssetMenu(menuName = "Economy/Shop Item")]
    public sealed class ShopItemDefinition : ScriptableObject
    {
        public string title;
        [TextArea] public string description;
        public Sprite icon;
        [Min(1)] public int price = 1;
        public ShopCategory category;
        [Min(1)] public int maxStacks = 1;
        public ClassDefinition[] allowedClasses;
        public ShopEffectDefinition effect;
        public UpgradeDefinition skill;
        public int StackLimit => skill != null ? skill.MaxLevel : maxStacks;
        public bool HasEffect(ShopEffect stat) => effect != null && effect.stat == stat;

        public bool AvailableTo(ClassDefinition choice) => allowedClasses == null || allowedClasses.Length == 0 ||
            System.Array.IndexOf(allowedClasses, choice) >= 0;
    }
}
