namespace GravityRoguelike.Combat
{
    public enum EnemyElement { None, Ice, Fire, Poison }

    // Scaled game time keeps both effects paused with gameplay.
    public struct ElementalEffects
    {
        private const float PoisonInterval = 1.5f;
        private float frozenUntil;
        private float nextTick;
        private int ticksLeft;

        public bool IsSlowed(float now) => now < frozenUntil;
        public bool IsPoisoned => ticksLeft > 0;
        public float IceRemaining(float now) => System.Math.Max(0f, frozenUntil - now);
        public float PoisonRemaining(float now) => IsPoisoned
            ? System.Math.Max(0f, nextTick + (ticksLeft - 1) * PoisonInterval - now)
            : 0f;

        public void Apply(EnemyElement element, float now)
        {
            if (element == EnemyElement.Ice)
                frozenUntil = now + 2f;
            else if (element == EnemyElement.Poison)
            {
                // Refresh the duration without postponing the next tick.
                if (!IsPoisoned) nextTick = now + PoisonInterval;
                ticksLeft = 2;
            }
        }

        public bool ConsumePoisonTick(float now)
        {
            if (!IsPoisoned || now < nextTick) return false;
            ticksLeft--;
            nextTick += PoisonInterval;
            return true;
        }
    }
}
