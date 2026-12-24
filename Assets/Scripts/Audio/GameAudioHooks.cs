using System.Collections.Generic;
using GravityRoguelike.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GravityRoguelike.Audio
{
    /// <summary>
    /// Connects existing game events to sounds, so gameplay scripts need no audio code:
    /// damage (player / enemy / death), sword and bow attacks, gravity turns and blocked turns,
    /// UI buttons. Instance events (Sword, ArcherBow, Buttons) are found by a cheap periodic scan.
    /// </summary>
    public class GameAudioHooks : MonoBehaviour
    {
        private const float ScanInterval = .3f;
        private float nextScan;
        private readonly HashSet<Sword> swords = new HashSet<Sword>();
        private readonly HashSet<ArcherBow> bows = new HashSet<ArcherBow>();

        private void OnEnable()
        {
            Health.AnyDamaged += OnAnyDamaged;
            GravityRotator.GravityChanged += OnGravityChanged;
            GravityRotator.RotationBlocked += OnRotationBlocked;
        }

        private void OnDisable()
        {
            Health.AnyDamaged -= OnAnyDamaged;
            GravityRotator.GravityChanged -= OnGravityChanged;
            GravityRotator.RotationBlocked -= OnRotationBlocked;
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + ScanInterval;
            swords.RemoveWhere(s => s == null);
            bows.RemoveWhere(b => b == null);

            foreach (var sword in FindObjectsByType<Sword>(FindObjectsSortMode.None))
            {
                if (!swords.Add(sword)) continue;
                var owner = sword.transform;
                // The whoosh is the "miss" sound; a hit adds the impact on top (OnAnyDamaged).
                sword.SlashStarted += _ => AudioManager.Play(SoundId.AttackSwing, owner.position);
                sword.StabStarted += _ => AudioManager.Play(SoundId.AttackSwing, owner.position, .9f, .85f);
            }
            foreach (var bow in FindObjectsByType<ArcherBow>(FindObjectsSortMode.None))
            {
                if (!bows.Add(bow)) continue;
                var owner = bow.transform;
                bow.ShotStarted += _ => AudioManager.Play(SoundId.BowShot, owner.position);
            }
            foreach (var button in FindObjectsByType<Button>(FindObjectsSortMode.None))
                if (button.GetComponent<UiSoundHook>() == null) button.gameObject.AddComponent<UiSoundHook>();
        }

        private static void OnAnyDamaged(Health health, DamageInfo info)
        {
            if (health == null) return;
            Vector3 position = health.transform.position;
            if (health.GetComponentInParent<PlayerController2D>() != null)
            {
                // Lower and slower on the killing blow.
                AudioManager.Play(SoundId.PlayerHurt, position, 1f, health.IsDead ? .8f : 1f);
                return;
            }
            AudioManager.Play(SoundId.AttackHit, position);
            if (health.IsDead) AudioManager.Play(SoundId.EnemyDeath, position);
            else AudioManager.Play(SoundId.EnemyHurt, position);
        }

        private static void OnGravityChanged(Vector2Int direction) => AudioManager.Play(SoundId.GravityTurn);

        private static void OnRotationBlocked(float remainingCooldown) => AudioManager.Play(SoundId.GravityBlocked);
    }

    /// <summary>Hover and click sounds for a uGUI Button. Added automatically.</summary>
    public class UiSoundHook : MonoBehaviour, IPointerEnterHandler
    {
        private Button button;

        private void Awake()
        {
            button = GetComponent<Button>();
            if (button != null) button.onClick.AddListener(() => AudioManager.Play(SoundId.UiClick));
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (button != null && button.interactable) AudioManager.Play(SoundId.UiHover);
        }
    }
}
