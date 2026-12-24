using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GravityRoguelike.World.Visuals
{
    /// <summary>
    /// A small pulsing point light for portals, pickups and the boss. Colour and brightness can follow
    /// live values (e.g. a portal opening). The light never rotates, so it looks the same in every
    /// gravity direction. EntityLighting adds it at runtime.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ObjectLight : MonoBehaviour
    {
        public Color color = Color.white;
        [Min(0f)] public float intensity = 0.9f;
        [Min(0f)] public float innerRadius = 0.3f;
        [Min(0.1f)] public float outerRadius = 3f;
        [Range(0f, 1f)] public float falloff = 0.7f;
        [Tooltip("Brightness swing of the pulse, as a fraction of the intensity.")]
        [Range(0f, 1f)] public float pulseAmount = 0.15f;
        [Min(0f)] public float pulseSpeed = 2.5f;
        [Tooltip("Cast shadows from the room's walls (needs AtmosphereDirector's wall shadows).")]
        public bool shadows;
        [Range(0f, 1f)] public float shadowIntensity = 0.7f;
        [Tooltip("Light centre relative to this object.")]
        public Vector2 offset;

        /// <summary>Optional live colour, e.g. the portal's current tint.</summary>
        public Func<Color> colorSource;
        /// <summary>Optional live brightness, e.g. dim while a portal is locked.</summary>
        public Func<float> intensitySource;

        private Light2D light2D;
        private float phase;

        public Light2D Light => light2D;

        private void Awake()
        {
            var go = new GameObject("Object Light 2D");
            go.transform.SetParent(transform, false);
            light2D = go.AddComponent<Light2D>(); // Point light, all sorting layers by default.
            light2D.lightType = Light2D.LightType.Point;
            light2D.shadowsEnabled = false;
            phase = UnityEngine.Random.value * Mathf.PI * 2f; // Neighbouring lights do not pulse in sync.
        }

        private void OnEnable() { if (light2D != null) light2D.enabled = true; }
        private void OnDisable() { if (light2D != null) light2D.enabled = false; }

        private void LateUpdate()
        {
            float pulse = 1f + pulseAmount * Mathf.Sin(Time.time * pulseSpeed + phase);
            Color tint = colorSource != null ? colorSource() : color;
            light2D.color = new Color(tint.r, tint.g, tint.b, 1f);
            light2D.intensity = (intensitySource != null ? intensitySource() : intensity) * pulse;
            light2D.pointLightInnerRadius = Mathf.Min(innerRadius, outerRadius);
            light2D.pointLightOuterRadius = outerRadius;
            light2D.falloffIntensity = falloff;
            light2D.shadowsEnabled = shadows;
            light2D.shadowIntensity = shadowIntensity;
            // World-upright at the offset point, whatever the parent's rotation.
            light2D.transform.SetPositionAndRotation(transform.TransformPoint(offset), Quaternion.identity);
        }
    }
}
