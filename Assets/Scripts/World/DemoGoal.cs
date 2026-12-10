using UnityEngine;

namespace GravityRoguelike.World
{
    public class DemoGoal : MonoBehaviour
    {
        public bool Complete { get; private set; }
        public bool Locked { get; private set; }

        public void SetLocked(bool locked)
        {
            Locked = locked;
            GetComponent<Collider2D>().enabled = !locked && !Complete;
            var visual = GetComponent<SpriteRenderer>();
            if (visual != null) visual.color = locked ? Color.gray : Color.green;
        }

        public void ResetGoal()
        {
            Complete = false;
            SetLocked(false);
            GetComponent<Collider2D>().enabled = true;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (Locked || Complete || other.GetComponentInParent<PlayerController2D>() == null) return;
            Complete = true;
            GetComponent<Collider2D>().enabled = false;
        }
    }
}
