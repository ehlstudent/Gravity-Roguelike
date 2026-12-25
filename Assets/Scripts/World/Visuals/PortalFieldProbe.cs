using System;
using System.Reflection;
using UnityEngine;

namespace GravityRoguelike.World.Visuals
{
    // The branching-portals scenes can run without the fractured-gravity feature.
    // Bind its optional API once; normal sampling uses typed delegates.
    internal sealed class PortalFieldProbe : IDisposable
    {
        private static readonly Type FieldType = typeof(GravityRotator).Assembly.GetType("GravityRoguelike.World.RoomGravityField");
        private static readonly Func<Vector2, MonoBehaviour> At = Bind<Func<Vector2, MonoBehaviour>>(FieldType?.GetMethod("At"));
        private static readonly EventInfo Changed = FieldType?.GetEvent("OnSectionGravityChanged");
        private static readonly Type Rotator = typeof(GravityRotator);
        private readonly Action<int, GravityDirection> applied;
        private MonoBehaviour field;
        private GravityRotator input;
        private Func<Vector2,int,int> sectionAt;
        private Func<Vector2,int,Vector2> getGravity;
        private Func<bool> reduced;
        private Func<MonoBehaviour> pendingField;
        private Func<int> pendingSection;
        private Func<float> progress;
        private Vector2 lastPosition, gravity;
        private int section = -1;
        private bool dirty = true;

        internal PortalFieldProbe() { applied = OnApplied; }
        private static T Bind<T>(MethodInfo method, object target = null) where T : Delegate =>
            method == null ? null : (T)method.CreateDelegate(typeof(T),target);
        private void OnApplied(int index, GravityDirection direction) { if (index == section) dirty = true; }
        public bool Reduced => reduced != null && reduced();
        public float Charge => field != null && pendingField != null && pendingSection != null &&
            progress != null && pendingField() == field &&
            pendingSection() == section ? progress() : 0f;

        public Vector2 Sample(Vector2 position)
        {
            if (input != GravityRotator.Instance)
            {
                input = GravityRotator.Instance;
                reduced = null; pendingField = null;
                if (input != null)
                {
                    reduced = Bind<Func<bool>>(Rotator.GetProperty("ReduceMotion")?.GetMethod,input);
                    pendingField = Bind<Func<MonoBehaviour>>(Rotator.GetProperty("PendingField")?.GetMethod,input);
                    pendingSection = Bind<Func<int>>(Rotator.GetProperty("PendingSection")?.GetMethod,input);
                    progress = Bind<Func<float>>(Rotator.GetProperty("ChargeProgress")?.GetMethod,input);
                }
            }
            var next = At?.Invoke(position);
            if (field != next)
            {
                Dispose();
                field = next;
                if (field != null)
                {
                    sectionAt = Bind<Func<Vector2,int,int>>(FieldType.GetMethod("SectionAt"),field);
                    getGravity = Bind<Func<Vector2,int,Vector2>>(FieldType.GetMethod("GetGravity"),field);
                    Changed.AddEventHandler(field,applied);
                }
            }
            if (field == null) return Physics2D.gravity;
            if (dirty || position != lastPosition)
            {
                section = sectionAt(position,section);
                gravity = getGravity(position,section);
                lastPosition = position;
                dirty = false;
            }
            return gravity;
        }

        public void Dispose()
        {
            if (field != null) Changed.RemoveEventHandler(field,applied);
            field = null;
            section = -1;
            dirty = true;
        }
    }
}
