using UnityEngine;
using UnityEngine.InputSystem;

namespace GravityRoguelike.Combat
{
    // Aim after CameraFollow2D has moved and rotated the camera in LateUpdate.
    [DefaultExecutionOrder(100)]
    public class ActiveWeapon : MonoBehaviour
    {
        [SerializeField] private Camera aimCamera;
        [Tooltip("Swords: flips the sprite while aiming to the player's left, so its bottom stays at the bottom.")]
        [SerializeField] private bool flipOnLeftSide;
        [Tooltip("Degrees this weapon is held above the aim direction. 0 for the first sword.")]
        [SerializeField] private float angleAboveAim = 0f;

        private float sizeMultiplier = 1f;
        private bool aimsRight;

        /// <summary>Aims at the mouse every frame.</summary>
        private void LateUpdate()
        {
            if (GravityRoguelike.Economy.MerchantShopUI.BlocksInput || Mouse.current == null) return;
            if (aimCamera == null) aimCamera = Camera.main;
            if (aimCamera == null) return;

            Ray ray = aimCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
            Plane weaponPlane = new Plane(Vector3.forward, transform.position);
            if (weaponPlane.Raycast(ray, out float distance))
                AimAt(ray.GetPoint(distance));
        }

        /// <summary>Upgrade: makes the whole weapon (sword, hit point, effects) bigger.</summary>
        public void SetSizeMultiplier(float multiplier)
        {
            sizeMultiplier = Mathf.Max(0.1f, multiplier);
        }

        /// <summary>Aim the pivot in the XY plane, independently of the animated sword.</summary>
        public void AimAt(Vector3 worldPosition)
        {
            Vector3 direction = worldPosition - transform.position;
            direction.z = 0f;
            if (direction.sqrMagnitude < 0.000001f) return;
            Transform parent = transform.parent;
            // Left and right as the player sees them: TransformDirection follows the gravity
            // rotation but ignores the X scale flip. The small dead zone stops flickering
            // while aiming straight up or down.
            Vector3 playerRight = parent != null
                ? parent.TransformDirection(Vector3.right) : Vector3.right;
            float side = Vector3.Dot(direction.normalized, playerRight);
            if (Mathf.Abs(side) > 0.05f) aimsRight = side > 0f;

            // "Above" is counter-clockwise on the right side and clockwise on the left.
            direction = Quaternion.Euler(0f, 0f, aimsRight ? angleAboveAim : -angleAboveAim) * direction;

            Vector3 localDirection = parent != null
                ? parent.InverseTransformVector(direction) : direction;
            float handedness = parent != null
                ? Mathf.Sign(Vector3.Cross(parent.TransformVector(Vector3.right),
                    parent.TransformVector(Vector3.up)).z) : 1f;

            // PlayerController2D flips its entire X scale. Counter the reflection on
            // this pivot's Y axis so aim, swing direction and effects stay consistent.
            float flip = flipOnLeftSide && !aimsRight ? -1f : 1f;
            transform.localScale = new Vector3(sizeMultiplier, handedness * flip * sizeMultiplier, 1f);
            transform.localRotation = Quaternion.Euler(0f, 0f,
                Mathf.Atan2(localDirection.y, localDirection.x) * Mathf.Rad2Deg);
        }
    }
}