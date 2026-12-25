using System;
using GravityRoguelike.VFX;
using UnityEngine;

namespace GravityRoguelike.World.Visuals
{
    /// <summary>
    /// Unlit 1-pixel outline around a sprite, so it reads in the dark without a light of its own.
    /// Four solid-colour copies of the current animation frame are drawn behind the sprite, offset by
    /// one pixel. Optionally a faint full-body silhouette replaces the bright outline, e.g. for
    /// sleeping bats. Needs no setup: EntityLighting adds it to enemies and pickups at runtime.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EmissiveOutline : MonoBehaviour
    {
        [Tooltip("Optional. Empty: the largest sprite on this object or its children.")]
        public SpriteRenderer target;
        public Color color = Color.white;
        [Range(0f, 1f)] public float alpha = 0.35f;
        [Min(0f)] public float thicknessPixels = 1f;
        [Tooltip("Outline strength in the dark, as a share of the full strength it has in the player light.")]
        [Range(0f, 1f)] public float darkFactor = 0.02f;
        [Tooltip("Use the player light's radius from the LightingProfile: full inside half of it, faint beyond it.")]
        public bool followPlayerLightRadius = true;
        [Tooltip("Manual range when not following the light: full strength within this distance (world units)...")]
        [Min(0f)] public float fadeStart = 3f;
        [Tooltip("...and faint from this distance on (world units).")]
        [Min(0f)] public float fadeEnd = 6f;

        [Header("Silhouette (e.g. sleeping bats)")]
        public Color silhouetteColor = new Color(0.32f, 0.2f, 0.45f, 0.5f);
        [Tooltip("Outline strength while the silhouette is shown.")]
        [Range(0f, 1f)] public float silhouetteOutlineAlpha = 0.2f;
        /// <summary>When set and true, the silhouette shows instead of the bright outline.</summary>
        public Func<bool> silhouetteWhen;

        private static readonly Vector2[] Directions = { Vector2.right, Vector2.left, Vector2.up, Vector2.down };
        private readonly SpriteRenderer[] copies = new SpriteRenderer[4];
        private SpriteRenderer silhouette;

        private static readonly int SolidColorId = Shader.PropertyToID("_SolidColor");
        private static Material solidMaterial;
        private MaterialPropertyBlock block;

        // Solid colour from a property block. SpriteRenderer.color would arrive as white in Unity 6.
        private static Material SolidMaterial()
        {
            if (solidMaterial != null) return solidMaterial;
            Shader shader = Resources.Load<Shader>("VFX/SpriteSolid");
            if (shader == null || !shader.isSupported) return null;
            solidMaterial = new Material(shader) { name = "Emissive Outline" };
            return solidMaterial;
        }

        // One shared lookup for all outlines instead of a search per enemy.
        private static Transform player;
        private static float nextPlayerSearch;

        private float DistanceFade()
        {
            if (player == null && Time.unscaledTime >= nextPlayerSearch)
            {
                nextPlayerSearch = Time.unscaledTime + 0.5f;
                var controller = FindAnyObjectByType<PlayerController2D>();
                player = controller != null ? controller.transform : null;
            }
            float start = fadeStart, end = fadeEnd;
            if (followPlayerLightRadius)
            {
                float radius = LightingProfile.LoadDefault().playerOuterRadius;
                start = radius * 0.5f;
                end = radius;
            }
            if (player == null || end <= start) return darkFactor;
            float distance = Vector2.Distance(player.position, target.transform.position);
            // In the player light the outline is as strong as set; out in the dark it is only a hint.
            return Mathf.Lerp(1f, darkFactor, Mathf.InverseLerp(start, end, distance));
        }

        private void Start()
        {
            if (target == null) target = FindMainRenderer(gameObject);
            if (target == null)
            {
                enabled = false;
                return;
            }
            // Solid colour and unlit; falls back to a tinted unlit sprite if the shader is missing.
            Material material = SolidMaterial();
            if (material == null)
            {
                Debug.LogWarning("EmissiveOutline: Resources/VFX/SpriteSolid.shader missing; outlines fall back to tinted sprites.", this);
                material = VfxAssets.GlowMaterial;
            }
            block = new MaterialPropertyBlock();
            for (int i = 0; i < copies.Length; i++) copies[i] = CreateCopy($"Outline {i + 1}", material);
            silhouette = CreateCopy("Silhouette", material);
        }

        private void OnDisable()
        {
            if (silhouette == null) return;
            foreach (var copy in copies) copy.enabled = false;
            silhouette.enabled = false;
        }

        // After animation and flipping, so the copies always show the current frame.
        private void LateUpdate()
        {
            if (target == null || silhouette == null) return;
            bool visible = target.enabled && target.sprite != null && target.gameObject.activeInHierarchy;
            bool asleep = silhouetteWhen != null && silhouetteWhen();
            float pixel = visible ? thicknessPixels / target.sprite.pixelsPerUnit : 0f;
            float targetAlpha = target.color.a;

            float strength = (asleep ? silhouetteOutlineAlpha : alpha) * (visible ? DistanceFade() : 1f);
            var outline = new Color(color.r, color.g, color.b, strength * targetAlpha);
            for (int i = 0; i < copies.Length; i++)
            {
                Sync(copies[i], visible && outline.a > 0.001f, outline, -1);
                copies[i].transform.localPosition = Directions[i] * pixel;
            }
            var body = new Color(silhouetteColor.r, silhouetteColor.g, silhouetteColor.b, silhouetteColor.a * targetAlpha);
            Sync(silhouette, visible && asleep, body, 1); // Over the dark sprite, so its shape stays readable.
        }

        private SpriteRenderer CreateCopy(string copyName, Material material)
        {
            var go = new GameObject(copyName);
            go.transform.SetParent(target.transform, false);
            var copy = go.AddComponent<SpriteRenderer>();
            copy.sharedMaterial = material;
            copy.enabled = false;
            return copy;
        }

        private void Sync(SpriteRenderer copy, bool show, Color tint, int orderOffset)
        {
            copy.enabled = show;
            if (!show) return;
            copy.sprite = target.sprite;
            copy.flipX = target.flipX;
            copy.flipY = target.flipY;
            copy.drawMode = target.drawMode;
            if (target.drawMode != SpriteDrawMode.Simple) copy.size = target.size;
            copy.sortingLayerID = target.sortingLayerID;
            copy.sortingOrder = target.sortingOrder + orderOffset;
            copy.color = tint; // Used by the fallback material only.
            copy.GetPropertyBlock(block);
            block.SetColor(SolidColorId, tint);
            copy.SetPropertyBlock(block);
        }

        /// <summary>The biggest enabled sprite that is not a glow or particle effect.</summary>
        public static SpriteRenderer FindMainRenderer(GameObject root)
        {
            SpriteRenderer best = null;
            float bestArea = 0f;
            foreach (var r in root.GetComponentsInChildren<SpriteRenderer>())
            {
                if (r.sprite == null || !r.enabled || r.sharedMaterial == VfxAssets.GlowMaterial || r.sharedMaterial == VfxAssets.ParticleMaterial) continue;
                Vector3 size = r.bounds.size;
                float area = size.x * size.y;
                if (area > bestArea) { best = r; bestArea = area; }
            }
            return best;
        }
    }
}
