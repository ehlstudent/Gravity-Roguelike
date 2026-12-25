using UnityEngine;

namespace GravityRoguelike.World.Visuals
{
    [DisallowMultipleComponent]
    public sealed class BlackHoleDebris : MonoBehaviour
    {
        [SerializeField] private Sprite[] fragments;
        [Range(1,64),SerializeField] private int particleCap = 36;
        [SerializeField] private Vector2 density = new Vector2(8,32);
        [SerializeField] private Vector2 driftSpeed = new Vector2(.022f,.066f);
        [SerializeField] private Vector2 shardSize = new Vector2(.018f,.028f);
        private struct Shard { public SpriteRenderer Sprite; public float Age, Angle, Spin; }
        private Shard[] shards;
        private Transform pool;
        private Vector2 lastCamera, parallax;

        private void CreatePool(Material material)
        {
            pool = new GameObject("Infalling rock fragments").transform;
            pool.SetParent(transform,false);
            shards = new Shard[Mathf.Clamp(particleCap,1,64)];
            var random = new System.Random(17921); // Independent of all run generation.
            for (int i=0;i<shards.Length;i++)
            {
                var sr = new GameObject("Rock fragment").AddComponent<SpriteRenderer>();
                sr.transform.SetParent(pool,false);
                sr.sharedMaterial = material;
                sr.sprite = fragments[random.Next(fragments.Length)];
                sr.sortingOrder = -350+i%3;
                sr.color = Color.Lerp(new Color(.29f,.30f,.44f,.13f),new Color(.43f,.39f,.48f,.27f),(i%3)*.5f);
                shards[i] = new Shard { Sprite=sr, Age=(float)random.NextDouble(),
                    Angle=(float)random.NextDouble()*Mathf.PI*2, Spin=(float)random.NextDouble()-.5f };
            }
        }

        internal void Hide() { if (pool != null) pool.gameObject.SetActive(false); }

        internal void Draw(Camera view, SpriteRenderer sky, Vector2 center,float w,float h,float depth,bool reduced,float dt)
        {
            if (!isActiveAndEnabled || !view.isActiveAndEnabled || !sky.enabled || !sky.isVisible ||
                fragments == null || fragments.Length == 0) { Hide(); return; }
            Vector2 cameraPosition = view.transform.position;
            if (pool == null) { CreatePool(sky.sharedMaterial); lastCamera = cameraPosition; }
            if (!pool.gameObject.activeSelf) pool.gameObject.SetActive(true);
            Vector2 delta = cameraPosition-lastCamera;
            lastCamera = cameraPosition;
            parallax = reduced ? Vector2.zero : Vector2.ClampMagnitude(parallax*Mathf.Exp(-dt) -
                (Vector2)view.transform.InverseTransformDirection(Vector2.ClampMagnitude(delta,h))*.06f,h*.12f);
            int count = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(density.x,density.y,depth)),0,shards.Length);
            for (int i=0;i<shards.Length;i++)
            {
                ref Shard shard = ref shards[i];
                var sr = shard.Sprite;
                sr.enabled = i<count;
                if (!sr.enabled) continue;
                int layer = i%3;
                if (!reduced)
                    shard.Age = Mathf.Repeat(shard.Age+dt*Mathf.Lerp(driftSpeed.x,driftSpeed.y,depth)*(.75f+.28f*layer),1);
                float radius = 1-shard.Age;
                float angle = shard.Angle + shard.Age*(1.1f+shard.Spin);
                if (layer==2 && (i&1)==0) angle += .35f*Mathf.Sin(3*shard.Age+i%4);
                var axis = new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                float reach = Mathf.Min((w+Mathf.Abs(center.x))/Mathf.Max(.001f,Mathf.Abs(axis.x)),
                    (h+Mathf.Abs(center.y))/Mathf.Max(.001f,Mathf.Abs(axis.y)));
                sr.transform.localPosition = center + axis*(1.15f*radius*reach) + parallax*(layer*radius);
                float size = h*Mathf.Lerp(shardSize.x,shardSize.y,depth)*(.6f+.35f*layer)*Mathf.SmoothStep(0,1,radius);
                sr.transform.localScale = new Vector3(size*(1+.6f*shard.Age),size*(1-.35f*shard.Age),1);
                sr.transform.localRotation = Quaternion.Euler(0,0,angle*Mathf.Rad2Deg+shard.Spin*36);
            }
        }
    }
}
