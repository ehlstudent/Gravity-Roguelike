using UnityEngine;

namespace GravityRoguelike.Economy
{
    public sealed class MerchantStall : MonoBehaviour
    {
        Transform keeper;
        float boughtAt = -10;
        public static MerchantStall Create(Transform parent, Vector2 floor, ShopPoolDefinition pool)
        {
            var root = new GameObject("Merchant • Lantern Exchange").AddComponent<MerchantStall>();
            root.transform.SetParent(parent,false);
            root.transform.position = floor;
            // Sort the entire stall, including its embers, behind the player's lowest body/weapon layer.
            root.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>().sortingOrder = -2;
            root.Picture("Canopy, lanterns and counter",pool.stall,new Vector2(0,1.9f),1.9f,8);
            root.keeper = root.Picture("Merchant",pool.portrait,new Vector2(0,1.85f),2.85f,9);
            var dust = new GameObject("Lantern embers").AddComponent<ParticleSystem>();
            dust.transform.SetParent(root.transform,false);
            dust.transform.localPosition = Vector2.up;
            dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = dust.main;
            main.startColor = new Color(1,.65f,.22f,.52f); main.startSize=.048f;
            main.startSpeed=.23f; main.startLifetime=3; main.maxParticles=18;
            var emission=dust.emission; emission.rateOverTime=4;
            var shape=dust.shape; shape.shapeType=ParticleSystemShapeType.Box; shape.scale=new Vector3(5,1,0);
            var speed=dust.velocityOverLifetime; speed.enabled=true; speed.y=.22f;
            var renderer=dust.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=root.keeper.GetComponent<SpriteRenderer>().sharedMaterial;
            renderer.sortingOrder=10;
            dust.Play();
            return root;
        }
        Transform Picture(string label,Sprite sprite,Vector2 offset,float scale,int order)
        {
            var view=new GameObject(label).AddComponent<SpriteRenderer>();
            view.transform.SetParent(transform,false); view.transform.localPosition=offset;
            view.transform.localScale=Vector3.one*scale; view.sprite=sprite; view.sortingOrder=order;
            return view.transform;
        }
        public void Thank() => boughtAt=Time.unscaledTime;
        void Update()
        {
            float nod=Mathf.Max(0,1-(Time.unscaledTime-boughtAt)*3);
            keeper.localPosition=new Vector2(0,1.85f+.045f*Mathf.Sin(Time.time*2)-.14f*Mathf.Sin(nod*Mathf.PI));
        }
    }
}
