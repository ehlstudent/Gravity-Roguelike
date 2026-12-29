using UnityEngine;

namespace GravityRoguelike.Economy
{
    [RequireComponent(typeof(Enemy))]
    public sealed class GoldDropper : MonoBehaviour
    {
        public GoldDropTable table;
        private Enemy enemy;
        private static readonly System.Random drops = new System.Random();
        void Awake() => enemy = GetComponent<Enemy>();
        void OnEnable() => enemy.Died += Drop;
        void OnDisable() => enemy.Died -= Drop;
        void Drop(Enemy defeated) => Scatter(3);

        internal void Scatter(int piles)
        {
            var run = RunEconomy.Current;
            if (run == null || run.Player == null || table == null || table.pickup == null) return;
            int amount = table.Roll(drops)
                + Mathf.RoundToInt(run.Value(ShopEffect.Bounty));
            int ground = LayerMask.GetMask("Ground");
            Vector2 origin = transform.position;
            float radius = table.pickup.Radius;
            var demo=FindAnyObjectByType<GravityRoguelike.World.ProceduralGameplayDemo>();
            Rect bounds=default;
            bool enclosed=demo!=null && demo.TryGetLootBounds(origin,out bounds);
            if (enclosed)
                origin=new Vector2(Mathf.Clamp(origin.x,bounds.xMin+radius,bounds.xMax-radius),
                    Mathf.Clamp(origin.y,bounds.yMin+radius,bounds.yMax-radius));
            // A dying bat may overlap a ceiling. Choose the closest clear spot before scattering.
            if (Physics2D.OverlapCircle(origin,radius,ground))
            {
                bool found = false;
                for (int ring = 1; ring <= 16 && !found; ring++)
                    for (int i = 0; i < 8; i++)
                    {
                        Vector2 pos = origin + (Vector2)(Quaternion.Euler(0,0,i*45) * Vector2.up) * (ring*radius);
                        if ((enclosed && !Fits(bounds,pos,radius)) || Physics2D.OverlapCircle(pos,radius,ground)) continue;
                        origin = pos; found = true; break;
                    }
                if (!found)
                {
                    run.AddGold(amount);
                    return;
                }
            }
            int count = Mathf.Clamp(piles,1,amount);
            float offset = (float)drops.NextDouble();
            for (int i = 0; i < count; i++)
            {
                var coin = Instantiate(table.pickup,origin,Quaternion.identity);
                coin.Launch(run,amount/count + (i < amount%count ? 1 : 0), (i + offset) / count,bounds);
            }
        }

        public static bool Fits(Rect bounds, Vector2 center, float radius) =>
            center.x >= bounds.xMin + radius && center.x <= bounds.xMax - radius &&
            center.y >= bounds.yMin + radius && center.y <= bounds.yMax - radius;
    }
}
