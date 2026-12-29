using System.Collections.Generic;
using UnityEngine;

namespace GravityRoguelike.Combat
{
    /// <summary>
    /// Test helper: on-screen buttons that apply upgrade assets instantly.
    /// Put it on any object in the game scene; it finds the player after class selection.
    /// </summary>
    public class DebugSkillButtons : MonoBehaviour
    {
        [SerializeField] private UpgradeDefinition[] upgrades;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Levels granted through these buttons; the UpgradeManager does not know about them.
        private readonly Dictionary<UpgradeDefinition, int> levels = new Dictionary<UpgradeDefinition, int>();

        // The spawned player's weapon; stays empty until a player exists.
        private ActiveWeapon weapon;

        // Reports that the script is running and how many assets are in the list.
        private void Start()
        {
            Debug.Log($"DebugSkillButtons started on '{name}' with {upgrades?.Length ?? 0} upgrades", this);
        }

        // Looks for the player's weapon until there is one, also after a new run.
        private void Update()
        {
            if (weapon != null) return;

            weapon = FindAnyObjectByType<ActiveWeapon>();
            if (weapon != null)
            {
                levels.Clear(); // a new player starts without upgrades
                Debug.Log($"DebugSkillButtons found the weapon on '{weapon.name}'", weapon);
            }
        }

        // Places the drawing area in the top right corner of the screen.
        private void OnGUI()
        {
            const float width = 220f;
            const float margin = 10f;

            GUILayout.BeginArea(new Rect(Screen.width - width - margin, margin, width, Screen.height - 2 * margin));
            DrawButtons();
            GUILayout.EndArea();
        }

        // Draws one button per upgrade and a reset button.
        private void DrawButtons()
        {
            if (weapon == null || upgrades == null)
            {
                GUILayout.Label("Debug: running, but no ActiveWeapon found yet");
                return;
            }

            UpgradeContext context = CreateContext();

            foreach (UpgradeDefinition upgrade in upgrades)
            {
                if (upgrade == null) continue;

                levels.TryGetValue(upgrade, out int level);
                GUI.enabled = level < upgrade.MaxLevel && upgrade.IsAvailable(context);

                if (GUILayout.Button($"{upgrade.UpgradeName} {level}/{upgrade.MaxLevel}", GUILayout.Width(220)))
                {
                    SetLevel(context, upgrade, level + 1);
                }
            }

            GUI.enabled = true;
            if (GUILayout.Button("Reset all", GUILayout.Width(220))) ResetAll(context);
        }

        // Builds a fresh context, so a weapon switch is picked up.
        private UpgradeContext CreateContext()
        {
            // The topmost parent of the weapon is the player root.
            return new UpgradeContext(weapon.transform.root.gameObject, weapon);
        }

        // Applies the upgrade at the given level and remembers it.
        private void SetLevel(UpgradeContext context, UpgradeDefinition upgrade, int level)
        {
            upgrade.Apply(context, level);
            levels[upgrade] = level;
        }

        // Sets every upgrade granted here back to level 0.
        private void ResetAll(UpgradeContext context)
        {
            foreach (UpgradeDefinition upgrade in new List<UpgradeDefinition>(levels.Keys))
            {
                SetLevel(context, upgrade, 0);
            }
        }
#endif
    }
}