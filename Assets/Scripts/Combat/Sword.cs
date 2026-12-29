using System.Collections;
using System.Collections.Generic;
using GravityRoguelike.Economy;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GravityRoguelike.Combat
{
    [DefaultExecutionOrder(110)]
    [RequireComponent(typeof(Animator))]
    public class Sword : MonoBehaviour
    {
        [Header("Input and animation")]
        [SerializeField] private InputActionReference attackAction;
        [SerializeField] private InputActionReference stabAction;
        [Tooltip("Second sword only: repeats this sword's attacks a moment later. " +
            "A follower ignores the input actions above.")]
        [SerializeField] private Sword leaderSword;
        [Tooltip("Second sword only: seconds after the leader. Shrinks with faster attacks.")]
        [SerializeField, Min(0f)] private float followDelay = 0.2f;
        [Tooltip("Origin for checking whether level geometry blocks an attack.")]
        [SerializeField] private Transform slashAnimSpawnPoint;
        [SerializeField, Min(0.01f)] private float attackDuration = 0.42f;
        [Tooltip("Minimum time between attack starts. An unfinished swing also blocks attacks.")]
        [SerializeField, Min(0f)] private float attackCooldown = 0.45f;

        [Header("Void Knight stab")]
        [SerializeField, Min(0.01f)] private float stabDuration = 0.5f;
        [SerializeField] private SpriteRenderer swingVisual;
        [SerializeField] private SpriteRenderer stabVisual;
        [Tooltip("Animated position and XY scale describe the blade's damage box in world units.")]
        [SerializeField] private Transform stabHitPoint;
        [Tooltip("Scales the animated stab box. (1, 1) preserves the existing hit area.")]
        [SerializeField] private Vector2 stabHitBoxScale = Vector2.one;
        [Tooltip("Local offset from the animated stab hit point, shared by damage and gizmos.")]
        [SerializeField] private Vector2 stabHitBoxOffset = Vector2.zero;
        [Tooltip("Extra angle in degrees relative to the animated stab hit point.")]
        [SerializeField] private float stabHitBoxAngle = 0f;

        [Header("Damage")]
        [Tooltip("Tip of the blade.")]
        [SerializeField] private Transform hitPoint;
        [Tooltip("Hilt end of the blade. The slash hitbox reaches from here to the hit point. " +
            "Empty = this sword's own position.")]
        [SerializeField] private Transform bladeBase;
        [Tooltip("Half the thickness of the slash hitbox.")]
        [SerializeField, Min(0.01f)] private float hitRadius = 0.2f;
        [SerializeField, Min(1)] private int damage = 1;
        [Tooltip("Only colliders on these layers with a Health component on a parent can be hit.")]
        [SerializeField] private LayerMask targetLayers = 1;
        [Tooltip("Solid level geometry blocks damage. Uses the existing Ground layer.")]
        [SerializeField] private LayerMask blockingLayers = 8;
        [SerializeField, Min(0f)] private float knockback = 6f;

#if UNITY_EDITOR
        [Header("Scene view")]
        [Tooltip("When selected, draw the actual slash capsule (red) and stab box (yellow).")]
        [SerializeField] private bool showAttackGizmos = true;
#endif

        private static readonly int AttackParameter = Animator.StringToHash("Attack");
        private static readonly int SwingUpParameter = Animator.StringToHash("SwingUp");
        private static readonly int StabParameter = Animator.StringToHash("Attack A-stab");
        private static readonly int SwingUpState = Animator.StringToHash("SwingUp");
        private static readonly int SwingDownState = Animator.StringToHash("SwingDown");
        private readonly HashSet<Health> hitTargets = new HashSet<Health>();
        private readonly List<Collider2D> hitColliders = new List<Collider2D>();
        private Animator animator;
        private InputAction ownedAttackAction;
        private InputAction ownedStabAction;
        private Transform wielder;
        private bool hitWindowOpen;
        private bool swingUp;
        private float attackStartedAt;
        private float nextAttackAt;
        private float currentAttackDuration;
        private GlobalUpgrades globalUpgrades;

        public bool IsAttacking { get; private set; }
        public bool IsStabbing { get; private set; }
        public event System.Action<float> StabStarted;
        public event System.Action StabFinished;
        public event System.Action<float> SlashStarted;
        public event System.Action SlashFinished;
        public int Damage => damage;

        /// <summary>True if the current (or last) swing goes bottom-up; used by a follower sword.</summary>
        public bool IsSwingingUp => swingUp;

        /// <summary>Upgrade: scales the whole sword (visual, reach) and the swing hit radius (1 = base size).</summary>
        public float WidthMultiplier { get; private set; } = 1f;

        /// <summary>Upgrade: swing speed (2 = swing takes half as long). The stab ignores it.</summary>
        public float SpeedMultiplier { get; private set; } = 1f;

        /// <summary>Sets the width multiplier: hit radius here, sword size via the weapon pivot.</summary>
        public void SetWidthMultiplier(float multiplier)
        {
            WidthMultiplier = Mathf.Max(0.1f, multiplier);
            // includeInactive: the second sword's pivot is switched off until it is unlocked.
            ActiveWeapon pivot = GetComponentInParent<ActiveWeapon>(true);
            if (pivot != null) pivot.SetSizeMultiplier(WidthMultiplier);
        }

        /// <summary>Sets the swing speed multiplier; only the swing duration changes, not the cooldown.</summary>
        public void SetSpeedMultiplier(float multiplier)
        {
            SpeedMultiplier = Mathf.Max(0.1f, multiplier);
        }

        /// <summary>Back to base width and speed, e.g. for a new run.</summary>
        public void ResetSwingUpgrades()
        {
            WidthMultiplier = 1f;
            SpeedMultiplier = 1f;
        }

        /// <summary>The current sword swing is the clock for the body's slash animation.</summary>
        public bool TryGetSlashProgress(out float progress)
        {
            progress = 0f;
            if (!IsAttacking || IsStabbing || animator == null) return false;
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != SwingUpState && state.shortNameHash != SwingDownState)
                return false;
            progress = Mathf.Clamp01(state.normalizedTime);
            return true;
        }

        private int baseDamage;

        /// <summary>Item bonus (Schadens-Splitter).</summary>
        public void AddDamage(int amount)
        {
            if (amount <= 0) throw new System.ArgumentOutOfRangeException(nameof(amount));
            damage += amount;
        }

        /// <summary>Removes item bonuses, e.g. for a new run.</summary>
        public void ResetDamage()
        {
            if (baseDamage > 0) damage = baseDamage; // 0 means Awake has not run yet.
        }

        /// <summary>Caches base damage, components and the player's global upgrades.</summary>
        private void Awake()
        {
            baseDamage = damage;
            animator = GetComponent<Animator>();
            ActiveWeapon holder = GetComponentInParent<ActiveWeapon>();
            wielder = holder != null ? holder.transform.parent : transform.root;
            globalUpgrades = GlobalUpgrades.FindFor(this);
        }

        /// <summary>Starts listening to the leader sword or to the input actions.</summary>
        private void OnEnable()
        {
            // A follower is driven by its leader instead of by input.
            if (leaderSword != null)
            {
                leaderSword.SlashStarted += OnLeaderSlashStarted;
                leaderSword.StabStarted += OnLeaderStabStarted;
                return;
            }

            if (attackAction == null || attackAction.action == null)
            {
                Debug.LogWarning("Sword: assign the existing Player/Attack input action.", this);
                return;
            }

            // Own only this action's lifecycle, never enable/disable the shared player map.
            ownedAttackAction = attackAction.action.Clone();
            ownedAttackAction.performed += OnAttack;
            ownedAttackAction.Enable();
            if (stabAction != null && stabAction.action != null)
            {
                ownedStabAction = stabAction.action.Clone();
                ownedStabAction.performed += OnStab;
                ownedStabAction.Enable();
            }
        }

        /// <summary>Stops listening and cancels a running attack.</summary>
        private void OnDisable()
        {
            if (leaderSword != null)
            {
                leaderSword.SlashStarted -= OnLeaderSlashStarted;
                leaderSword.StabStarted -= OnLeaderStabStarted;
            }

            if (ownedAttackAction != null)
            {
                ownedAttackAction.performed -= OnAttack;
                ownedAttackAction.Disable();
                ownedAttackAction.Dispose();
                ownedAttackAction = null;
            }

            StopAllCoroutines(); // Drops a follow-up attack that has not started yet.
            CancelAttack();
            if (ownedStabAction != null)
            {
                ownedStabAction.performed -= OnStab;
                ownedStabAction.Disable();
                ownedStabAction.Dispose();
                ownedStabAction = null;
            }
        }

        /// <summary>Input callback for the slash.</summary>
        private void OnAttack(InputAction.CallbackContext context)
        {
            TryAttack();
        }

        /// <summary>Leader started a swing: swing the same way shortly after.</summary>
        private void OnLeaderSlashStarted(float duration)
        {
            float delay = followDelay * duration / leaderSword.attackDuration;
            StartCoroutine(FollowAttack(delay, false, leaderSword.IsSwingingUp));
        }

        /// <summary>Leader started a stab: stab shortly after.</summary>
        private void OnLeaderStabStarted(float duration)
        {
            float delay = followDelay * duration / leaderSword.stabDuration;
            StartCoroutine(FollowAttack(delay, true, false));
        }

        /// <summary>Waits, then performs the follower's attack.</summary>
        private IEnumerator FollowAttack(float delay, bool stab, bool goUp)
        {
            yield return new WaitForSeconds(delay);
            while (IsAttacking) yield return null; // Let the previous attack finish first.
            if (stab) TryStab();
            else TryAttack(goUp);
        }

        /// <summary>Starts one alternating swing if ready. Animation events gate damage.</summary>
        public bool TryAttack()
        {
            if (leaderSword != null)
                return TryAttack(leaderSword.IsSwingingUp);

            return TryAttack(!swingUp);
        }

        /// <summary>Starts a swing in the given direction (true = bottom-up) if ready.</summary>
        private bool TryAttack(bool goUp)
        {
            if (!TryBeginAttack(false)) return false;
            swingUp = goUp;
            animator.SetBool(SwingUpParameter, swingUp);
            animator.SetTrigger(AttackParameter);
            SlashStarted?.Invoke(currentAttackDuration);
            return true;
        }

        /// <summary>Input callback for the stab.</summary>
        private void OnStab(InputAction.CallbackContext context) => TryStab();

        /// <summary>Uses the same cooldown, damage and item bonuses as swings.</summary>
        public bool TryStab()
        {
            if (!TryBeginAttack(true)) return false;
            animator.SetTrigger(StabParameter);
            StabStarted?.Invoke(currentAttackDuration);
            return true;
        }

        /// <summary>Checks cooldown and setup, then starts the timing of an attack.</summary>
        private bool TryBeginAttack(bool stab)
        {
            // The leader's cooldown already limits a follower. A second timer would sometimes
            // swallow its attack because of small frame timing differences.
            bool coolingDown = leaderSword == null && Time.time < nextAttackAt;
            if (MerchantShopUI.BlocksInput || !isActiveAndEnabled || IsAttacking || coolingDown) return false;
            if (animator == null || animator.runtimeAnimatorController == null ||
                slashAnimSpawnPoint == null || hitPoint == null ||
                wielder == null || attackDuration <= 0f || attackCooldown < 0f ||
                hitRadius <= 0f || damage <= 0)
            {
                Debug.LogWarning("Sword: assign its Animator, attack origin and hit point, " +
                    "and use positive duration, damage and hit radius with a non-negative cooldown.", this);
                return false;
            }

            if (stab && (stabHitPoint == null || swingVisual == null || stabVisual == null ||
                stabDuration <= 0f || float.IsNaN(stabDuration) || float.IsInfinity(stabDuration)))
            {
                Debug.LogWarning("Sword: assign both visuals and the stab hit point, with a positive finite stab duration.", this);
                return false;
            }

            hitTargets.Clear();
            hitWindowOpen = false;
            IsAttacking = true;
            IsStabbing = stab;
            // Faster swing = shorter duration. The animator speed below follows automatically.
            // 1 = normal, 0.85 = the whole attack cycle is 15% shorter.
            float interval = GlobalUpgrades.IntervalFor(globalUpgrades);
            currentAttackDuration = (stab ? stabDuration : attackDuration / SpeedMultiplier) * interval;
            nextAttackAt = Time.time + attackCooldown * interval;
            attackStartedAt = Time.time;
            animator.speed = 1f / currentAttackDuration; // Attack clips use a one-second timeline.
            ShowStabVisual(stab);
            return true;
        }

        /// <summary>Switches between swing and stab sprite. Does nothing unless there are two different
        /// renderers, so a sword can never hide its only sprite.</summary>
        private void ShowStabVisual(bool stab)
        {
            if (swingVisual == null || stabVisual == null || swingVisual == stabVisual) return;
            swingVisual.enabled = !stab;
            stabVisual.enabled = stab;
        }

        /// <summary>Deals damage while the hit window is open and ends stuck attacks.</summary>
        private void LateUpdate()
        {
            if (!IsAttacking) return;
            if (Time.time - attackStartedAt > currentAttackDuration + 0.1f)
            {
                CancelAttack();
                return;
            }

            if (hitWindowOpen) DamageTargets();
        }

        // Keep the existing clip event names and hit timing, without spawning a VFX.
        public void SwingUpFlipAnim() => OpenSlashHitWindow();
        /// <summary>Animation event of the downward swing.</summary>
        public void SwingDownFlipAnim() => OpenSlashHitWindow();

        /// <summary>Animation event: stops dealing damage.</summary>
        public void CloseHitWindow() => hitWindowOpen = false;

        /// <summary>Starts dealing slash damage.</summary>
        public void OpenSlashHitWindow()
        {
            if (IsAttacking && !IsStabbing) hitWindowOpen = true;
        }

        // Stab clip event: damage only during extension, with no swing slash effect.
        public void OpenStabHitWindow()
        {
            if (IsAttacking && IsStabbing) hitWindowOpen = true;
        }

        /// <summary>Animation event: ends the attack and notifies listeners.</summary>
        public void FinishAttack()
        {
            bool wasSlashing = IsAttacking && !IsStabbing;
            hitWindowOpen = false;
            IsAttacking = false;
            bool wasStabbing = IsStabbing;
            IsStabbing = false;
            ShowStabVisual(false);
            if (wasStabbing) StabFinished?.Invoke();
            if (wasSlashing) SlashFinished?.Invoke();
        }

        /// <summary>Damages every new target inside the current hitbox.</summary>
        private void DamageTargets()
        {
            // The swing and holder move in animation/LateUpdate, after the physics tick.
            Physics2D.SyncTransforms();
            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(targetLayers);
            filter.useTriggers = true;
            Vector2 hitOrigin;
            if (IsStabbing)
            {
                GetStabHitBox(out hitOrigin, out Vector2 size, out float angle);
                Physics2D.OverlapBox(hitOrigin, size, angle, filter, hitColliders);
            }
            else
            {
                GetSlashCapsule(out hitOrigin, out Vector2 size, out float angle);
                Physics2D.OverlapCapsule(hitOrigin, size, CapsuleDirection2D.Horizontal, angle,
                    filter, hitColliders);
            }
            foreach (Collider2D candidate in hitColliders)
            {
                Health health = candidate.GetComponentInParent<Health>();
                if (health == null || !health.isActiveAndEnabled ||
                    health.transform.IsChildOf(wielder) || hitTargets.Contains(health)) continue;

                Vector2 targetPoint = candidate.ClosestPoint(hitOrigin);
                if (Physics2D.Linecast(slashAnimSpawnPoint.position, targetPoint, blockingLayers)) continue;
                hitTargets.Add(health);
                int total = damage;
                health.TakeDamage(new DamageInfo
                {
                    // Maniac is applied last, so it also doubles the bonuses.
                    amount = globalUpgrades != null ? globalUpgrades.ScaleDamage(total) : total,
                    attacker = wielder,
                    sourcePosition = wielder.position,
                    knockbackForce = knockback
                });
            }
        }

        /// <summary>Aborts the attack and returns the animator to Idle.</summary>
        private void CancelAttack()
        {
            FinishAttack();
            nextAttackAt = 0f;
            hitTargets.Clear();
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                animator.ResetTrigger(AttackParameter);
                // Original swing-only controllers remain usable.
                if (stabAction != null) animator.ResetTrigger(StabParameter);
                if (animator.isActiveAndEnabled) animator.Play("Idle", 0, 0f);
            }
        }

        /// <summary>The two ends of the blade in world space.</summary>
        private void GetBladeEnds(out Vector2 start, out Vector2 tip)
        {
            start = bladeBase != null ? bladeBase.position : transform.position;
            tip = hitPoint.position;
        }

        /// <summary>Capsule lying along the blade, used for slash damage.</summary>
        private void GetSlashCapsule(out Vector2 center, out Vector2 size, out float angle)
        {
            GetBladeEnds(out Vector2 start, out Vector2 tip);
            Vector2 blade = tip - start;
            float radius = hitRadius * WidthMultiplier;
            center = (start + tip) * 0.5f;
            size = new Vector2(blade.magnitude + 2f * radius, 2f * radius);
            angle = Mathf.Atan2(blade.y, blade.x) * Mathf.Rad2Deg;
        }

        // Use the animated, serialized StabHitPoint transform for both query and drawing.
        private void GetStabHitBox(out Vector2 center, out Vector2 size, out float angle)
        {
            Vector3 right = stabHitPoint.TransformVector(
                Quaternion.Euler(0f, 0f, stabHitBoxAngle) * Vector3.right);
            Vector3 scale = stabHitPoint.lossyScale;
            center = stabHitPoint.TransformPoint(stabHitBoxOffset);
            size = new Vector2(Mathf.Abs(scale.x * stabHitBoxScale.x),
                Mathf.Abs(scale.y * stabHitBoxScale.y));
            angle = Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg;
        }

