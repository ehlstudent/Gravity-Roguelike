using UnityEngine;
using GravityRoguelike.VFX;
using GravityRoguelike.World;

namespace GravityRoguelike.Economy
{
    [RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D), typeof(SpriteRenderer))]
    public sealed class GoldPickup : MonoBehaviour
    {
        [Min(.1f)] public float magnetRadius = 3.2f, magnetSpeed = 9;
        public AudioClip pickupSound;
        RunEconomy run;
        Rigidbody2D body;
        Transform art;
        int value, ground;
        float phase;
        Rect roomBounds;
        Vector2 spawn;
        public float Radius => GetComponent<CircleCollider2D>().radius;
        public void Launch(RunEconomy owner,int amount,float scatter,Rect bounds)
        {
            run = owner; value = amount;
            run.Ended += Remove;
            body = GetComponent<Rigidbody2D>();
            roomBounds=bounds; spawn=body.position;
            ground = LayerMask.GetMask("Ground");
            // Follow the section gravity of fractured rooms (not only the global gravity),
            // like the player and enemies do. Outside a field it falls back to Physics2D.gravity.
            var gravity = GravityBody.Attach(body);
            Vector2 down = Physics2D.gravity.normalized;
            if (gravity.isActiveAndEnabled) { gravity.Sample(); down = gravity.Down; }
            Vector2 side = new Vector2(-down.y,down.x);
            body.linearVelocity = -down * 2.4f + side * ((scatter-.5f)*4);
            phase = scatter*6;
            // Keep the physical footprint fixed as the coin turns.
            var source = GetComponent<SpriteRenderer>();
            art = new GameObject("Spinning coin").transform;
            art.SetParent(transform,false);
            var view = art.gameObject.AddComponent<SpriteRenderer>();
            view.sprite = source.sprite; view.sortingOrder = source.sortingOrder;
            source.enabled = false;
        }
        void Update()
        {
            if (art != null) art.localScale = new Vector3(.35f+.65f*Mathf.Abs(Mathf.Cos(Time.time*5+phase)),1,1);
        }
        void FixedUpdate()
        {
            if (run?.Player == null || run.PlayerHealth.IsDead) return;
            if (roomBounds.width>0 && !roomBounds.Contains(body.position))
            {
                body.position=spawn;
                body.linearVelocity=Vector2.zero;
            }
            Vector2 toPlayer = (Vector2)run.Player.transform.position-body.position;
            float range = magnetRadius*(1+run.Value(ShopEffect.Magnet));
            if (toPlayer.sqrMagnitude > range*range || Physics2D.Linecast(body.position,run.Player.transform.position,ground)) return;
            body.linearVelocity = toPlayer.normalized * magnetSpeed;
        }
        void OnTriggerEnter2D(Collider2D other) => Collect(other);
        void OnTriggerStay2D(Collider2D other) => Collect(other);
        void Collect(Collider2D other)
        {
            if (value <= 0 || run?.Player == null || run.PlayerHealth.IsDead || other.GetComponentInParent<PlayerController2D>() != run.Player) return;
            int amount = value; value = 0;
            run.AddGold(amount);
            GameVfx.EnsureInstance().ShowFloatingText("+" + amount,transform.position,new Color(1,.8f,.3f));
            if (pickupSound != null) AudioSource.PlayClipAtPoint(pickupSound,transform.position);
            else GravityRoguelike.Audio.AudioManager.Play(GravityRoguelike.Audio.SoundId.GoldPickup, transform.position);
            Remove();
        }
        void Remove() { gameObject.SetActive(false); Destroy(gameObject); }
        void OnDestroy() { if (run != null) run.Ended -= Remove; }
    }
}
