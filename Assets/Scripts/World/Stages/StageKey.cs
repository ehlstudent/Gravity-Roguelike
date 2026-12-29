using System;
using GravityRoguelike.VFX;
using UnityEngine;

namespace GravityRoguelike.World.Stages
{
    /// <summary>
    /// The stage key the boss drops. Floats in place, glows (also in dark rooms) and is pulled
    /// to the player when close. Collecting it unlocks the stage goal.
    /// </summary>
    public class StageKey : MonoBehaviour
    {
        private const float MagnetRadius = 2.5f, MagnetSpeed = 7f;
        private static Sprite keySprite;
        private Action<StageKey> collected;
        private Vector3 home;
        private Transform art;
        private bool taken;

        public static StageKey Spawn(Transform parent, Vector2 position, Action<StageKey> onCollected)
        {
            var go = new GameObject("Stage Key");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var key = go.AddComponent<StageKey>();
            key.home = position;
            key.collected = onCollected;
            var trigger = go.AddComponent<CircleCollider2D>();
            trigger.isTrigger = true;
            trigger.radius = .45f;

            var halo = new GameObject("Key glow").AddComponent<SpriteRenderer>();
            halo.transform.SetParent(go.transform, false);
            halo.transform.localScale = Vector3.one * 1.3f;
            halo.sprite = VfxAssets.SoftCircle;
            halo.sharedMaterial = VfxAssets.GlowMaterial;
            halo.color = new Color(1f, .8f, .25f, .55f);
            halo.sortingOrder = 19;

            key.art = new GameObject("Key").transform;
            key.art.SetParent(go.transform, false);
            var view = key.art.gameObject.AddComponent<SpriteRenderer>();
            view.sprite = KeySprite();
            view.sortingOrder = 20;
            // Unlit, so the key stays visible outside the player's light.
            var unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (unlit != null) view.material = new Material(unlit);
            return key;
        }

        private void Update()
        {
            if (taken) return;
            float t = Time.time;
            art.localPosition = new Vector3(0, Mathf.Sin(t * 2.5f) * .08f, 0);
            art.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 1.7f) * 12f);
            var player = FindPlayer();
            if (player == null) return;
            Vector3 to = player.transform.position - transform.position;
            if (to.sqrMagnitude < MagnetRadius * MagnetRadius)
                transform.position += to.normalized * Mathf.Min(to.magnitude, MagnetSpeed * Time.deltaTime);
        }

        private static PlayerController2D cachedPlayer;
        private static PlayerController2D FindPlayer()
        {
            if (cachedPlayer == null || !cachedPlayer.isActiveAndEnabled)
                cachedPlayer = FindAnyObjectByType<PlayerController2D>();
            return cachedPlayer;
        }

        private void OnTriggerEnter2D(Collider2D other) => TryCollect(other);
        private void OnTriggerStay2D(Collider2D other) => TryCollect(other);

        private void TryCollect(Collider2D other)
        {
            if (taken || other.GetComponentInParent<PlayerController2D>() == null) return;
            taken = true;
            GameVfx.EnsureInstance().ShowFloatingText("Schlüssel!", transform.position, new Color(1f, .85f, .3f), 1.4f);
            GravityRoguelike.Audio.AudioManager.Play(GravityRoguelike.Audio.SoundId.ItemPickup, transform.position, 1f, .8f);
            collected?.Invoke(this);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        /// <summary>Back to where it was dropped (used when the player leaves the room).</summary>
        public void ReturnHome() => transform.position = home;

        // A small golden key drawn in code (ring, shaft, two teeth), 24 x 12 pixels.
        private static Sprite KeySprite()
        {
            if (keySprite != null) return keySprite;
            const int w = 24, h = 12;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var gold = new Color(1f, .82f, .25f);
            var dark = new Color(.62f, .42f, .08f);
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = x - 5.5f, dy = y - 5.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                bool ring = r <= 5.5f && r >= 2.6f;
                bool shaft = x >= 10 && x <= 22 && y >= 5 && y <= 6;
                bool teeth = (x >= 17 && x <= 18 || x >= 21 && x <= 22) && y >= 1 && y <= 4;
                bool edge = ring && (r > 4.6f || r < 3.4f);
                pixels[y * w + x] = ring || shaft || teeth ? (edge ? dark : gold) : Color.clear;
            }
            texture.SetPixels(pixels);
            texture.Apply();
            keySprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 32f); // 0.75 x 0.375 units
            return keySprite;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { keySprite = null; cachedPlayer = null; }
    }
}