#if UNITY_EDITOR
        /// <summary>Draws the hitboxes in the Scene view.</summary>
        private void OnDrawGizmosSelected()
        {
            if (!showAttackGizmos) return;
            Matrix4x4 previousMatrix = Gizmos.matrix;
            Color previousColor = Gizmos.color;
            Gizmos.matrix = Matrix4x4.identity;
            if (hitPoint != null)
            {
                // The hit point follows the actual alternating swing and the holder's aim.
                Gizmos.color = Color.red;
                GetBladeEnds(out Vector2 start, out Vector2 tip);
                float radius = hitRadius * WidthMultiplier;
                Vector2 side = Vector2.Perpendicular(tip - start).normalized * radius;
                Gizmos.DrawWireSphere(start, radius);
                Gizmos.DrawWireSphere(tip, radius);
                Gizmos.DrawLine(start + side, tip + side);
                Gizmos.DrawLine(start - side, tip - side);
            }
            if (stabHitPoint != null)
            {
                GetStabHitBox(out Vector2 center, out Vector2 size, out float angle);
                Gizmos.color = Color.yellow;
                Gizmos.matrix = Matrix4x4.TRS(new Vector3(center.x, center.y, stabHitPoint.position.z),
                    Quaternion.Euler(0f, 0f, angle), Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, size.y, 0f));
            }
            Gizmos.matrix = previousMatrix;
            Gizmos.color = previousColor;
        }
#endif
    }
}