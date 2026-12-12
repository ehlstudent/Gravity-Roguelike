using GravityRoguelike.Combat;
using UnityEngine;

namespace GravityRoguelike.UI
{
    /// <summary>Screen-aligned health indicator, shared by placed and spawned enemies.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Health))]
    public class EnemyHealthBar : MonoBehaviour
    {
        private Health health;
        private Collider2D body;
        public float Fill => health == null ? 0f : Mathf.Clamp01((float)health.CurrentHealth / health.MaxHealth);
        public bool IsVisible => health != null && !health.IsDead && health.CurrentHealth < health.MaxHealth;

        private void Awake()
        {
            health = GetComponent<Health>();
            body = GetComponent<Collider2D>();
        }

        private void OnGUI()
        {
            if (!IsVisible || FrontEndMenu.BlocksGameplay || Time.timeScale <= 0f) return;
            Camera camera = Camera.main;
            if (camera == null) return;
            Vector3 center = body != null ? body.bounds.center : transform.position;
            Vector3 point = camera.WorldToScreenPoint(center);
            if (point.z <= 0f || point.x < 0f || point.x > Screen.width || point.y < 0f || point.y > Screen.height) return;
            float offset = 20f;
            if (body != null)
            {
                Vector3 up = camera.transform.up;
                Vector3 extents = body.bounds.extents;
                float radius = Mathf.Abs(up.x) * extents.x + Mathf.Abs(up.y) * extents.y;
                offset += Vector3.Distance(point, camera.WorldToScreenPoint(center + up * radius));
            }
            Rect rect = new Rect(point.x - 25f, Screen.height - point.y - offset, 50f, 7f);
            Color previous = GUI.color;
            GUI.color = new Color(0.08f, 0.03f, 0.1f, 0.95f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = new Color(0.85f, 0.16f, 0.25f);
            GUI.DrawTexture(new Rect(rect.x + 1f, rect.y + 1f, 48f * Fill, 5f), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
