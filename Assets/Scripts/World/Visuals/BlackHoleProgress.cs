using System;
using UnityEngine;

namespace GravityRoguelike.World.Visuals
{
    [DisallowMultipleComponent]
    public sealed class BlackHoleProgress : MonoBehaviour
    {
        [SerializeField, Range(0, 1)] private float depthWeight = .25f;
        [SerializeField, Min(.01f)] private float smoothingTime = 1.25f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [Header("Development preview")]
        [SerializeField] private bool overrideProgress;
        [SerializeField, Range(0, 1)] private float previewProximity;
#endif
        public float Proximity01 { get; private set; }
        public event Action<float> ProximityChanged;
        private float velocity, nextPublish, published = -1;

        internal void Sample(ProceduralGameplayDemo run, bool reduced, float dt)
        {
            // Stage maze: progress is the door distance from the start; the exit room counts as the end.
            int last = run != null ? run.StageDepthSteps : 1;
            int index = run != null ? (run.IsExitRoom ? last : run.CurrentRoomIndex) : 0;
            float depth = run != null && run.ShowPortalObjective && !run.IsMerchantRoom && !reduced
                ? run.PlayerRoomDepth01 : .5f;
            // Edges in this layered graph always connect adjacent depths. The local
            // correction spans at most one step; the endpoint always targets exactly one.
            float target = index == last ? 1f : Mathf.Clamp01((index + depthWeight * (depth - .5f)) / last);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (overrideProgress) target = previewProximity;
#endif
            Proximity01 = Mathf.SmoothDamp(Proximity01, target, ref velocity, smoothingTime, Mathf.Infinity, dt);
            if (Mathf.Abs(target - Proximity01) < .0001f) { Proximity01 = target; velocity = 0; }
            if (Time.unscaledTime >= nextPublish && Proximity01 != published)
            {
                published = Proximity01;
                nextPublish = Time.unscaledTime + .1f;
                ProximityChanged?.Invoke(published);
            }
        }
    }
}
