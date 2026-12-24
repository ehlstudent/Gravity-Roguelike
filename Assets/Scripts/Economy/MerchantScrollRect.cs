using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GravityRoguelike.Economy
{
    public sealed class MerchantScrollRect : ScrollRect
    {
        // Some input modules send wheel ticks, others raw deltas. One event moves at most a tenth of a row.
        public override void OnScroll(PointerEventData eventData)
        {
            if (!IsActive() || !vertical) return;
            float overflow = Mathf.Max(0, content.rect.height - viewport.rect.height);
            var position = content.anchoredPosition;
            float delta = Mathf.Clamp(eventData.scrollDelta.y,-1f,1f) * scrollSensitivity;
            position.y = Mathf.Clamp(position.y - delta,0,overflow);
            StopMovement();
            content.anchoredPosition = position;
        }
    }
}
