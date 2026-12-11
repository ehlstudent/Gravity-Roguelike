using UnityEngine;

namespace GravityRoguelike.UI
{
    /// <summary>Non-interactive boss HUD, hidden outside the encounter and while menus are open.</summary>
    [RequireComponent(typeof(VoidBatBoss))]
    public class BossHealthBar : MonoBehaviour
    {
        private VoidBatBoss boss;
        private void Awake() => boss = GetComponent<VoidBatBoss>();
        private void OnGUI()
        {
            if (boss == null || !boss.EncounterActive || FrontEndMenu.BlocksGameplay) return;
            float width = Mathf.Min(440, Screen.width * .55f);
            var rect = new Rect((Screen.width - width) / 2, 20, width, 54);
            GUI.Box(rect, "VOID-FLEDERMAUS");
            var previous = GUI.color;
            GUI.color = new Color(.15f, .05f, .2f);
            GUI.DrawTexture(new Rect(rect.x + 10, 46, width - 20, 16), Texture2D.whiteTexture);
            GUI.color = new Color(.7f, .2f, .85f);
            float fill = (float)boss.BossHealth.CurrentHealth / boss.BossHealth.MaxHealth;
            GUI.DrawTexture(new Rect(rect.x + 10, 46, (width - 20) * fill, 16), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
