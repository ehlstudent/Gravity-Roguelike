using UnityEngine;
using GravityRoguelike.World;

public class CameraFollow2D : MonoBehaviour
{
    [SerializeField] private Transform target;                 // drag the player here
    [SerializeField] private Vector3 offset = new Vector3(0f, 1f, -10f);
    [SerializeField] private float smoothTime = 0.15f;         // lower = snappier, higher = floatier

    [Header("Gravity rotation")]
    [SerializeField] private bool rotateWithGravity = true;   // keeps the player upright on screen
    [SerializeField] private float rotationSmoothTime = 0.15f; // how long the room turn takes, roughly

    private GravityBody followedBody;

    private float TargetAngle()
    {
        if (target != null && followedBody == null) target.TryGetComponent(out followedBody);
        if (followedBody != null && followedBody.Field != null)
            return Vector2.SignedAngle(Vector2.down, followedBody.Down);
        return GravityRotator.Instance != null ? GravityRotator.Instance.GravityAngle : 0f;
    }

    private float angleVelocity;

    /// <summary>Bind a late-spawned player (or a preview anchor); optionally snap using the existing offset.</summary>
    public void SetTarget(Transform newTarget, bool snap = false)
    {
        target = newTarget;
        followedBody = null;
        if (!snap || target == null) return;
        angleVelocity = 0f;
        if (rotateWithGravity)
            transform.rotation = Quaternion.Euler(0f, 0f, TargetAngle());
        transform.position = target.position + transform.rotation * offset;
    }

    private void LateUpdate()
    {
        if (target == null) return;

        if (rotateWithGravity)
        {
            float targetAngle = TargetAngle();
            float angle = Mathf.SmoothDampAngle(transform.eulerAngles.z, targetAngle, ref angleVelocity, rotationSmoothTime);
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        // LateUpdate runs after the player has moved, which avoids camera jitter.
        // The offset turns with the camera, so "above the player" stays above on screen.
        Vector3 targetPosition = target.position + transform.rotation * offset;
        transform.position = targetPosition;
    }
}